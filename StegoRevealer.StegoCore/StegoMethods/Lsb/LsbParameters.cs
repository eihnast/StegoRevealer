using System.Collections;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.CommonLib.Exceptions;
using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevealer.StegoCore.StegoMethods.Lsb;

/*
 * ПАРАМЕТРЫ МЕТОДА СКРЫТИЯ В НЗБ
 * Изменение Data (скрываемых данных), StartPixels (стартовых пикселей) и LsbNum (количества используемых НЗБ)
 *   вызывает метод RepairStartPixels, который перерасчитывает стартовые пиксели исходя из объёма, необходимого
 *   для скрытия всей информации.
 *   Т.е. если при текущем выборе стартовых пикселей скрыть указанный объём информации невозможно,
 *   стартовые пиксели будут "сдвигаться" к началу, чтобы имелась возможность уместить все данные.
 * (!) Общий принцип: ОБЪЁМ ДАННЫХ ВАЖНЕЕ ВЫБОРА СТАРТОВЫХ ПИКСЛЕЙ.
 * Если объём данных больше либо равен ёмкости контейнера (с учётом числа НЗБ), то используется вся ёмкость.
 * Псевдослучайное скрытие не учитывает ограничения, заданные стартовыми пикселям.
 * Последовательное скрытие не учитывает заданное значение ключа ГПСЧ (Seed).
 */

/// <summary>
/// Параметры НЗБ-стеганографии
/// </summary>
public class LsbParameters : StegoMethodParams, IParams
{
    /// <inheritdoc/>
    public override StegoOperationType StegoOperation { get; set; } = StegoOperationType.Hiding;

    /// <inheritdoc/>
    public override int? Seed { get; set; } = null;

    private string _data = "";
    private BitArray _dataAsBitArray = new BitArray(0);

    /// <inheritdoc/>
    public override string Data
    {
        get
        {
            return _data;
        }
        set
        {
            if (StegoOperation is StegoOperationType.Hiding)
            {
                _data = value;
                _dataAsBitArray = StringBitsTools.StringToBitArray(value, linearBitArrays: true);
                RepairStartPixels();
            }
        }
    }

    /// <inheritdoc/>
    public override BitArray DataBitArray { get { return _dataAsBitArray; } }

    /// <inheritdoc/>
    public override int DataBitLength { get { return _dataAsBitArray.Length; } }


    // Количество извлекаемых бит информации и цветовых байт изображения
    private int _toExtractBitLength = 0;

    /// <inheritdoc/>
    public override int ToExtractBitLength
    {
        get
        {
            return _toExtractBitLength > 0 ? _toExtractBitLength : Convert.ToInt32((long)GetAvailableColorBytesNum() * LsbNum);
        }
        set
        {
            _toExtractBitLength = value;
        }
    }

    /// <inheritdoc/>
    public override int ToExtractColorBytesNum { get { return Math.Min(GetAvailableColorBytesNum(), GetNeededColorBytesNum(ToExtractBitLength)); } }


    /// <inheritdoc/>
    public override UniqueList<ImgChannel> Channels { get; }
        = new UniqueList<ImgChannel> { ImgChannel.Red, ImgChannel.Green, ImgChannel.Blue };

    /// <inheritdoc/>
    public override bool InterlaceChannels { get; set; } = true;  // Чередовать ли каналы при скрытии (иначе - поканально)

    /// <inheritdoc/>
    public override TraverseType TraverseType { get; set; } = TraverseType.Horizontal;  // Тип обхода массива пикселей (блоков)


    // Стартовые индексы

    private StartValues _startPixels = GetDefaultStartPixels();

    /// <inheritdoc/>
    public StartValues StartPixels
    {
        get
        {
            var values = new StartValues();

            foreach (var channel in Channels)
                values[channel] = _startPixels.HasValueForChannel(channel) ? _startPixels[channel] : 0;

            return values;
        }
        set
        {
            if (value.Length != Channels.Count)
                throw new ArgumentException("Number of StartPixels is not equal Channels number");

            int pixelsNum = Image.Width * Image.Height;

            foreach (var channel in Channels)
            {
                if (!value.HasValueForChannel(channel) || value[channel] < 0 || value[channel] > pixelsNum)
                    throw new ArgumentOutOfRangeException(nameof(value));
            }

            _startPixels = new StartValues(value);
            RepairStartPixels();
        }
    }

    /// <inheritdoc/>
    public override StartValues StartPoints
    {
        get { return StartPixels; }
        set { StartPixels = value; }
    }


    private int _lsbNum = 1;

    /// <summary>
    /// Количество НЗБ (бит), используемых для скрытия
    /// </summary>
    public int LsbNum
    {
        get
        {
            return _lsbNum;
        }
        set
        {
            if (value < 1 || value > 8)
                throw new ArgumentOutOfRangeException(nameof(value), "LSB number must be from 1 to 8");

            _lsbNum = value;
            RepairStartPixels();
        }
    }


    /// <summary>
    /// Возвращает стандарный список стартовых пикселей
    /// </summary>
    private static StartValues GetDefaultStartPixels()
    {
        return new StartValues(
            (ImgChannel.Red, 0),
            (ImgChannel.Green, 0),
            (ImgChannel.Blue, 0)
        );
    }


    public LsbParameters(ImageHandler imgHandler) : base(imgHandler) { }


    /// <inheritdoc/>
    public override void Reset()
    {
        Seed = null;
        InterlaceChannels = true;
        LsbNum = 1;

        Channels.Clear();
        Channels.AddRange([ImgChannel.Red, ImgChannel.Green, ImgChannel.Blue]);
        _startPixels = GetDefaultStartPixels();

        _toExtractBitLength = 0;
        Data = "";
    }

    /// <summary>Количество доступных цветовых байт с учётом стартовых индексов</summary>
    public int GetAvailableColorBytesNum()
    {
        int pixelsNum = Image.Width * Image.Height;
        long available = 0;
        var starts = StartPixels;

        foreach (var channel in Channels)
        {
            int start = Seed.HasValue ? 0 : starts[channel];

            if (start < 0 || start > pixelsNum)
                throw new ArgumentOutOfRangeException(nameof(StartPixels));

            available += pixelsNum - start;
        }

        return Convert.ToInt32(available);
    }

    // Количество цветовых байт, которое необходимо для сокрытия (извлечения) всей информации (с учётом числа НЗБ)
    /// <inheritdoc/>
    public override int GetNeededColorBytesNum(int? dataBitLength = null)
    {
        if (dataBitLength is null)
            dataBitLength = DataBitLength;

        return Convert.ToInt32(((long)dataBitLength.Value + LsbNum - 1) / LsbNum);
    }

    /// <summary>
    /// Изменение начальных индексов для обеспечения возможности скрытия всей информации
    /// </summary>
    private void RepairStartPixels()
    {
        if (StegoOperation is StegoOperationType.Extracting || Data.Length == 0 || Channels.Count == 0 || Seed.HasValue)
            return;

        int neededBytes = GetNeededColorBytesNum();
        int allBytes = Convert.ToInt32((long)Image.Width * Image.Height * Channels.Count);

        if (neededBytes >= allBytes)
        {
            _startPixels = StartValues.GetZeroStartValues(Channels);
            return;
        }

        int missingBytes = neededBytes - GetAvailableColorBytesNum();
        while (missingBytes > 0)
        {
            foreach (var channel in Channels)
            {
                if (missingBytes == 0)
                    break;

                if (_startPixels.HasValueForChannel(channel) && _startPixels[channel] > 0)
                {
                    _startPixels[channel]--;
                    missingBytes--;
                }
            }
        }
    }
}
