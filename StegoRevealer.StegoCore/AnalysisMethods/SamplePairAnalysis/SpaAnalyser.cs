using System.Diagnostics;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevealer.StegoCore.AnalysisMethods.SamplePairAnalysis;

/*
 * Dumitrescu, S. Detection of LSB Steganography via Sample Pair Analysis 
 * / S. Dumitrescu, X. Wu, Z. Wang // Lecture Notes in Computer Science. – 2003. – № 2578 – С. 355-372.
 * https://www.researchgate.net/publication/3318635_Detection_of_LSB_steganography_via_sample_pair_analysis
 */
public class SpaAnalyser
{
    public SpaParameters Params { get; set; }

    public SpaAnalyser(ImageHandler image)
    {
        Params = new SpaParameters(image);
    }

    public SpaAnalyser(SpaParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        Params = parameters;
    }

    public SpaResult Analyse(bool verboseLog = false)
    {
        var timer = Stopwatch.StartNew();
        var result = new SpaResult();

        result.LogInfo("Started SPA");

        try
        {
            var settings = CaptureSettings();
            using var session = AnalysisSession.Enter(settings.Image);
            AnalyseInner(result, settings, verboseLog);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            result.LogError($"SPA: [{ex.GetType().Name}] {ex.Message}");
            result.MethodSuccessful = false;
        }
        finally
        {
            timer.Stop();
            result.ElapsedTime = timer.ElapsedMilliseconds;
        }

        result.LogInfo($"SPA ended for {result.ElapsedTime} ms");

        return result;
    }

    private struct PairCounts
    {
        public long P;  // Все выбранные пары
        public long W;  // Пары Y1: старшие семь бит совпадают, НЗБ различаются
        public long X;  // Объединение категорий Xi
        public long Y;  // Объединение категорий Yi
        public long Z;  // Пары D0: значения совпадают

        public void Add(PairCounts other)
        {
            P += other.P;
            W += other.W;
            X += other.X;
            Y += other.Y;
            Z += other.Z;
        }
    }

    private static void AnalyseInner(SpaResult result, AnalysisSettings settings, bool verboseLog)
    {
        result.MessageRelativeVolumesByChannels.Clear();
        result.MessageRelativeVolume = double.NaN;

        var image = settings.Image.GetScImage();
        var channels = settings.Channels.Select(channel => (int)channel).ToArray();
        var cancellationToken = AnalysisSession.CancellationToken;

        var parts = AnalysisParallel.ExecuteInParts(image.Height, (start, end) =>
        {
            var local = new PairCounts[channels.Length];

            for (int y = start; y < end; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var row = image.GetPixelRow(y);
                var next = y + 1 < image.Height ? image.GetPixelRow(y + 1) : ReadOnlySpan<ScPixel>.Empty;

                for (int x = 0; x < row.Length; x++)
                {
                    var first = row[x];

                    if (settings.Horizontal && x + 1 < row.Length && (settings.AllAdjacentPairs || x % 2 == 0))
                        CountPair(local, channels, first, row[x + 1]);

                    if (settings.Vertical && !next.IsEmpty && (settings.AllAdjacentPairs || y % 2 == 0))
                        CountPair(local, channels, first, next[x]);

                    if (settings.Diagonal && !next.IsEmpty && x + 1 < row.Length)
                        CountPair(local, channels, first, next[x + 1]);
                }
            }

            return local;
        });

        for (int channelIndex = 0; channelIndex < channels.Length; channelIndex++)
        {
            var counts = new PairCounts();

            foreach (var part in parts)
                counts.Add(part[channelIndex]);

            // Формула (35): C0 = W + Z, P = X + Y + Z.
            double a = 0.5 * (counts.W + counts.Z);
            double b = 2.0 * counts.X - counts.P;
            double c = counts.Y - counts.X;
            double value = CalculateMessageRelativeVolume(a, b, c);
            var channel = settings.Channels[channelIndex];

            result.MessageRelativeVolumesByChannels[channel] = value;

            if (verboseLog)
            {
                result.LogInfo($"Channel={channels[channelIndex]}; P={counts.P}; X={counts.X}; Y={counts.Y}; W={counts.W}; Z={counts.Z}; "
                    + $"a={a:G17}; b={b:G17}; c={c:G17}; discriminant={b * b - 4 * a * c:G17}");
            }

            if (double.IsFinite(value))
            {
                result.LogInfo($"Relative message volume at channel '{channel}': {value:G17}");
            }
            else
            {
                string reason = counts.P == 0 ? "no sample pairs" : "the equation has no determined real estimate";
                result.LogWarning($"SPA estimate for channel '{channel}' is unavailable: {reason}. The channel is excluded from the average.");
            }
        }

        // Неопределённые каналы сохраняются как NaN и не считаются при вычислении среднего
        var availableValues = result.MessageRelativeVolumesByChannels.Values.Where(double.IsFinite).ToArray();

        if (availableValues.Length == 0)
            result.LogWarning("No channel has an available SPA estimate.");
        else
            result.MessageRelativeVolume = availableValues.Average();

        result.LogInfo($"Average relative message volume = {result.MessageRelativeVolume:G17}; available channels={availableValues.Length}/{channels.Length}");
    }

    private static void CountPair(PairCounts[] counts, int[] channels, ScPixel first, ScPixel second)
    {
        for (int channelIndex = 0; channelIndex < channels.Length; channelIndex++)
        {
            int u = first[channels[channelIndex]];
            int v = second[channels[channelIndex]];
            bool secondIsEven = v % 2 == 0;
            ref var count = ref counts[channelIndex];

            // W входит в Y, поэтому проверки отдельных категорий независимы
            if (u / 2 == v / 2 && u != v)
                count.W++;
            if (u == v)
                count.Z++;
            if ((secondIsEven && u < v) || (!secondIsEven && u > v))
                count.X++;
            if ((secondIsEven && u > v) || (!secondIsEven && u < v))
                count.Y++;
            count.P++;
        }
    }

    private static double CalculateMessageRelativeVolume(double a, double b, double c)
    {
        // При a = b = 0 уравнение не определяет оценку заполненности
        if (a == 0)
            return b == 0 ? double.NaN : -c / b;

        double discriminant = b * b - 4 * a * c;

        if (discriminant < 0)
            return double.NaN;

        if (discriminant == 0)
            return -b / (2 * a);

        double q = -0.5 * (b + Math.CopySign(Math.Sqrt(discriminant), b));
        double first = q / a;
        double second = c / q;
        double estimate = Math.Abs(first) < Math.Abs(second) ? first : second;

        return double.IsFinite(estimate) ? estimate : double.NaN;
    }

    private AnalysisSettings CaptureSettings()
    {
        var parameters = Params;

        ArgumentNullException.ThrowIfNull(parameters);
        parameters.Validate();

        bool allAdjacentPairs = parameters.MethodVersion == SpaVersion.Original;
        bool horizontal = !allAdjacentPairs || parameters.UseDoubleDirection || parameters.Direction == PairDirection.Horizontal;
        bool vertical = !allAdjacentPairs || parameters.UseDoubleDirection || parameters.Direction == PairDirection.Vertical;
        bool diagonal = allAdjacentPairs && !parameters.UseDoubleDirection && parameters.Direction == PairDirection.Diagonal;

        return new AnalysisSettings(parameters.Image, parameters.Channels.ToArray(), allAdjacentPairs, horizontal, vertical, diagonal);
    }

    private sealed record AnalysisSettings(
        ImageHandler Image, 
        ImgChannel[] Channels,
        bool AllAdjacentPairs, 
        bool Horizontal, 
        bool Vertical, 
        bool Diagonal);
}
