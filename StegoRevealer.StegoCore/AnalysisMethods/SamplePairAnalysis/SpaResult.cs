using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.Logger;

namespace StegoRevealer.StegoCore.AnalysisMethods.SamplePairAnalysis;

/// <summary>
/// Результаты метода стегоанализа SPA
/// </summary>
public class SpaResult : LoggedResult, ILoggedAnalysisResult
{
    /// <inheritdoc/>
    public LoggedResult AsLog()
    {
        return this;
    }

    /// <summary>
    /// Усреднённый оценённый относительный объём встроенных данных
    /// </summary>
    public double MessageRelativeVolume { get; set; } = double.NaN;

    /// <summary>
    /// Оценённые относительные объёмы встроенных данных
    /// </summary>
    public Dictionary<ImgChannel, double> MessageRelativeVolumesByChannels { get; set; } = new();

    /// <summary>
    /// Время, затраченное на анализ
    /// </summary>
    public long ElapsedTime { get; set; }


    public SpaResult() { }
}
