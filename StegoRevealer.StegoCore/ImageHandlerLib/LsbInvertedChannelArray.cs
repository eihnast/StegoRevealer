using StegoRevealer.StegoCore.CommonLib;

namespace StegoRevealer.StegoCore.ImageHandlerLib;

/// <summary>
/// Представление одного канала только для чтения с инвертированными НЗБ
/// </summary>
public readonly struct LsbInvertedChannelArray
{
    private readonly ImageOneChannelArray? _source;

    internal LsbInvertedChannelArray(ImageOneChannelArray source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
    }

    internal ImageOneChannelArray Source => _source ?? throw new InvalidOperationException("One channel array is not initialized");

    public int Height => _source?.Height ?? 0;
    public int Width => _source?.Width ?? 0;
    public ImgChannel Channel => Source.Channel;
    public bool IsEmpty => _source is null || _source.IsEmpty;

    /// <summary>Повторная инверсия возвращает исходный массив</summary>
    public ImageOneChannelArray Inverted => Source;

    public byte this[int y, int x] => Get(y, x);

    public byte Get(int y, int x) => PixelsTools.InvertLsb(Source.Get(y, x));
}
