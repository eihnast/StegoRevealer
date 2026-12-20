using SkiaSharp;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.CommonLib.Exceptions;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace StegoRevealer.StegoCore.ImageHandlerLib;

/// <summary>
/// Полностью загруженное изображение в управляемом RGBA-буфере. Skia используется при загрузке и сохранении.
/// На время анализа изменения и освобождение буфера ожидают завершения чтения.
/// </summary>
public class ScImage : IDisposable
{
    private readonly object _pixelsLock = new();

    private ScPixel[] _pixels = [];  // Массив пикселей
    private long _version;  // Версия изменений массива пикселей (каждое изменение +1)
    private int _blockers;  // Текущее количество блокеров (наличие блокеров запрещает изменения пискелей)

    private bool _disposed;

    private string? _path;

    /// <summary>Путь к файлу</summary>
    public string? Path { get => _path; }

    /// <summary>Ширина</summary>
    public int Width { get; private set; }

    /// <summary>Высота</summary>
    public int Height { get; private set; }

    /// <summary>Формат исходного файла</summary>
    public SKEncodedImageFormat SourceFormat { get; private set; }

    /// <summary>Есть ли альфа-канал в исходнике</summary>
    public bool SourceHasAlpha { get; private set; }

    /// <summary>Глубина: три цветовых канала и alpha</summary>
    public int Depth { get; } = 4;


    // Редактор строки пикселей
    public delegate void PixelRowEditor(int y, Span<ScPixel> pixels);


    // ////
    // Пиксели и строки изображения
    // ////

