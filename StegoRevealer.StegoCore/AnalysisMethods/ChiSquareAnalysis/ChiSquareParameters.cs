using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.ImageHandlerLib.Blocks;

namespace StegoRevealer.StegoCore.AnalysisMethods.ChiSquareAnalysis;

/// <summary>
/// Параметры метода стегоанализа по критерию Хи-квадрат
/// </summary>
public class ChiSquareParameters
{
    private ImageHandler _image;

    /// <summary>
    /// Изображение
    /// </summary>
    public ImageHandler Image
    {
        get => _image;
        set
        {
            if (BlockWidth == _image.Width || BlockWidth > value.Width)
                BlockWidth = value.Width;
            if (BlockHeight == _image.Height || BlockHeight > value.Height)
                BlockHeight = value.Height;
            _image = value;
            UpdateBlocks(false);
        }
    }

    /// <summary>
    /// Матрица блоков изображения
    /// </summary>
    public ImageBlocks ImgBlocks { get; private set; }

    /// <summary>
    /// Визуализировать подозрительную область
    /// </summary>
    public bool Visualize { get; set; } = false;

    /// <summary>
    /// Вертикальный обход по массиву пикселей<br/>
    /// Горизонтальный обход: сначала слева направо, потом сверху вниз<br/>
    /// Вертикальный обход: сначала сверху вниз, потом слева направо
    /// </summary>
    public TraverseType TraverseType { get; set; } = TraverseType.Horizontal;

    /// <summary>
    /// Применять ли алгоритм по отдельности для каждого канала<br/>
    /// Игнорирует настройку UseUnitedCnum
    /// </summary>
    public bool UseSeparateChannelsCalc { get; set; } = false;
    // Эмпирически - для общей гистограммы результаты лучше, вероятно, т.к. больше статистических данных

    /// <summary>
    /// Описывает варинт формирования массива Carr - ColorsArray<br/>
    /// false: будут отдельно считаться количество интенсивности цветов в каждом канале<br/>
    /// true: будет считаться общее количество интенсивности цветов без учёта канала<br/>
    /// Не учитывается, если включён UseSeparateChannelsCalc
    /// </summary>
    public bool UseUnitedCnum { get; set; } = true;

    /// <summary>
    /// Учитывать ли подсчёт цветов предыдущих блоков при оценке текущего (режим подсчёта с накоплением)<br/>
    /// (повышение чувствительности при низкой плотности встраивания и устойчивости к локальным флуктуациям в блоках, более надёжная оценка теоретических частот)
    /// </summary>
    public bool UsePreviousCnums { get; set; } = true;

    /// <summary>
    /// Согласовывать сумму ожидаемых частот с суммой наблюдаемых перед расчётом статистики Пирсона.<br/>
    /// Учитывает общую долю нулей и единиц в текущей выборке вместо требования строго равных долей.<br/>
    /// При накоплении нормируется вся накопленная выборка, иначе — только текущий блок.
    /// </summary>
    public bool NormalizeExpectedFrequencies { get; set; } = true;

    /// <summary>
    /// Исключать ли из анализа пары, где ожидаемая величина (частота цвета) (соответсвенно, и наблюдаемая) = 0
    /// </summary>
    public bool ExcludeZeroPairs { get; set; } = true;

    /// <summary>
    /// Пропускать проверки, в которых после исключения и объединения категорий осталась всего одна категория<br/>
    /// При выключении настройки сохраняется расчёт для одной категории с одной степенью свободы.
    /// </summary>
    public bool ExcludeOneColorBlocks { get; set; } = true;

    /// <summary>
    /// Объединять ли низкочастотные категории (массивов ожидаемых и наблюдаемых частот цветов) вместе
    /// </summary>
    public bool UseUnifiedCategories { get; set; } = true;

    /// <summary>
    /// Категори с частотой ниже либо равной этой будут объединены
    /// </summary>
    public int UnifyingCategoriesThreshold { get; set; } = 4;

    /// <summary>
    /// Порог значения p-value в диапазоне от 0 до 1 включительно.<br/>
    /// Если p-value выше порога, фиксируется обнаружение встраивания
    /// </summary>
    public double Threshold { get; set; } = 0.95;

    /// <summary>
    /// Анализируемые каналы
    /// </summary>
    public UniqueList<ImgChannel> Channels { get; }
        = new UniqueList<ImgChannel> { ImgChannel.Red, ImgChannel.Green, ImgChannel.Blue };


