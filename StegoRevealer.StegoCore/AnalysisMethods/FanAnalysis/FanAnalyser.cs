using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Accord.Math;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevealer.StegoCore.AnalysisMethods.FanAnalysis;

/*
 * Harmsen, J. Steganalysis of Additive Noise Modelable Information Hiding 
 * / J. Harmsen, W. Pearlman // SPIE - The International Society for Optical Engineering. – 2003. – № 5020 – С. 131–142.
 * https://www.researchgate.net/publication/2554462_titleSteganalysis_of_additive-noise_modelable_information_hidingtitle
 * Harmsen, J. Fast Additive Noise Steganalysis 
 * / J. Harmsen, K. D. Bowers, W. Pearlman // SPIE - The International Society for Optical Engineering. – 2004. – С. 489–499.
 * https://www.researchgate.net/publication/2920663_Fast_additive_noise_steganalysis
 */
public class FanAnalyser
{
    private const string MethodName = "FAN (Fast Additive Noise)";
    private const int MaxHistogramParts = 8;
    private const int CancellationCheckRows = 32;

    internal const int HistogramBins = 256;
    internal const int FrequencyCount = HistogramBins / 2;
    internal const int FeatureCount = 6;
    internal const string FeatureVersion = "FAN-2004-RG-GB-BR-Q128-v1";

    /// <summary>
    /// Параметры метода
    /// </summary>
    public FanParameters Params { get; set; }

    public FanAnalyser(ImageHandler image) : this(new FanParameters(image)) { }

    public FanAnalyser(FanParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        Params = parameters;
    }

    /// <summary>
    /// Запуск стегоанализа
    /// </summary>
    /// <param name="verboseLog">Вести подробный лог</param>
    public FanResult Analyse(bool verboseLog = false)
    {
        var result = new FanResult();
        var timer = Stopwatch.StartNew();

        try
        {
            var (image, threshold) = GetSettings();

            result.LogInfo($"Started steganalysis by method '{MethodName}' for image '{image.ImgName}'");
            AnalyseInner(result, image, threshold, verboseLog);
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
        finally
        {
            timer.Stop();
            result.ElapsedTime = timer.ElapsedMilliseconds;
            result.LogInfo($"Steganalysis by method '{MethodName}' ended for {timer.ElapsedMilliseconds} ms");
        }

        return result;
    }

    private (ImageHandler Image, double Threshold) GetSettings()
    {
        var parameters = Params ?? throw new ArgumentException("FAN parameters are missing.");
        var image = parameters.Image ?? throw new ArgumentException("The image is missing.");
        double threshold = parameters.Threshold;

        if (!double.IsFinite(threshold) || threshold <= 0)
            throw new ArgumentOutOfRangeException(nameof(parameters.Threshold), "The likelihood ratio threshold must be finite and positive.");

        return (image, threshold);
    }

    private static void AnalyseInner(FanResult result, ImageHandler image, double threshold, bool verboseLog)
    {
        using var session = AnalysisSession.Enter(image);

        var features = ComputeFeatures(image);
        result.ComsList = features.Coms;

        // Модель обучена на цветных RGB-изображениях
        if (!features.HasColor)
            throw new InvalidOperationException("The RGB FAN classifier is not applicable to images with identical R, G and B channels.");

        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();
        var model = FanTrainingModel.Current;
        var (distance, decisionScore) = model.Evaluate(features.Coms);

        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();
        result.MahalanobisDistance = distance;
        result.DecisionScore = decisionScore;
        result.IsHidingDetected = decisionScore > Math.Log(threshold);

        result.LogInfo($"Mahalanobis distance to the cover class: {distance.ToString(CultureInfo.InvariantCulture)}");
        result.LogInfo($"Log-likelihood ratio: {decisionScore.ToString(CultureInfo.InvariantCulture)}, likelihood ratio threshold: {threshold.ToString(CultureInfo.InvariantCulture)}");

        if (verboseLog)
        {
            string coms = string.Join(", ", features.Coms.Select(value => value.ToString("G17", CultureInfo.InvariantCulture)));

            result.LogInfo($"Composite COM [R,G; G,B; B,R]: {coms}");
            result.LogInfo($"Feature definition: {FeatureVersion}; training pairs: {model.TrainingCount}");
        }
    }

    /// <summary>
    /// Шесть признаков: COM первой и второй координат для RG, GB и BR
    /// </summary>
    public static double[] ComputeCompositeCom(ImageHandler image) => ComputeFeatures(image).Coms;

    private static (double[] Coms, bool HasColor) ComputeFeatures(ImageHandler image)
    {
        ArgumentNullException.ThrowIfNull(image);
        using var session = AnalysisSession.Enter(image);

        var scImage = image.GetScImage();

        // Построение трёх совместных гистограмм
        var parts = AnalysisParallel.ExecuteInParts(image.Height, (start, end) =>
        {
            var histograms = new[]
            {
                new int[HistogramBins * HistogramBins],
                new int[HistogramBins * HistogramBins],
                new int[HistogramBins * HistogramBins]
            };
            bool hasColor = false;

            for (int y = start; y < end; y++)
            {
                if (y % CancellationCheckRows == 0)
                    AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                var row = scImage.GetPixelRow(y);

                for (int x = 0; x < row.Length; x++)
                {
                    var pixel = row[x];

                    histograms[0][pixel.Red * HistogramBins + pixel.Green]++;
                    histograms[1][pixel.Green * HistogramBins + pixel.Blue]++;
                    histograms[2][pixel.Blue * HistogramBins + pixel.Red]++;

                    if (pixel.Red != pixel.Green || pixel.Green != pixel.Blue)
                        hasColor = true;
                }
            }

            return (Histograms: histograms, HasColor: hasColor);
        }, maxPartsNum: MaxHistogramParts);

        var result = new double[FeatureCount];

        for (int pair = 0; pair < 3; pair++)
        {
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();
            var spectrum = new Complex[HistogramBins, HistogramBins];

            // Подготовка гистограммы очередной пары каналов для 2D FFT
            for (int first = 0; first < HistogramBins; first++)
            {
                for (int second = 0; second < HistogramBins; second++)
                {
                    int count = 0;

                    foreach (var part in parts)
                        count += part.Histograms[pair][first * HistogramBins + second];

                    spectrum[first, second] = new Complex(count, 0);
                }
            }

            FourierTransform.FFT2(spectrum, FourierTransform.Direction.Forward);
            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            double mass = 0;
            double firstMoment = 0;
            double secondMoment = 0;

            for (int first = 0; first < FrequencyCount; first++)
            {
                for (int second = 0; second < FrequencyCount; second++)
                {
                    double magnitude = spectrum[first, second].Magnitude;

                    mass += magnitude;
                    firstMoment += first * magnitude;
                    secondMoment += second * magnitude;
                }
            }

            if (!double.IsFinite(mass) || mass <= 0)
                throw new InvalidOperationException("The HCF has no finite positive mass.");

            result[pair * 2] = firstMoment / mass;
            result[pair * 2 + 1] = secondMoment / mass;
        }

        return (result, parts.Any(part => part.HasColor));
    }

    /// <summary>
    /// Расстояние Махаланобиса до переданной выборки.
    /// </summary>
    public static double ComputeMahalanobisDistance(double[] vector, double[][] trainingSet)
    {
        var statistics = FanTrainingModel.GaussianStatistics.Create(trainingSet);
        return Math.Sqrt(statistics.SquaredDistance(vector));
    }
}
