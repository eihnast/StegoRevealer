using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.Logger;

namespace StegoRevealer.StegoCore.AnalysisMethods.RsMethod;

/// <summary>
/// Результаты метода стегоанализа Regular-Singular
/// </summary>
public class RsResult : LoggedResult, ILoggedAnalysisResult
{
    /// <inheritdoc/>
    public LoggedResult AsLog()
    {
        return this;
    }


    /// <summary>
    /// Усреднённый относительный объём сообщения
    /// </summary>
    public double MessageRelativeVolume { get; set; } = double.NaN;

    /// <summary>
    /// Относительные объёмы сообщения по каналам
    /// </summary>
    public Dictionary<ImgChannel, double> MessageRelativeVolumesByChannels { get; set; } = new Dictionary<ImgChannel, double>()
    {
        { ImgChannel.Red, double.NaN },
        { ImgChannel.Green, double.NaN },
        { ImgChannel.Blue, double.NaN }
    };

    /// <summary>
    /// Время, затраченное на анализ
    /// </summary>
    public long ElapsedTime { get; set; }


    public RsResult() { }
}
