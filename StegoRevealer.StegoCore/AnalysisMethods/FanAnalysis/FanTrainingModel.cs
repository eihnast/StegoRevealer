using System.Security.Cryptography;
using System.Text.Json;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Factorization;
using MessagePack;

namespace StegoRevealer.StegoCore.AnalysisMethods.FanAnalysis;

internal sealed class FanTrainingModel
{
    private const string ResourcePrefix = "StegoRevealer.StegoCore.AnalysisMethods.FanAnalysis.";

    private static readonly Lazy<TrainingMetadata> _metadata = new(LoadMetadata);
    private static readonly Lazy<FanTrainingModel> _current = new(Load);

    private readonly GaussianStatistics _cover;
    private readonly GaussianStatistics _stego;

    internal static FanTrainingModel Current => _current.Value;
    internal static double DefaultThreshold => _metadata.Value.DefaultThreshold;

    internal int TrainingCount { get; }

    private FanTrainingModel(TrainingMetadata metadata)
    {
        if (metadata.CoverMean.Length != FanAnalyser.FeatureCount || metadata.StegoMean.Length != FanAnalyser.FeatureCount)
            throw new InvalidOperationException("The trained FAN Gaussian means have incorrect dimensions.");

        _cover = GaussianStatistics.FromParameters(metadata.CoverMean, metadata.CoverCovariance);
        _stego = GaussianStatistics.FromParameters(metadata.StegoMean, metadata.StegoCovariance);
        TrainingCount = metadata.TrainingCount;
    }

    internal (double Distance, double DecisionScore) Evaluate(double[] features)
    {
        double coverDistanceSquared = _cover.SquaredDistance(features);
        double stegoDistanceSquared = _stego.SquaredDistance(features);

        double decisionScore = (coverDistanceSquared - stegoDistanceSquared
            + _cover.LogDeterminant - _stego.LogDeterminant) / 2;

        if (!double.IsFinite(decisionScore))
            throw new InvalidOperationException("The FAN log-likelihood ratio is not finite.");

        return (Math.Sqrt(coverDistanceSquared), decisionScore);
    }

    private static FanTrainingModel Load()
    {
        var metadata = _metadata.Value;
        using var stream = OpenResource("FanComsTrainingSet.msgpack");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);

        byte[] bytes = buffer.ToArray();
        string hash = Convert.ToHexString(SHA256.HashData(bytes));

