using StegoRevealer.StegoCore.CommonLib;
using System.Collections;
using StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Entities;
using StegoRevealer.StegoCore.CommonLib.Entities;
using StegoRevealer.StegoCore.CommonLib.Exceptions;
using StegoRevealer.StegoCore.CommonLib.TypeExtensions;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.ScMath;
using StegoRevealer.StegoCore.StegoMethods;

namespace StegoRevealer.StegoCore.CommonLib;

/// <summary>
/// Инструменты работы с пикселями
/// </summary>
public static class PixelsTools
{
    /// <summary>
    /// Инвертировать бит по значению (возвращает новое значение)
    /// </summary>
    public static bool InvertBit(bool value)
    {
        return value ^ true;
    }

    /// <summary>
    /// Инвертировать бит по ссылке (изменяет существующее значение)
    /// </summary>
    public static void InvertBit(ref bool value)
    {
        value ^= true;
    }

    private static readonly byte[] LsbMasks = new byte[]
    {
        0b0000_0000,
        0b0000_0001,
        0b0000_0011,
        0b0000_0111,
        0b0000_1111,
        0b0001_1111,
        0b0011_1111,
        0b0111_1111,
        0b1111_1111
    };
    /// <summary>
    /// Инвертирование указанного числа младших битов (от 0 до 8), возвращает новое значение
    /// </summary>
    public static byte InvertLsb(byte value, int lsbNum = 1) => ApplyLsbMask(value, GetLsbMask(lsbNum));
    /// <summary>
    /// Инвертирование НЗБ по ссылке (меняет переданный byte)
    /// </summary>
    public static void InvertLsb(ref byte value, int lsbNum = 1)
    {
        value = InvertLsb(value, lsbNum);
    }

    /// <summary>
    /// Инвертирование НЗБ для integer (обрезает integer до диапазона [0..255])
    /// </summary>
    public static int InvertLsb(int value, int lsbNum = 1)
    {
        return InvertLsb(value.ToByte(), lsbNum);
    }

    /// <summary>
    /// Инвертирование НЗБ для integer по ссылке (обрезает integer до диапазона [0..255])
    /// </summary>
    public static void InvertLsb(ref int value, int lsbNum = 1)
    {
        value = InvertLsb(value, lsbNum);
    }

    /// <summary>Возвращает копию пикселя с инвертированными НЗБ</summary>
    public static ScPixel InvertLsb(ScPixel value, int lsbNum = 1) => ApplyLsbMask(value, GetLsbMask(lsbNum));

    /// <summary>Инвертирует НЗБ</summary>
    public static void InvertLsb(Span<byte> values, int lsbNum = 1)
    {
        byte mask = GetLsbMask(lsbNum);
        for (int i = 0; i < values.Length; i++)
            values[i] = ApplyLsbMask(values[i], mask);
    }

    /// <summary>Обрезает значения до [0..255] и инвертирует НЗБ</summary>
    public static void InvertLsb(Span<int> values, int lsbNum = 1)
    {
        byte mask = GetLsbMask(lsbNum);
        for (int i = 0; i < values.Length; i++)
            values[i] = ApplyLsbMask(values[i].ToByte(), mask);
    }

    /// <summary>Инвертирует НЗБ всех каналов</summary>
    public static void InvertLsb(Span<ScPixel> values, int lsbNum = 1)
    {
        byte mask = GetLsbMask(lsbNum);
        for (int i = 0; i < values.Length; i++)
            values[i] = ApplyLsbMask(values[i], mask);
    }

