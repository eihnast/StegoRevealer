using StegoRevealer.StegoCore.AnalysisMethods.ChiSquareAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.ComplexAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.RsMethod;
using StegoRevealer.StegoCore.AnalysisMethods.StatisticalMetrics;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.CommonLib.Entities;
using StegoRevealer.StegoCore.ImageHandlerLib;
using System.Text;

namespace StegoRevealer.Common.ConsoleInterface.Processors;

public class SteganalysisProcessor
{
    private readonly string _filename;
    private readonly bool _useChiSquare;
    private readonly bool _useRs;
    private readonly bool _useKzha;
    private readonly bool _useAllMethods;

    public SteganalysisProcessor(string filename, bool useChiSquare, bool useRs, bool useKzha, bool useAllMethods)
    {
        _filename = filename;
        _useChiSquare = useChiSquare;
        _useRs = useRs;
        _useKzha = useKzha;
        _useAllMethods = useAllMethods;
    }

    public async Task<bool> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = Path.GetFullPath(_filename);
        CommonLogger.LogInfo($"Starting steganalysis for file '{path}'");

        // ScImage считывает изображение в память и закрывает исходный поток при загрузке.
        using var image = new ImageHandler(path);
        var parameters = new JointAnalysisMethodsParameters();
        if (_useChiSquare || _useAllMethods)
            parameters.ChiSquareParameters = new ChiSquareParameters(image);
        if (_useRs || _useAllMethods)
            parameters.RsParameters = new RsParameters(image);
        if (_useKzha || _useAllMethods)
            parameters.KzhaParameters = new KzhaParameters(image);
        if (_useAllMethods)
        {
            parameters.StatmParameters = new StatmParameters(image);
            parameters.ComplexSaMethodParameters = new ComplexSaMethodParameters(image);
        }

        var result = await JointAnalysisStarter.Start(parameters, cancellationToken);
        PrintResults(result, Path.GetFileNameWithoutExtension(path));

        // Отсутствие оценки CSA, например у одноцветного изображения, допустимо.
        // Даже если комплексный вывод недоступен, значения отдельных методов выводим.
        bool completed = result.ChiSquareResult?.MethodSuccessful != false &&
            result.RsResult?.MethodSuccessful != false &&
            result.KzhaResult?.MethodSuccessful != false &&
            result.StatmResult?.MethodSuccessful != false &&
            result.ComplexSaMethodResults is null or { MethodSuccessful: true } or { InsufficientData: true };
        var errors = result.CollectErrors();
        if (errors.Count > 0)
            CommonLogger.LogWarning($"Steganalysis messages for '{path}': {string.Join(Environment.NewLine, errors)}");

        if (!completed)
            Console.Error.WriteLine($"Один из методов стегоанализа завершился с ошибкой для файла '{path}'.");
        CommonLogger.LogInfo($"Ended steganalysis for file '{path}'");
        return completed;
    }

    private static void PrintResults(JointAnalysisResult result, string imgName)
    {
        // Приведение к известным типам результатов
        var chiRes = result.ChiSquareResult;
        var rsRes = result.RsResult;
        var kzhaRes = result.KzhaResult;
        var statmRes = result.StatmResult;

        // Вывод результатов стегоанализа
        var outputStr = new StringBuilder();
        outputStr.AppendLine($"Результаты стегоанализа изображения '{imgName}'");

        if (result.ComplexSaMethodResults is { } complex)
        {
            string decision = Constants.ResultsDefaults.IsHidingDecisionCannotBeCalculated;
            if (complex.MethodSuccessful)
                decision = (complex.IsHidingDetected ? Constants.ResultsDefaults.Detected : Constants.ResultsDefaults.NotDetected).ToUpperInvariant();
            outputStr.AppendLine(Common.Tools.AddColon(Constants.ResultsNames.HidingDecisionDetection) + decision);
        }

        if (chiRes is not null)
        {
            string chiVolume = Constants.ResultsDefaults.NoData;
            if (chiRes.VolumeEstimate is double volume)
                chiVolume = Common.Tools.GetValueAsPercents(volume);
            outputStr.AppendLine(Common.Tools.AddColon(Constants.ResultsNames.ChiSqrValue) + chiVolume);
        }
        if (rsRes is not null)
        {
            string rsVolume = double.IsFinite(rsRes.MessageRelativeVolume)
                ? Common.Tools.GetValueAsPercents(rsRes.MessageRelativeVolume)
                : Constants.ResultsDefaults.NoData;
            outputStr.AppendLine(Common.Tools.AddColon(Constants.ResultsNames.RsValue) + rsVolume);
        }
        if (kzhaRes is not null)
            outputStr.AppendLine(Common.Tools.AddColon(Constants.ResultsNames.KzhaDetection) + (kzhaRes.SuspiciousIntervalIsFound ? Constants.ResultsDefaults.Yes : Constants.ResultsDefaults.No));

        if (kzhaRes is not null && kzhaRes.SuspiciousIntervalIsFound)
        {
            outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.KzhaBitsNum) + kzhaRes.MessageBitsVolume);
            outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.KzhaThreshold) + Common.Tools.GetFormattedDouble(kzhaRes.Threshold));

            // Если порог или предполагаемое количество бит равно 0, то остальные данные явно неактуальны
            bool kzhaHasRealData = kzhaRes.MessageBitsVolume > 0.0 && kzhaRes.Threshold > 0.0;

            if (kzhaHasRealData)
            {
                outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.KzhaCoeffs) + kzhaRes.Coefficients.ToString());
                outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.KzhaIndexes) +
                    $"[{kzhaRes.SuspiciousInterval?.leftInd}, {kzhaRes.SuspiciousInterval?.rightInd}]");
            }

            if (kzhaRes.ExtractedData is not null)
            {
                outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.KzhaExtractedInfo, false));
                outputStr.AppendLine(kzhaRes.ExtractedData);
            }
        }

        if (statmRes?.MethodSuccessful == true)
        {
            outputStr.AppendLine(Common.Tools.AddColon(Constants.ResultsNames.StatmLabel, false));
            outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.StatmNoise) + Common.Tools.GetLongFormattedDouble(statmRes?.NoiseValue));
            outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.StatmSharpness) + Common.Tools.GetLongFormattedDouble(statmRes?.SharpnessValue));
            outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.StatmBlur) + Common.Tools.GetLongFormattedDouble(statmRes?.BlurValue));
            outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.StatmContrast) + Common.Tools.GetLongFormattedDouble(statmRes?.ContrastValue));
            outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.StatmShennon) + Common.Tools.GetLongFormattedDouble(statmRes?.EntropyValues.Shennon));
            outputStr.AppendLine("\t" + Common.Tools.AddColon(Constants.ResultsNames.StatmRenyi) + Common.Tools.GetLongFormattedDouble(statmRes?.EntropyValues.Renyi));
        }

        outputStr.AppendLine(Common.Tools.AddColon(Constants.ResultsNames.ElapsedTime) + Common.Tools.GetElapsedTime(result.ElapsedTime));

        Console.Out.Write(outputStr.ToString());
    }
}