    public ScPixel this[int y, int x]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            ValidateIndexes(y, x);
            return _pixels[y * Width + x];
        }
        set
        {
            lock (_pixelsLock)
            {
                ValidateIndexes(y, x);
                WaitForBlockers();

                _pixels[y * Width + x] = value;
                _version++;
            }
        }
    }

    /// <summary>Изменяет значение пикселя в указанном цветовом канале</summary>
    public void SetPixel(int y, int x, int channel, byte value)
    {
        lock (_pixelsLock)
        {
            ValidateIndexes(y, x);
            WaitForBlockers();

            _pixels[y * Width + x][channel] = value;
            _version++;
        }
    }

    /// <summary>Возвращает строку матрицы пикселей как Span</summary>
    public ReadOnlySpan<ScPixel> GetPixelRow(int y)
    {
        ValidateIndexes(y, 0);
        return _pixels.AsSpan(y * Width, Width);
    }

    /// <summary>
    /// Изменяет строки пикселей переданным редактором.
    /// При исключении уже записанные пиксели сохраняются, версия увеличивается.
    /// </summary>
    public void EditPixelRows(PixelRowEditor edit, bool parallel = true)
    {
        ArgumentNullException.ThrowIfNull(edit, nameof(edit));
        lock (_pixelsLock)
        {
            WaitForBlockers();

            try
            {
                if (parallel)
                {
                    AnalysisParallel.For(0, Height, y => edit(y, GetEditablePixelRow(y)));
                }
                else
                {
                    for (int y = 0; y < Height; y++)
                        edit(y, GetEditablePixelRow(y));
                }
            }
            finally
            {
                _version++;
            }
        }
    }

    private Span<ScPixel> GetEditablePixelRow(int y) => _pixels.AsSpan(y * Width, Width);


    // ////
    // Блокировки
    // ////

    // Содание блокера изображения
    public IDisposable CreateBlocker()
    {
        lock (_pixelsLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, nameof(ScImage));
            _blockers++;
            return new ImageBlocker(this);
        }
    }

    private sealed class ImageBlocker : IDisposable
    {
        private ScImage? _image;

        public ImageBlocker(ScImage image)
        {
            _image = image;
        }

        public void Dispose()
        {
            // Предотвращаем повторное уменьшение счётчика блокеров, если Dispose был вызван повторно
            var owner = Interlocked.Exchange(ref _image, null);
            if (owner is null)
                return;

            lock (owner._pixelsLock)
            {
                owner._blockers--;
                Monitor.PulseAll(owner._pixelsLock);  // Уведомляем ожидающих в Monitor.Wait
            }
        }
    }

    // Ожидание завершения блокеров изображения, вызывается под lock
    private void WaitForBlockers()
    {
        while (_blockers != 0)
            Monitor.Wait(_pixelsLock);  // Ждём освобождения всех блокеров
        ObjectDisposedException.ThrowIf(_disposed, nameof(ScImage));
    }


    // ////
    // Действия над изображением
    // ////

    // Конструктор по пути файла
    private ScImage(string path)
    {
        _path = path;
        ReadImage(path);
    }

    // Конструктор по массиву пикселей
    private ScImage(ScPixel[] pixels, int width, int height, string? path)
    {
        _pixels = pixels;
        Width = width;
        Height = height;

        _path = path;
    }

    // Чтение изображения по пути
    // Всегда создаёт массив пикселей в формате RGBA8888, без premultiply alpha (независимо от того, как файл хранится)
    private unsafe void ReadImage(string path)
    {
        using var stream = File.OpenRead(path);
        using var managedStream = new SKManagedStream(stream);
        using var codec = SKCodec.Create(managedStream) ?? throw new IncorrectValueException("Cannot decode image");
        var imageSourceInfo = codec.Info;
        SourceFormat = codec.EncodedFormat;
        SourceHasAlpha = imageSourceInfo.AlphaType is SKAlphaType.Premul or SKAlphaType.Unpremul;

        var skInfo = new SKImageInfo(imageSourceInfo.Width, imageSourceInfo.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        // Premul (premultiply) - RGB-значения умножаются на значение alpha. Работаем с "прямыми" значениями RGB.

        long pixelsCount = (long)skInfo.Width * skInfo.Height;
        if (skInfo.Width < 1 || skInfo.Height < 1 || skInfo.Width > int.MaxValue / 4 || pixelsCount > Array.MaxLength)
            throw new IncorrectValueException("Image dimensions are too large");

        var pixels = new ScPixel[(int)pixelsCount];
        fixed (ScPixel* address = pixels)  // Запрещаем GC перемещать массив пикселей, пока не прочитали
        {
            // Используем перегрузку с указателем, чтобы писать напрямую в ScPixel и не переписывать во временный byte[]
            var getPixelsStatus = codec.GetPixels(skInfo, (IntPtr)address);
            if (getPixelsStatus != SKCodecResult.Success)
                throw new IncorrectValueException($"Image decode failed: {getPixelsStatus}");
        }

        _pixels = pixels;
        Width = skInfo.Width;
        Height = skInfo.Height;
    }


    // ////
    // Внешние методы создания, загрузки и клонирования
    // ////

    public static ScImage Load(string path) => new(path);

    /// <summary>Загружает ещё одну копию текущего файла изображения</summary>
    public ScImage Clone()
    {
        lock (_pixelsLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, nameof(ScImage));
            return new ScImage(_path ?? throw new OperationException("Image path is null"));
        }
    }

    /// <summary>Создаёт полную копию текущего изображения (копирует матрицу пикселей)</summary>
    public ScImage DeepClone()
    {
        lock (_pixelsLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, nameof(ScImage));
            return new ScImage((ScPixel[])_pixels.Clone(), Width, Height, _path)
            {
                SourceFormat = SourceFormat,
                SourceHasAlpha = SourceHasAlpha
            };
        }
    }

    /// <summary>
    /// Создаёт bitmap с текущим значением пикселей (независимая копия текущих данных пикселей)<br/>
    /// Нужно вызвать Dispose() после использования
    /// </summary>
    public SKBitmap CreateBitmap()
    {
        lock (_pixelsLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, nameof(ScImage));

            bool opaque = true;  // Непрозрачное - все значения alpha-канала = 255
            foreach (var pixel in _pixels)
            {
                if (pixel.Alpha != 255)
                {
                    opaque = false;
                    break;
                }
            }

            var alphaType = opaque ? SKAlphaType.Opaque : SKAlphaType.Unpremul;
            var bitmap = new SKBitmap(Width, Height, SKColorType.Rgba8888, alphaType);

            try
            {
                CopyPixelsTo(bitmap);  // Копируем значения пикселей в новый SKBitmap
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }
    }

    public string? Save(string path, ImageFormat? format = null)
    {
        using var currentBitmap = CreateBitmap();
        format ??= GetFormat();
        var directory = System.IO.Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        // Для BMP отдельный метод сохранения, т.к. SkiaSharp нативно не поддерживает BMP
        if (format == ImageFormat.Bmp)
        {
            SaveBmp(currentBitmap, path);
            return path;
        }

        var skiaFormat = format switch
        {
            ImageFormat.Jpeg or ImageFormat.Jpg => SKEncodedImageFormat.Jpeg,
            ImageFormat.Png => SKEncodedImageFormat.Png,
            _ => throw new IncorrectValueException($"Unsupported image format: {format}")
        };
        using var encoded = currentBitmap.Encode(skiaFormat, 100) ?? throw new OperationException($"SkiaSharp cannot encode {format}");

        using var outputFile = File.Create(path);
        encoded.SaveTo(outputFile);

        return path;
    }


    // ////
    // Вспомогательное и проверки
    // ////

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ValidateIndexes(int y, int x)
    {
        ObjectDisposedException.ThrowIf(_disposed, nameof(ScImage));
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            throw new IndexOutOfRangeException($"Pixel ({x}, {y}) outside of {Width} x {Height}");
    }

    private void CopyPixelsTo(SKBitmap bitmap)
    {
        var newBitmapSpan = bitmap.GetPixelSpan();
        int stride = bitmap.RowBytes;  // Шаг - по строкам матрицы пикселей

        for (int y = 0; y < Height; y++)
            MemoryMarshal.AsBytes(_pixels.AsSpan(y * Width, Width)).CopyTo(newBitmapSpan.Slice(y * stride, Width * 4));

        bitmap.NotifyPixelsChanged();
    }

    // Позволяет получить в виде независимого массива byte (копия массива значений пикселей на текущий момент)
    public byte[] GetRgbaBytes()
    {
        lock (_pixelsLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, nameof(ScImage));
            return MemoryMarshal.AsBytes(_pixels.AsSpan()).ToArray();
        }
    }

    // Т.к. в Skia нет кодера BMP-кодера, запись формата BMP "вручную" - пишем заголовки BITMAPV4HEADER
    private static void SaveBmp(SKBitmap bitmap, string path)
    {
        int size = Convert.ToInt32((long)bitmap.Width * bitmap.Height * 4);
        using var writer = new BinaryWriter(File.Create(path));

        writer.Write((ushort)0x4D42);  // Сигнатура BMP
        writer.Write(Convert.ToUInt32(122L + size));  // Размер файла (заголовки + пиксели)
        writer.Write(0);  // Зарезервированные поля
        writer.Write(122);  // Смещение до начала пикселей (размер заголовка BITMAPFILEHEADER + BITMAPV4HEADER)
        writer.Write(108);  // Размер заголовка BITMAPV4HEADER
        writer.Write(bitmap.Width);  // Ширина
        writer.Write(-bitmap.Height);  // Высота (отрицательная, чтобы указать, что пиксели идут сверху вниз)
        writer.Write((ushort)1);  // Количество цветовых плоскостей (1)
        writer.Write((ushort)32);  // Глубина цвета (32 бита на пиксель)
        writer.Write(3);  // Тип сжатия (BI_BITFIELDS, 3 - для указания масок цветов)
        writer.Write(size);  // Размер изображения (в байтах)

        for (int i = 0; i < 4; i++)  // Горизонтальное разрешение (пиксели на метр), 4 байта на каждое значение
            writer.Write(0);

        writer.Write(0x00FF0000u);  // Маска красного канала
        writer.Write(0x0000FF00u);  // Маска зелёного канала
        writer.Write(0x000000FFu);  // Маска синего канала
        writer.Write(0xFF000000u);  // Маска альфа-канала
        writer.Write(0x73524742u);  // Цветовое пространство (sRGB)
        writer.Write(new byte[48]);  // Зарезервированные поля (48 байт)

        var pixels = bitmap.GetPixelSpan();
        var row = new byte[bitmap.Width * 4];

        for (int y = 0; y < bitmap.Height; y++)
        {
            var input = pixels.Slice(y * bitmap.RowBytes, row.Length);

            for (int x = 0; x < row.Length; x += 4)
            {
                // Переписываем в BGRA (из RGBA) для формата BMP
                row[x] = input[x + 2];
                row[x + 1] = input[x + 1];
                row[x + 2] = input[x];
                row[x + 3] = input[x + 3];
            }

            writer.Write(row);
        }
    }

    public ImageFormat GetFormat() => System.IO.Path.GetExtension(_path)?.ToLowerInvariant() switch
    {
        ".png" => ImageFormat.Png,
        ".jpeg" => ImageFormat.Jpeg,
        ".jpg" => ImageFormat.Jpg,
        ".bmp" => ImageFormat.Bmp,
        _ => throw new IncorrectValueException("Unknown image extension")
    };


    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;

        lock (_pixelsLock)
        {
            if (_disposed)
                return;

            WaitForBlockers();
            _disposed = true;
            _pixels = [];
        }
    }
}
