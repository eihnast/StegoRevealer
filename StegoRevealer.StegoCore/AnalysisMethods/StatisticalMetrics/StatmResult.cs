using StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Entities;
using StegoRevealer.StegoCore.Logger;

namespace StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics;

/// <summary>
/// Результаты оценки статистических показателей
/// </summary>
public class StatmResult : LoggedResult, ILoggedAnalysisResult
{
    /// <inheritdoc/>
    public LoggedResult AsLog()
    {
        return this;
    }

    // Результаты

    /// <summary>
    /// Интенсивность шума по Методу 2
    /// </summary>
    public double NoiseValue { get; set; }

    /// <summary>
    /// Резкость изображения
    /// </summary>
    public double SharpnessValue { get; set; }

    /// <summary>
    /// Размытость изображения
    /// </summary>
    public double BlurValue { get; set; }

    /// <summary>
    /// Контраст изображения: по умолчанию 100 * Scale распределения локальных контрастов<br/>
    /// При ContrastCalcUseScale = false возвращается исходный Shape
    /// </summary>
    public double ContrastValue { get; set; }

    /// <summary>
    /// Энтропия
    /// </summary>
    public EntropyData EntropyValues { get; set; } = new();

    /// <summary>
    /// Время, затраченное на анализ
    /// </summary>
    public long ElapsedTime { get; set; }


    public StatmResult() { }
}
