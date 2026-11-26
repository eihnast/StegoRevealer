using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.Logger;

namespace StegoRevealer.StegoCore.AnalysisMethods.FanAnalysis;

/// <summary>
/// Результаты стегоанализа метода анализа аддитивного шума
/// </summary>
public class FanResult : LoggedResult, ILoggedAnalysisResult
{
    /// <inheritdoc/>
    public LoggedResult AsLog()
    {
        return this;
    }


    /// <summary>
    /// Шесть координат COM в порядке R,G; G,B; B,R. Частоты 0…127, включая DC.
    /// </summary>
    public IEnumerable<double> ComsList { get; set; } = new List<double>();

    /// <summary>
    /// Обнаружено ли скрытие двухклассовым байесовским классификатором FAN
    /// </summary>
    public bool IsHidingDetected { get; set; } = false;

    /// <summary>
    /// Расстояние Махаланобиса до класса чистых изображений.
    /// </summary>
    public double? MahalanobisDistance { get; set; }

    /// <summary>
    /// log(p(COM|stego) / p(COM|cover)). Сравнивается с log(Threshold).
    /// При невозможности классификации остаётся null.
    /// </summary>
    public double? DecisionScore { get; set; }

    /// <summary>
    /// Время, затраченное на анализ
    /// </summary>
    public long ElapsedTime { get; set; }


    public FanResult() { }
}
