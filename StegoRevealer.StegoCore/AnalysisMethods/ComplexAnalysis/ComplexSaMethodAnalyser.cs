using System.Diagnostics;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.DecisionModule;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.AnalysisMethods.ChiSquareAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.RsMethod;
using StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics;

namespace StegoRevealer.StegoCore.AnalysisMethods.ComplexAnalysis;

public class ComplexSaMethodAnalyser
{
    private const string MethodName = "Complex Steganalysis Method";

    /// <summary>
    /// Параметры метода
    /// </summary>
    public ComplexSaMethodParameters Params { get; set; }

    /// <summary>
    /// Внутренний метод-прослойка для записи в лог
    /// </summary>
    private Action<string>? _writeToLog = null;
    private bool _verboseLog = false;
    private readonly RsResult? _existingRsResult;
    private readonly StatmResult? _existingStatmResult;
    private readonly ChiSquareResult? _existingChiSquareResult;
    private readonly KzhaResult? _existingKzhaResult;

    public ComplexSaMethodAnalyser(ImageHandler image)
    {
        Params = new ComplexSaMethodParameters(image);
    }

    public ComplexSaMethodAnalyser(ComplexSaMethodParameters parameters)
    {
        Params = parameters;
    }

    internal ComplexSaMethodAnalyser(
        ComplexSaMethodParameters parameters, 
        RsResult? rsResult, 
        StatmResult? statmResult,
        ChiSquareResult? chiSquareResult = null, 
        KzhaResult? kzhaResult = null) 
        : this(parameters)
    {
        _existingRsResult = rsResult;
        _existingStatmResult = statmResult;
        _existingChiSquareResult = chiSquareResult;
        _existingKzhaResult = kzhaResult;
    }

    /// <summary>
    /// Запуск стегоанализа
    /// </summary>
    /// <param name="verboseLog">Вести подробный лог</param>
    public ComplexSaMethodResult Analyse(bool verboseLog = false)
    {
        using var session = AnalysisSession.Enter(Params.Image);

        _verboseLog = verboseLog;
        var result = new ComplexSaMethodResult();
        var timer = Stopwatch.StartNew();  // Запуск таймера - подсчёт времени работы непосредственно методов стегоанализа

        _writeToLog = result.LogInfo;
        _writeToLog($"Started steganalysis by method '{MethodName}' for image '{Params.Image.ImgName}'");

        try
        {
            AnalyseInner(result).GetAwaiter().GetResult();
            ProcessResults(result, timer);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            result.LogError($"Fatal error while executing '{MethodName}': [{ex.GetType().Name}] {ex.Message}");
            result.MethodSuccessful = false;
        }

        timer.Stop();  // Остановка таймера
        _writeToLog($"Steganalysis by method '{MethodName}' ended for {timer.ElapsedMilliseconds} ms");
        result.ElapsedTime = timer.ElapsedMilliseconds;

        return result;
    }

    public Task AnalyseInner(ComplexSaMethodResult result)
    {
        using var session = AnalysisSession.Enter(Params.Image);

        result.ChiSquareHorizontalResult = _existingChiSquareResult ?? new ChiSquareAnalyser(Params.Image).Analyse(_verboseLog);

        var verticalChiSquareParameters = new ChiSquareParameters(Params.Image)
        {
            TraverseType = TraverseType.Vertical,
            BlockWidth = 1,
            BlockHeight = Params.Image.Height
        };

        result.ChiSquareVerticalResult = new ChiSquareAnalyser(verticalChiSquareParameters).Analyse(_verboseLog);
        result.RsResult = _existingRsResult ?? new RsAnalyser(Params.Image).Analyse(_verboseLog);

        result.KzhaHorizontalResult = _existingKzhaResult ?? new KzhaAnalyser(Params.Image).Analyse(_verboseLog);
        result.KzhaVerticalResult = new KzhaAnalyser(new KzhaParameters(Params.Image) { TraverseType = TraverseType.Vertical }).Analyse(_verboseLog);
        result.StatmResult = _existingStatmResult ?? new StatmAnalyser(Params.Image).Analyse(_verboseLog);

        if (!result.ChiSquareHorizontalResult.MethodSuccessful || !result.ChiSquareVerticalResult.MethodSuccessful ||
            !result.RsResult.MethodSuccessful || !result.KzhaHorizontalResult.MethodSuccessful ||
            !result.KzhaVerticalResult.MethodSuccessful || !result.StatmResult.MethodSuccessful)
            throw new InvalidOperationException("One of analysis methods failed, a decision cannot be calculated");

        if (!result.ChiSquareHorizontalResult.HasVolumeEstimate || !result.ChiSquareVerticalResult.HasVolumeEstimate)
        {
            result.InsufficientData = true;
            throw new InvalidOperationException("Insufficient data for a CSA volume estimate; a complex decision cannot be calculated");
        }

        return Task.CompletedTask;
    }

    private ComplexSaMethodResult ProcessResults(ComplexSaMethodResult complexSaMethodResults, Stopwatch timer)
    {
        int pixelsNum = Params.Image.Width * Params.Image.Height;
        // Формирование вывода
        var featuresValues = new SaDecisionFeatures
        {
            ChiSquareHorizontalVolume = complexSaMethodResults.ChiSquareHorizontalResult.MessageRelativeVolume,
            ChiSquareVerticalVolume = complexSaMethodResults.ChiSquareVerticalResult.MessageRelativeVolume,
            RsVolume = complexSaMethodResults.RsResult.MessageRelativeVolume,
            KzhaHorizontalThreshold = complexSaMethodResults.KzhaHorizontalResult.Threshold,
            KzhaHorizontalMessageBitVolume = complexSaMethodResults.KzhaHorizontalResult.MessageBitsVolume,
            KzhaVerticalThreshold = complexSaMethodResults.KzhaVerticalResult.Threshold,
            KzhaVerticalMessageBitVolume = complexSaMethodResults.KzhaVerticalResult.MessageBitsVolume,
            NoiseValue = complexSaMethodResults.StatmResult.NoiseValue,
            SharpnessValue = complexSaMethodResults.StatmResult.SharpnessValue,
            BlurValue = complexSaMethodResults.StatmResult.BlurValue,
            ContrastValue = complexSaMethodResults.StatmResult.ContrastValue,
            EntropyShennonValue = complexSaMethodResults.StatmResult.EntropyValues.Shennon,
            EntropyRenyiValue = complexSaMethodResults.StatmResult.EntropyValues.Renyi,
            PixelsNumber = pixelsNum
        };

        complexSaMethodResults.DecisionFeatures = featuresValues;
        var decisionResult = SteganalysisDecision.Calculate(featuresValues);

        complexSaMethodResults.IsHidingDetected = decisionResult.IsHidingDetected;
        complexSaMethodResults.DecisionScore = decisionResult.Score;
        complexSaMethodResults.DecisionProbability = decisionResult.Probability;
        complexSaMethodResults.PixelsNum = pixelsNum;

        complexSaMethodResults.ElapsedTime = timer.ElapsedMilliseconds;

        return complexSaMethodResults;
    }
}
