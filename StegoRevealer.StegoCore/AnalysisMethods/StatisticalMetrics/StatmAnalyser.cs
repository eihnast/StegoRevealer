using StegoRevealer.StegoCore.CommonLib;
using System.Diagnostics;
using System.Reflection;
using StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Calculators;
using StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics.Entities;
using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics;

/// <summary>
/// Анализатор статистических метрик изображения -
/// показателей визуального искажения
/// </summary>
public class StatmAnalyser
{
    /// <summary>
    /// Параметры метода
    /// </summary>
    public StatmParameters Params { get; set; }

    /// <summary>
    /// Внутренний метод-прослойка для записи в лог
    /// </summary>
    private Action<string> _writeToLog = (string str) => new string(str);

    // private bool _verboseLog = false;


    public StatmAnalyser(ImageHandler image)
    {
        Params = new StatmParameters(image);
    }

    public StatmAnalyser(StatmParameters parameters)
    {
        Params = parameters;
    }


    /// <summary>
    /// Запуск анализа
    /// </summary>
    /// <param name="verboseLog">Вести подробный лог</param>
    public StatmResult Analyse(bool verboseLog = false)
    {
        using var session = AnalysisSession.Enter(Params.Image);
        var timer = Stopwatch.StartNew();

        var result = new StatmResult();
        _writeToLog = result.LogInfo;
        _writeToLog($"Started quality characteristics calculation for image '{Params.Image.ImgName}'");

        try
        {
            AnalyseInner(result);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            result.LogError($"Fatal error while executing quality characteristics calculation: [{ex.GetType().Name}] {ex.Message}");
            result.MethodSuccessful = false;
        }

        timer.Stop();
        _writeToLog($"Quality characteristics calculation ended for {timer.ElapsedMilliseconds} ms");

        result.ElapsedTime = timer.ElapsedMilliseconds;
        return result;
    }

    public void AnalyseInner(StatmResult result)
    {
        using var session = AnalysisSession.Enter(Params.Image);

        result.NoiseValue = new NoiseCalculator(Params).CalcNoiseLevel(NoiseCalculator.NoiseCalculationMethod.Method2);  // Шум
        result.SharpnessValue = new SharpnessCalculator(Params).CalcSharpness();  // Резкость
        result.BlurValue = new BlurCalculator(Params).CalcBlur();  // Размытость

        result.ContrastValue = new ContrastCalculator(Params).CalcContrast();  // Контраст
        result.EntropyValues = new EntropyCalculator(Params).CalcEntropy();
    }
}
