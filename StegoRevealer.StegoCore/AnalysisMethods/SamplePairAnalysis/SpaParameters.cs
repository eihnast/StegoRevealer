using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.CommonLib.ScTypes;

namespace StegoRevealer.StegoCore.AnalysisMethods.SamplePairAnalysis;

/// <summary>
/// Параметры метода стегоанализа SPA
/// </summary>
public class SpaParameters
{
    public ImageHandler Image { get; set; }

    /// <summary>
    /// Вариант реализации метода
    /// </summary>
    public SpaVersion MethodVersion { get; set; } = SpaVersion.Original;

    /// <summary>
    /// Направление анализа пар пикселей (если не включён UseDoubleDirection)
    /// </summary>
    public PairDirection Direction { get; set; } = PairDirection.Horizontal;

    /// <summary>
    /// Выполнять двухпроходный алгоритм (с горизонтальным и вертикальным направлением анализа)<br/>
    /// Игнрирует параметр Direction<br/>
    /// Всегда активен для реализации StegExpose
    /// </summary>
    public bool UseDoubleDirection { get; set; } = true;

    /// <summary>
    /// Анализируемые каналы
    /// </summary>
    public UniqueList<ImgChannel> Channels { get; }
        = new UniqueList<ImgChannel> { ImgChannel.Red, ImgChannel.Green, ImgChannel.Blue };

    public SpaParameters(ImageHandler image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Image = image;
    }

    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Image);
        if (!Enum.IsDefined(MethodVersion))
            throw new ArgumentOutOfRangeException(nameof(MethodVersion));
        if (MethodVersion == SpaVersion.Original && !UseDoubleDirection && !Enum.IsDefined(Direction))
            throw new ArgumentOutOfRangeException(nameof(Direction));
        if (Channels.Count == 0)
            throw new ArgumentException("At least one channel must be selected.", nameof(Channels));
        if (Channels.Any(channel => !Enum.IsDefined(channel)))
            throw new ArgumentException("The selected channel is not supported.", nameof(Channels));
        if (Channels.Distinct().Count() != Channels.Count)
            throw new ArgumentException("Selected channels must be distinct.", nameof(Channels));
    }
}
