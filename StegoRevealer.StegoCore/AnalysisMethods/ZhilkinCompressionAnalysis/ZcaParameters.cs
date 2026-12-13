using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.ImageHandlerLib.Blocks;

namespace StegoRevealer.StegoCore.AnalysisMethods.ZhilkinCompressionAnalysis;

/// <summary>
/// Параметры метода стегоанализа сжатием по Жилкину.
/// </summary>
public class ZcaParameters
{
    private ImageHandler _image;
    private ImageBlocks? _blocks;
    private int _blockWidth = 16;
    private int _blockHeight = 16;

    /// <summary>
    /// Анализируемое изображение
    /// </summary>
    public ImageHandler Image
    {
        get => _image;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            _image = value;
            _blocks = null;
        }
    }

    /// <summary>
    /// Анализируемые каналы
    /// </summary>
    public UniqueList<ImgChannel> Channels { get; }
        = new UniqueList<ImgChannel> { ImgChannel.Red, ImgChannel.Green, ImgChannel.Blue };

    /// <summary>
    /// Порог абсолютной разности степеней сжатия исходного блока и блока
    /// со случайными НЗБ: |Lисх - Lслуч| / N, где N - число исходных байтов.
    /// Блок считается подозрительным, если разность не превышает порог.
    /// </summary>
    public double CompressionDifferenceThreshold { get; set; } = 0.024;  
    // 0.008 (меньше ошибок 1 рода) / 0.016 ("золотая середина") / 0.024 (пока что эмпирически лучшее в SR)

    /// <summary>
    /// Объединять выбранные каналы внутри каждого блока в одну последовательность.
    /// Если false - каждый канал анализируется отдельно, затем решения каналов
    /// объединяются строгим большинством. Поканальный режим экспериментальный.
    /// </summary>
    public bool CombineChannels { get; set; } = true;

    /// <summary>
    /// Алгоритм сжатия.
    /// </summary>
    public CompressingAlgorithm CompressingAlgorithm { get; set; } = CompressingAlgorithm.ZIP;

    /// <summary>
    /// Начальное значение генератора случайных НЗБ.
    /// </summary>
    public int? RandomSeed { get; set; }


    // Размеры блоков. Неполные блоки справа и снизу всегда отбрасываются.

    /// <summary>
    /// Ручная ширина блока. Используется, когда UseAutomaticBlockSize = false.
    /// </summary>
    public int BlockWidth
    {
        get => _blockWidth;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);

            _blockWidth = value;
            _blocks = null;
        }
    }

    /// <summary>
    /// Ручная высота блока. Используется, когда UseAutomaticBlockSize = false.
    /// </summary>
    public int BlockHeight
    {
        get => _blockHeight;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);

            _blockHeight = value;
            _blocks = null;
        }
    }

    /// <summary>
    /// Подбирать сторону блока по площади изображения.
    /// </summary>
    public bool UseAutomaticBlockSize { get; set; } = true;

    /// <summary>
    /// Целевоео число блоков.
    /// </summary>
    public int AutomaticTargetBlockCount { get; set; } = 1024;

    /// <summary>
    /// Минимальная сторона автоматически выбранного блока.
    /// </summary>
    public int MinimumAutomaticBlockSize { get; set; } = 16;

    /// <summary>
    /// Максимальная сторона автоматически выбранного блока.
    /// </summary>
    public int MaximumAutomaticBlockSize { get; set; } = 64;

    /// <summary>
    /// Матрица блоков.
    /// Пересоздаётся при смене изображения или размера блока.
    /// </summary>
    public ImageBlocks ImgBlocks
    {
        get
        {
            var size = GetRealBlockSize();

            if (_blocks is null || !ReferenceEquals(_blocks.Image, Image) || _blocks.BlockWidth != size.Width || _blocks.BlockHeight != size.Height)
            {
                var blockParameters = new ImageBlocksParameters(Image, size.Width, size.Height)
                {
                    OnlyWholeBlocks = true
                };

                _blocks = new ImageBlocks(blockParameters);
            }

            return _blocks;
        }
    }


    public ZcaParameters(ImageHandler image)
    {
        ArgumentNullException.ThrowIfNull(image);
        _image = image;
    }

    /// <summary>
    /// Возвращает реальные ширину и высоту блока.
    /// </summary>
    public (int Width, int Height) GetRealBlockSize()
    {
        if (!UseAutomaticBlockSize)
        {
            if (BlockWidth > Image.Width || BlockHeight > Image.Height)
                throw new ArgumentException("The image must contain at least one complete ZCA block.");

            return (BlockWidth, BlockHeight);
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(AutomaticTargetBlockCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MinimumAutomaticBlockSize);

        if (MaximumAutomaticBlockSize < MinimumAutomaticBlockSize)
            throw new ArgumentOutOfRangeException(nameof(MaximumAutomaticBlockSize));

        int maximumSize = Math.Min(MaximumAutomaticBlockSize, Math.Min(Image.Width, Image.Height));
        if (maximumSize < MinimumAutomaticBlockSize)
            throw new ArgumentException("The image is smaller than the minimum automatic ZCA block size.");

        double pixelsPerBlock = (double)Image.Width * Image.Height / AutomaticTargetBlockCount;
        int blockSize = (int)Math.Round(Math.Sqrt(pixelsPerBlock), MidpointRounding.AwayFromZero);

        blockSize = Math.Clamp(blockSize, MinimumAutomaticBlockSize, maximumSize);
        return (blockSize, blockSize);
    }

    public void Validate()
    {
        if (Channels.Count == 0)
            throw new ArgumentException("At least one RGB channel must be selected.", nameof(Channels));
        if (Channels.Any(channel => channel is not (ImgChannel.Red or ImgChannel.Green or ImgChannel.Blue)))
            throw new ArgumentException("Only Red, Green and Blue channels are supported.", nameof(Channels));
        if (Channels.Distinct().Count() != Channels.Count)
            throw new ArgumentException("Selected channels must be distinct.", nameof(Channels));
        if (!double.IsFinite(CompressionDifferenceThreshold) || CompressionDifferenceThreshold < 0)
            throw new ArgumentOutOfRangeException(nameof(CompressionDifferenceThreshold));
        if (!Enum.IsDefined(CompressingAlgorithm))
            throw new ArgumentOutOfRangeException(nameof(CompressingAlgorithm));

        var blocks = ImgBlocks;
        long pixelsPerBlock = (long)blocks.BlockWidth * blocks.BlockHeight;
        int channelsPerSequence = CombineChannels ? Channels.Count : 1;
        if (pixelsPerBlock > Array.MaxLength / channelsPerSequence)
            throw new ArgumentException("The ZCA block is too large for a byte array.");
    }
}
