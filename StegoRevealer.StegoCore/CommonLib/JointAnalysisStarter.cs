using System.Diagnostics;
using StegoRevealer.StegoCore.AnalysisMethods;
using StegoRevealer.StegoCore.AnalysisMethods.ChiSquareAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.ComplexAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.FanAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.RsMethod;
using StegoRevealer.StegoCore.AnalysisMethods.SamplePairAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics;
using StegoRevealer.StegoCore.AnalysisMethods.ZhilkinCompressionAnalysis;
using StegoRevealer.StegoCore.CommonLib.Entities;

namespace StegoRevealer.StegoCore.CommonLib;

public static class JointAnalysisStarter
{
    public static Task<JointAnalysisResult> Start(JointAnalysisMethodsParameters parameters, CancellationToken cancellationToken = default)
    {
        return AnalysisExecution.RunAsync(() => StartInner(parameters), cancellationToken);
    }

    private static JointAnalysisResult StartInner(JointAnalysisMethodsParameters parameters)
    {
        var timer = Stopwatch.StartNew();  // Запуск таймера - подсчёт времени работы непосредственно методов стегоанализа
        var result = new JointAnalysisResult();
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

        if (parameters.ChiSquareParameters is not null)
            result.ChiSquareResult = new ChiSquareAnalyser(parameters.ChiSquareParameters).Analyse();
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

        if (parameters.RsParameters is not null)
            result.RsResult = new RsAnalyser(parameters.RsParameters).Analyse();
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

        if (parameters.KzhaParameters is not null)
            result.KzhaResult = new KzhaAnalyser(parameters.KzhaParameters).Analyse();
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

        if (parameters.SpaParameters is not null)
            result.SpaResult = new SpaAnalyser(parameters.SpaParameters).Analyse();
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

        if (parameters.FanParameters is not null)
            result.FanResult = new FanAnalyser(parameters.FanParameters).Analyse();
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

        if (parameters.ZcaParameters is not null)
            result.ZcaResult = new ZcaAnalyser(parameters.ZcaParameters).Analyse();
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

        if (parameters.StatmParameters is not null)
            result.StatmResult = new StatmAnalyser(parameters.StatmParameters).Analyse();
        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

        if (parameters.ComplexSaMethodParameters is not null)
        {
            var image = parameters.ComplexSaMethodParameters.Image;
            var rsResult = parameters.RsParameters?.HasSameSettings(new RsParameters(image)) == true ? result.RsResult : null;
            var statmResult = parameters.StatmParameters?.HasSameSettings(new StatmParameters(image)) == true ? result.StatmResult : null;
            var chiSquareResult = parameters.ChiSquareParameters?.HasSameSettings(new ChiSquareParameters(image)) == true
                ? result.ChiSquareResult : null;
            var kzhaResult = parameters.KzhaParameters?.HasSameSettings(new KzhaParameters(image)) == true
                ? result.KzhaResult : null;

            var analyser = new ComplexSaMethodAnalyser(parameters.ComplexSaMethodParameters, rsResult, statmResult, chiSquareResult, kzhaResult);
            result.ComplexSaMethodResults = analyser.Analyse();
        }

        timer.Stop();
        result.ElapsedTime = timer.ElapsedMilliseconds;

        return result;
    }
}