    // Параметры блоков - влияют на формирование матрицы блоков

    private int _blockWidth;
    private int _blockHeight;

    /// <summary>
    /// Ширина анализируемого блока
    /// </summary>
    public int BlockWidth
    {
        get => _blockWidth;
        set
        {
            _blockWidth = value;
            UpdateBlocks();
        }
    }

    /// <summary>
    /// Высота анализируемого блока
    /// </summary>
    public int BlockHeight
    {
        get => _blockHeight;
        set
        {
            _blockHeight = value;
            UpdateBlocks();
        }
    }


    /// <summary>
    /// Добавлять по одному условному наблюдению для сглаживания частот<br/>
    /// При накоплении добавляются один раз перед обходом, без накопления — перед каждым блоком<br/>
    /// </summary>
    public bool UseIncreasedCnum { get; set; } = false;  // Не использовать


    public ChiSquareParameters(ImageHandler image)
    {
        ArgumentNullException.ThrowIfNull(image);
        _image = image;
        _blockWidth = Image.Width;  // По умолчанию анализ ведётся по строкам
        _blockHeight = 1;

        var blockParameters = new ImageBlocksParameters(Image, BlockWidth, BlockHeight);
        ImgBlocks = new ImageBlocks(blockParameters);
    }


    // Вспомогательные методы

    public void Validate()
    {
        if (!double.IsFinite(Threshold) || Threshold < 0 || Threshold > 1)
            throw new ArgumentOutOfRangeException(nameof(Threshold), "The p-value threshold must be finite and between 0 and 1 inclusive.");
        if (Channels.Count == 0)
            throw new ArgumentException("At least one channel must be selected.", nameof(Channels));
        if (Channels.Any(channel => !Enum.IsDefined(channel)))
            throw new ArgumentException("The selected channel is not supported.", nameof(Channels));
        if (Channels.Distinct().Count() != Channels.Count)
            throw new ArgumentException("Selected channels must be distinct.", nameof(Channels));
        if (!Enum.IsDefined(TraverseType))
            throw new ArgumentOutOfRangeException(nameof(TraverseType));
        if (UseUnifiedCategories)
            ArgumentOutOfRangeException.ThrowIfNegative(UnifyingCategoriesThreshold);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(BlockWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(BlockHeight);
    }

    /// <summary>
    /// Пересоздаёт матрицу блоков, если ширина или высота блока изменились
    /// </summary>
    private void UpdateBlocks(bool onlyForAnotherSizes = true)
    {
        if (!onlyForAnotherSizes || (BlockWidth != ImgBlocks.BlockWidth || BlockHeight != ImgBlocks.BlockHeight))
        {
            var blockParameters = new ImageBlocksParameters(Image, BlockWidth, BlockHeight);
            ImgBlocks = new ImageBlocks(blockParameters);
        }
    }

    /// <summary>
    /// Возвращает параметры обхода для текущих параметров метода стегоанализа
    /// </summary>
    public BlocksTraverseOptions GetTraversalOptions() =>
        new BlocksTraverseOptions(channels: Channels, traverseType: TraverseType);

    /// <summary>Совпадают ли все настройки расчёта и визуализации для совместного анализа</summary>
    internal bool HasSameSettings(ChiSquareParameters other)
    {
        return ReferenceEquals(Image.GetScImage(), other.Image.GetScImage()) &&
            BlockWidth == other.BlockWidth && BlockHeight == other.BlockHeight &&
            TraverseType == other.TraverseType && Channels.SequenceEqual(other.Channels) &&
            Visualize == other.Visualize && UseSeparateChannelsCalc == other.UseSeparateChannelsCalc &&
            UseUnitedCnum == other.UseUnitedCnum && UsePreviousCnums == other.UsePreviousCnums &&
            NormalizeExpectedFrequencies == other.NormalizeExpectedFrequencies &&
            ExcludeZeroPairs == other.ExcludeZeroPairs && ExcludeOneColorBlocks == other.ExcludeOneColorBlocks &&
            UseUnifiedCategories == other.UseUnifiedCategories &&
            UnifyingCategoriesThreshold == other.UnifyingCategoriesThreshold &&
            Threshold == other.Threshold && UseIncreasedCnum == other.UseIncreasedCnum;
    }
}
