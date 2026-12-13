using StegoRevealer.StegoCore.CommonLib;

namespace StegoRevealer.StegoCore.ImageHandlerLib;

/// <summary>
/// Представление массива пикселей только для чтения с инвертированными НЗБ
/// </summary>
public readonly struct LsbInvertedImageArray
{
    private readonly ImageArray? _source;

    internal LsbInvertedImageArray(ImageArray source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
    }

    internal ImageArray Source => _source ?? throw new InvalidOperationException("Image array is not initialized");

    public int Height => _source?.Height ?? 0;
    public int Width => _source?.Width ?? 0;
    public int Depth => _source?.Depth ?? 0;
    public bool IsEmpty => _source is null || _source.IsEmpty;

    /// <summary>Повторная инверсия возвращает исходный массив</summary>
    public ImageArray Inverted => Source;

    public ScPixel this[int y, int x] => Get(y, x);
    public byte this[int y, int x, int channel] => Get(y, x, channel);

    public ScPixel Get(int y, int x) => PixelsTools.InvertLsb(Source.Get(y, x));
    public byte Get(int y, int x, int channel) => PixelsTools.InvertLsb(Source.Get(y, x, channel));
}
