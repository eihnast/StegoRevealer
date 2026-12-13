using StegoRevealer.StegoCore.CommonLib;

namespace StegoRevealer.StegoCore.ImageHandlerLib;

/// <summary>
/// Обработчик изображения (StegoCore-класс представления изображения)
/// </summary>
public class ImageHandler : IDisposable
{
    private readonly ScImage _image;  // Изображение

    private readonly string _imgPath;  // Путь к изображению

    private readonly ChannelsArray _channelsArray;  // Массив пикселей по каналам
    private readonly ImageArray _imgArray;  // Массив пикселей


    /// <summary>
    /// Массив пикселей изображения по каналам
    /// </summary>
    public ChannelsArray ChannelsArray { get { return _channelsArray; } }

    /// <summary>
    /// Массив пикселей изображения
    /// </summary>
    public ImageArray ImgArray { get { return _imgArray; } }

    /// <summary>
    /// Путь к файлу изображения
    /// </summary>
    public string ImgPath { get { return _imgPath; } }

    /// <summary>
    /// Имя файла изображения
    /// </summary>
    public string ImgName { get { return Path.GetFileNameWithoutExtension(ImgPath); } }


    /// <summary>
    /// Представление инвертированным НЗБ
    /// </summary>
    public LsbInvertedImageArray Inverted => _imgArray.Inverted;

    /// <summary>
    /// Ширина изображения
    /// </summary>
    public int Width { get { return _image.Width; } }

    /// <summary>
    /// Высота изображения
    /// </summary>
    public int Height { get { return _image.Height; } }

    /// <summary>
    /// Возвращает объект изображения
    /// </summary>
    public ScImage GetScImage() => _image;


    public ImageHandler(string imgPath)
    {
        _imgPath = imgPath;
        _image = ScImage.Load(_imgPath);
        _channelsArray = new ChannelsArray(_image);
        _imgArray = new ImageArray(_image);
    }

    private ImageHandler(ScImage image)
    {
        _image = image;
        _imgPath = image.Path ?? string.Empty;
        _channelsArray = new ChannelsArray(_image);
        _imgArray = new ImageArray(_image);
    }


    /// <summary>
    /// Получение значений пикселя
    /// </summary>
    public ScPixel GetPixelValue(int x, int y)
    {
        return _image[y, x];
    }

    /// <summary>
    /// Сохранение изображения
    /// </summary>
    /// <param name="fullPath">Полный путь к файлу изображения с расширением</param>
    /// <param name="format">Формат изображения, если не указан - такой же, что у оригинального изображения</param>
    public string? Save(string fullPath, ImageFormat? format = null)
    {
        return _image.Save(fullPath, format);
    }

    /// <summary>
    /// Сохранение изображения рядом с оригинальным
    /// </summary>
    /// <param name="newName">Имя файла изображения без пути и расширения</param>
    public string? SaveNear(string newName)
    {
        var directory = Path.GetDirectoryName(ImgPath) ?? "";
        var name = newName;
        var ext = Path.GetExtension(ImgPath);

        return Save(Path.Combine(directory, name + ext));
    }

    /// <summary>
    /// Метод для получения размеров изображения
    /// </summary>
    public (int, int, int) GetImgSizes()
    {
        return (_image.Width, _image.Height, _image.Depth);
    }


    // Деструктор
    private bool _isDisposed = false;
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }
    protected virtual void Dispose(bool disposing)
    {
        if (_isDisposed)
            return;

        if (disposing)
        {
            CloseHandler();
        }

        _isDisposed = true;
    }
    ~ImageHandler() => Dispose(false);

    /// <summary>
    /// Закрывает обработчик и "отпускает" файл изображения
    /// </summary>
    public void CloseHandler()
    {
        _image.Dispose();
    }


    /// <summary>
    /// Вывод массива пикселей
    /// </summary>
    public static void PrintImageArray(TextWriter output, ImageHandler imageHandler)
    {
        imageHandler.ImgArray.Print(output);
    }

    /// <summary>
    /// Вывод массива пикселей
    /// </summary>
    public void PrintImageArray(TextWriter output)
    {
        PrintImageArray(output, this);
    }


    // Вспомогательные методы получения каналов по цветам

    /// <summary>
    /// Массив красных цветов пикселей
    /// </summary>
    public ImageOneChannelArray? GetRed()
    {
        return _channelsArray.GetChannelArray(ImgChannel.Red);
    }

    /// <summary>
    /// Массив зелёных цветов пикселей
    /// </summary>
    public ImageOneChannelArray? GetGreen()
    {
        return _channelsArray.GetChannelArray(ImgChannel.Green);
    }

    /// <summary>
    /// Массив синих цветов пикселей
    /// </summary>
    public ImageOneChannelArray? GetBlue()
    {
        return _channelsArray.GetChannelArray(ImgChannel.Blue);
    }


    // Методы изменения НЗБ

    /// <summary>
    /// Инвертировать НЗБ во всех пикселях в выбранных каналах
    /// </summary>
    public void InvertAllLsb(ImgChannel[]? channels = null, int lsb = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lsb);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lsb, 8);

        var channelsIds = (channels ?? Enum.GetValues<ImgChannel>()).Distinct().Select(c => (int)c).ToArray();

        if (channelsIds.Any(c => c < 0 || c > 3))
            throw new ArgumentOutOfRangeException(nameof(channels));

        _image.EditPixelRows((y, row) =>
        {
            if (channelsIds.Length == 4)
            {
                PixelsTools.InvertLsb(row, lsb);
                return;
            }

            for (int x = 0; x < row.Length; x++)
                foreach (int channel in channelsIds)
                    row[x][channel] = PixelsTools.InvertLsb(row[x][channel], lsb);
        });
    }

    public ImageHandler DeepClone() => new(_image.DeepClone());

    public ImageHandler Clone()
    {
        var scImage = _image.Clone();
        return new ImageHandler(scImage);
    }
}