        if (!string.Equals(hash, metadata.TrainingSetSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The FAN training set does not match its metadata.");

        // Первый массив — чистые признаки, второй — признаки копий с N(0,1).
        // Старый одноклассовый ресурс намеренно не поддерживается.
        var training = MessagePackSerializer.Deserialize<double[][][]>(bytes);

        if (training.Length != 2 || training[0].Length != metadata.TrainingCount
            || training[1].Length != metadata.TrainingCount)
            throw new InvalidOperationException("The FAN training class sizes are incorrect.");

        foreach (var samples in training)
            foreach (var sample in samples)
                if (sample.Length != FanAnalyser.FeatureCount
                    || sample.Any(value => !double.IsFinite(value) || value < 0 || value >= FanAnalyser.FrequencyCount))
                    throw new InvalidOperationException("The FAN training feature vector is invalid.");

        return new FanTrainingModel(metadata);
    }

    private static TrainingMetadata LoadMetadata()
    {
        using var stream = OpenResource("FanTrainingMetadata.json");
        var metadata = JsonSerializer.Deserialize<TrainingMetadata>(stream)
            ?? throw new InvalidOperationException("The FAN training metadata is missing.");

        if (metadata.FeatureVersion != FanAnalyser.FeatureVersion
            || metadata.HistogramBins != FanAnalyser.HistogramBins
            || metadata.FrequencyCount != FanAnalyser.FrequencyCount
            || metadata.FeatureCount != FanAnalyser.FeatureCount
            || metadata.CovarianceNormalization != "maximum_likelihood_n"
            || metadata.TrainingCount <= FanAnalyser.FeatureCount
            || !double.IsFinite(metadata.DefaultThreshold) || metadata.DefaultThreshold <= 0
            || string.IsNullOrWhiteSpace(metadata.TrainingSetSha256))
            throw new InvalidOperationException("The FAN training metadata is incompatible with the feature definition.");

        return metadata;
    }

    private static Stream OpenResource(string filename)
    {
        return typeof(FanTrainingModel).Assembly.GetManifestResourceStream(ResourcePrefix + filename)
            ?? throw new InvalidOperationException($"The FAN resource '{filename}' is missing.");
    }

    private sealed class TrainingMetadata
    {
        public string FeatureVersion { get; set; } = "";
        public int HistogramBins { get; set; }
        public int FrequencyCount { get; set; }
        public int FeatureCount { get; set; }
        public string CovarianceNormalization { get; set; } = "";
        public int TrainingCount { get; set; }
        public double DefaultThreshold { get; set; }
        public string TrainingSetSha256 { get; set; } = "";
        public double[] CoverMean { get; set; } = [];
        public double[][] CoverCovariance { get; set; } = [];
        public double[] StegoMean { get; set; } = [];
        public double[][] StegoCovariance { get; set; } = [];

        public TrainingMetadata() { }
    }

    internal sealed class GaussianStatistics
    {
        private readonly Vector<double> _mean;
        private readonly Cholesky<double> _covariance;

        internal double LogDeterminant { get; }

        private GaussianStatistics(Vector<double> mean, Cholesky<double> covariance)
        {
            _mean = mean;
            _covariance = covariance;
            LogDeterminant = covariance.DeterminantLn;
        }

        internal static GaussianStatistics Create(double[][] samples)
        {
            ArgumentNullException.ThrowIfNull(samples);

            if (samples.Length == 0 || samples[0] is null || samples[0].Length == 0)
                throw new ArgumentException("The training set is empty.", nameof(samples));

            int dimensions = samples[0].Length;

            if (samples.Length <= dimensions)
                throw new ArgumentException("There are too few samples for a full-rank covariance matrix.", nameof(samples));

            if (samples.Any(row => row is null || row.Length != dimensions || row.Any(value => !double.IsFinite(value))))
                throw new ArgumentException("The training vectors must have equal dimensions and finite values.", nameof(samples));

            var matrix = Matrix<double>.Build.DenseOfRowArrays(samples);
            var mean = matrix.ColumnSums() / matrix.RowCount;
            var centered = Matrix<double>.Build.Dense(matrix.RowCount, dimensions, (row, column) => matrix[row, column] - mean[column]);
            var covariance = centered.TransposeThisAndMultiply(centered) / matrix.RowCount;

            if (covariance.Enumerate().Any(value => !double.IsFinite(value)))
                throw new ArgumentException("The covariance matrix is not finite.", nameof(samples));

            return FromParameters(mean.ToArray(), covariance.ToRowArrays());
        }

        internal static GaussianStatistics FromParameters(double[] mean, double[][] covariance)
        {
            ArgumentNullException.ThrowIfNull(mean);
            ArgumentNullException.ThrowIfNull(covariance);

            if (mean.Length == 0 || mean.Any(value => !double.IsFinite(value))
                || covariance.Length != mean.Length
                || covariance.Any(row => row is null || row.Length != mean.Length || row.Any(value => !double.IsFinite(value))))
                throw new ArgumentException("The Gaussian parameters have incorrect dimensions or non-finite values.");

            var matrix = Matrix<double>.Build.DenseOfRowArrays(covariance);

            if (!matrix.IsSymmetric())
                throw new ArgumentException("The covariance matrix is not symmetric.", nameof(covariance));

            var factorization = matrix.Cholesky();

            if (!double.IsFinite(factorization.DeterminantLn))
                throw new ArgumentException("The covariance matrix is singular.", nameof(covariance));

            return new GaussianStatistics(Vector<double>.Build.DenseOfArray(mean), factorization);
        }

        internal double SquaredDistance(double[] vector)
        {
            ArgumentNullException.ThrowIfNull(vector);

            if (vector.Length != _mean.Count || vector.Any(value => !double.IsFinite(value)))
                throw new ArgumentException("The feature vector has incorrect dimensions or non-finite values.", nameof(vector));

            var difference = Vector<double>.Build.DenseOfArray(vector) - _mean;
            var solution = _covariance.Solve(difference);
            double distanceSquared = difference.DotProduct(solution);

            if (!double.IsFinite(distanceSquared) || distanceSquared < 0)
                throw new InvalidOperationException("The Mahalanobis distance is not finite and nonnegative.");

            return distanceSquared;
        }
    }
}