    private static byte GetLsbMask(int lsbNum)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lsbNum);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lsbNum, 8);
        return LsbMasks[lsbNum];
    }

    private static byte ApplyLsbMask(byte value, byte mask) => (byte)(value ^ mask);

    private static ScPixel ApplyLsbMask(ScPixel value, byte mask)
    {
        value.Red = ApplyLsbMask(value.Red, mask);
        value.Green = ApplyLsbMask(value.Green, mask);
        value.Blue = ApplyLsbMask(value.Blue, mask);
        value.Alpha = ApplyLsbMask(value.Alpha, mask);
        return value;
    }

    /// <summary>
    /// Установка определённых значений для НЗБ<br/>
    /// (если указаны 3 значения, они будут установлены последовательно в три последних бита<br/>
    /// 11010100, {0, 0, 1}  -->  11010001
    /// </summary>
    public static byte SetLsbValues(byte byteValue, params bool[] lsbValues)
    {
        if (lsbValues.Length > 8)
            throw new ArgumentException("lsbValues can't contain grater than 8 values");

        var pixel = BitArrayExtensions.NewFromByte(byteValue);
        for (int i = 0; i < lsbValues.Length; i++)
            pixel[Math.Min(lsbValues.Length, 8) - i - 1] = lsbValues[i];  // Т.к. в BitArray 0-й элемент соответствует НЗБ

        return pixel.AsByte();
    }

    /// <summary>
    /// Позволяет передавать lsbValue в виде {0,0,1}, а не {false,false,true} нативно
    /// </summary>
    public static byte SetLsbValues(byte byteValue, params int[] lsbValues)
    {
        bool[] lsbBoolValues = lsbValues.Select(v => v > 0).ToArray();
        return SetLsbValues(byteValue, lsbBoolValues);
    }

    /// <summary>
    /// Позволяет передавать lsbValue в виде {0,0,1}, а не {false,false,true} нативно<br/>
    /// byteValue будет обрезан до диапазона [0..255]
    /// </summary>
    public static byte SetLsbValues(int byteValue, params int[] lsbValues)
    {
        return SetLsbValues(byteValue.ToByte(), lsbValues);
    }

    /// <summary>
    /// Установка значений НЗБ при передаче BitArray<br/>
    /// Здесь предполагается, что lsbValues заполнен как есть, значения из lsbValues берутся последовательно с 0 индекса
    /// </summary>
    public static byte SetLsbValues(byte byteValue, BitArray lsbValues)
    {
        if (lsbValues.Length > 8)
            throw new ArgumentException("lsbValues can't contain grater than 8 values");

        var pixel = BitArrayExtensions.NewFromByte(byteValue);
        for (int i = 0; i < lsbValues.Length; i++)
            pixel[Math.Min(lsbValues.Length, 8) - i - 1] = lsbValues[i];  // Т.к. в BitArray 0-й элемент соответствует НЗБ

        return pixel.AsByte();
    }

    /// <summary>
    /// Установка значений НЗБ при передаче BitArray<br/>
    /// Здесь предполагается, что lsbValues заполнен как есть, значения из lsbValues берутся последовательно с 0 индекса
    /// </summary>
    public static byte SetLsbValues(int byteValue, BitArray lsbValues)
    {
        return SetLsbValues(byteValue.ToByte(), lsbValues);
    }

    /// <summary>
    /// Возвращает интервал с окрестностью, выходящей за пределы изображения
    /// </summary>
    /// <param name="interval"></param>
    /// <param name="requestedNeighbourhoodLength"></param>
    /// <returns></returns>
    public static byte[] GetIntervalWithNeighbourhood(ImageHandler img, ImageHorizontalIntervalInfo interval, int neighbourhoodLength = 2)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(neighbourhoodLength);

        int intervalLength = interval.IntervalEndId - interval.IntervalStartId + 1;  // LeftLack: 2 - 0 + 1 = 3 | RightLack: 12 - 10 + 1 = 3
        var channelId = (int)(interval.ImgChannel ?? ImgChannel.Red);

        var values = new byte[intervalLength + neighbourhoodLength * 2];  // LeftLack: [7] | RightLack: [7]
        for (int i = 0; i < values.Length; i++)
            values[i] = img.ImgArray[interval.RowId, ReflectIndex(interval.IntervalStartId - neighbourhoodLength + i, img.Width), channelId];

        return values;
    }

    /// <summary>
    /// Возвращает интервал с окрестностью, выходящей за пределы изображения
    /// </summary>
    /// <param name="interval"></param>
    /// <param name="requestedNeighbourhoodLength"></param>
    /// <returns></returns>
    public static byte[] GetIntervalWithNeighbourhood(byte[,] pixelsArray, ImageHorizontalIntervalInfo interval, int neighbourhoodLength = 2)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(neighbourhoodLength);

        int intervalLength = interval.IntervalEndId - interval.IntervalStartId + 1;  // LeftLack: 2 - 0 + 1 = 3 | RightLack: 12 - 10 + 1 = 3
        int width = pixelsArray.GetLength(1);

        var values = new byte[intervalLength + neighbourhoodLength * 2];  // LeftLack: [7] | RightLack: [7]
        for (int i = 0; i < values.Length; i++)
            values[i] = pixelsArray[interval.RowId, ReflectIndex(interval.IntervalStartId - neighbourhoodLength + i, width)];

        return values;
    }

    internal static int ReflectIndex(int index, int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);

        if (length == 1)
            return 0;

        int period = 2 * (length - 1);
        index %= period;

        if (index < 0)
            index += period;

        return index < length ? index : period - index;
    }

    /// <summary>Ограничивает значение [0..255] и возвращает как байт, отсекая дробную часть</summary>
    public static byte ToLimitedByte(double value) => (byte)Math.Max(0, Math.Min(value, 255));
    
    /// <summary>Ограничивает значение [0..255] и возвращает как байт, отсекая дробную часть</summary>
    public static byte ToLimitedByte(float value) => (byte)Math.Max(0, Math.Min(value, 255));

    public static double[,] ByteToDoubleMatrix(byte[,] matrix)
    {
        var doubleMatrix = new double[matrix.GetLength(0), matrix.GetLength(1)];
        for (int i = 0; i < matrix.GetLength(0); i++)
            for (int j = 0; j < matrix.GetLength(1); j++)
                doubleMatrix[i, j] = (double)matrix[i, j];
        return doubleMatrix;
    }

    public static byte[,] DoubleToByteMatrix(double[,] matrix)
    {
        var byteMatrix = new byte[matrix.GetLength(0), matrix.GetLength(1)];
        for (int i = 0; i < matrix.GetLength(0); i++)
            for (int j = 0; j < matrix.GetLength(1); j++)
                byteMatrix[i, j] = ToLimitedByte(matrix[i, j]);
        return byteMatrix;
    }

    // Переводит цветовой байт (RGB) в grayscale
    public static byte ToGrayscaleByte(byte red, byte green, byte blue, bool asAverage = false) => 
        asAverage ? (byte)((red + green + blue) / 3) : ToLimitedByte(red * .21f + green * .71f + blue * .071f);

    public static byte[,] ToGrayscale(ImageArray imageArray, bool useAveragedGrayscale = false) => 
        AnalysisSession.GetOrCreateCachedValue(imageArray.Image, ("gray", useAveragedGrayscale, false), () => CreateGrayscale(imageArray, useAveragedGrayscale, false));

    public static byte[,] ToGrayscale(LsbInvertedImageArray imageArray, bool useAveragedGrayscale = false) =>
        AnalysisSession.GetOrCreateCachedValue(imageArray.Source.Image, ("gray", useAveragedGrayscale, true), () => CreateGrayscale(imageArray.Source, useAveragedGrayscale, true));

    private static byte[,] CreateGrayscale(ImageArray imageArray, bool averaged, bool invertLsb)
    {
        int height = imageArray.Height;
        int width = imageArray.Width;
        var gimar = new byte[height, width];
        using var read = imageArray.Image.CreateBlocker();

        AnalysisParallel.For(0, height, y =>
        {
            var row = imageArray.Image.GetPixelRow(y);
            for (int x = 0; x < width; x++)
            {
                var p = row[x];
                if (invertLsb)
                    p = InvertLsb(p);

                gimar[y, x] = ToGrayscaleByte(p.Red, p.Green, p.Blue, averaged);
            }
        });

        return gimar;
    }

    public static byte[,] ToGrayscale(byte[,,] pixelsArray, bool useAveragedGrayscale = true)
    {
        int height = pixelsArray.GetLength(0);
        int width = pixelsArray.GetLength(1);
        int deep = pixelsArray.GetLength(2);
        if (deep != 3)
            throw new IncorrectValueException("Can't calculate grayscale byte if there not 3 bytes of pixel in origin array");
        // Перевод в grayscale
        var gimar = new byte[height, width];
        AnalysisParallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                var fullByte = new ScPixel(pixelsArray[y, x, 0], pixelsArray[y, x, 1], pixelsArray[y, x, 2]);
                var gbyte = ToGrayscaleByte(fullByte.Red, fullByte.Green, fullByte.Blue, useAveragedGrayscale);
                gimar[y, x] = gbyte;
            }
        });

        return gimar;
    }

    // Bresenham's Line Algorithm
    public static List<PixelInfo> GetPixelsOnLine(int y0, int x0, int y1, int x1)
    {
        bool steep = Math.Abs(y1 - y0) > Math.Abs(x1 - x0);
        if (steep)
        {
            (x0, y0) = (y0, x0);
            (x1, y1) = (y1, x1);
        }

        if (x0 > x1)
        {
            (x0, x1) = (x1, x0);
            (y0, y1) = (y1, y0);
        }

        int dx = x1 - x0;
        int dy = Math.Abs(y1 - y0);
        int error = dx / 2;
        int ystep = (y0 < y1) ? 1 : -1;
        int y = y0;

        var pixels = new List<PixelInfo>(dx + 1);

        for (int x = x0; x <= x1; x++)
        {
            pixels.Add(new PixelInfo 
            { 
                Y = steep ? x : y, 
                X = steep ? y : x 
            });

            error -= dy;
            if (error < 0)
            {
                y += ystep;
                error += dx;
            }
        }

        return pixels;
    }
}
