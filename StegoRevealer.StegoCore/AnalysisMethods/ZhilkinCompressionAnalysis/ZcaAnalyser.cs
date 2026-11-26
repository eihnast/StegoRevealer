using System.Diagnostics;
using System.IO.Compression;
using SharpCompress.Compressors.BZip2;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.ImageHandlerLib.Blocks;

namespace StegoRevealer.StegoCore.AnalysisMethods.ZhilkinCompressionAnalysis;

/*
 * Жилкин, М. Ю. Метод выявления скрытой информации, базирующийся на сжатии данных 
 * / М. Ю. Жилкин, Н. А. Меленцова, Б. Я. Рябко // Вычислительные технологии. – 2007. – Т. 12. – С. 26–31.
 * http://www.ict.nsc.ru/jct/annotation/1123
 */
public class ZcaAnalyser
{
    private const string MethodName = "ZCA (Zhilkin Compression Analysis)";

    public ZcaParameters Params { get; set; }

    public ZcaAnalyser(ImageHandler image)
    {
        Params = new ZcaParameters(image);
    }

    public ZcaAnalyser(ZcaParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        Params = parameters;
    }

    public ZcaResult Analyse(bool verboseLog = false)
    {
        var timer = Stopwatch.StartNew();
        var result = new ZcaResult();

        result.LogInfo($"Started steganalysis by method '{MethodName}'");

        try
        {
            var settings = CaptureSettings();
            using var session = AnalysisSession.Enter(settings.Blocks.Image);
            AnalyseInner(result, settings, verboseLog);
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
        }

        result.LogInfo($"Steganalysis by method '{MethodName}' ended for {result.ElapsedTime} ms");
        return result;
    }

    private void AnalyseInner(ZcaResult result, AnalysisSettings settings, bool verboseLog)
    {
        result.IsHidedByChannels.Clear();
        result.IsHidingDetected = false;

        var blocks = settings.Blocks;
        var seedGenerator = settings.Seed.HasValue ? new Random(settings.Seed.Value) : null;

        result.LogInfo($"Image='{blocks.Image.ImgName}'; block={blocks.BlockWidth}x{blocks.BlockHeight}; "
            + $"channels={string.Join(",", settings.Channels)}; combine={settings.CombineChannels}; "
            + $"compression={settings.CompressionAlgorithm}; threshold={settings.Threshold:G17}; seed={settings.Seed?.ToString() ?? "automatic"}");

        if (settings.CombineChannels)
        {
            result.IsHidingDetected = AnalyseBlocks(settings, channel: null, seedGenerator, verboseLog, result.LogInfo);
        }
        else
        {
            foreach (var channel in settings.Channels)
                result.IsHidedByChannels[channel] = AnalyseBlocks(settings, channel, seedGenerator, verboseLog, result.LogInfo);

            int detectedChannels = result.IsHidedByChannels.Values.Count(detected => detected);
            result.IsHidingDetected = detectedChannels > settings.Channels.Length / 2;
        }
    }

    private static bool AnalyseBlocks(
        AnalysisSettings settings, 
        ImgChannel? channel, 
        Random? seedGenerator,
        bool verboseLog, 
        Action<string>? writeToLog)
    {
        var blocks = settings.Blocks;
        var imar = blocks.Image.ImgArray;

        ImgChannel[] channels = channel.HasValue ? [channel.Value] : settings.Channels;

        int blockLength = checked(blocks.BlockWidth * blocks.BlockHeight * channels.Length);
        string[]? blockLogs = verboseLog && writeToLog is not null ? new string[blocks.BlocksNum] : null;

        int[]? blockSeeds = null;
        if (seedGenerator is not null)
        {
            blockSeeds = new int[blocks.BlocksNum];
            var cancellationToken = AnalysisSession.CancellationToken;

            for (int index = 0; index < blockSeeds.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                blockSeeds[index] = seedGenerator.Next();
            }
        }

        var parts = AnalysisParallel.ExecuteInParts(blocks.BlocksNum, (start, end) =>
        {
            var original = new byte[blockLength];
            var shuffled = new byte[blockLength];

            using var compressed = new MemoryStream();
            int suspiciousBlocks = 0;

            for (int index = start; index < end; index++)
            {
                AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                var block = blocks[index / blocks.BlocksInRow, index % blocks.BlocksInRow];

                var randomizer = blockSeeds is null ? Random.Shared : new Random(blockSeeds[index]);
                int linearIndex = 0;

                // Собираем массив байт пикселей (и сразу с рандомизированными НЗБ)
                for (int y = block.Lt.Y; y <= block.Rd.Y; y++)
                {
                    for (int x = block.Lt.X; x <= block.Rd.X; x++)
                    {
                        var pixel = imar[y, x];

                        foreach (var currentChannel in channels)
                        {
                            byte value = pixel[(int)currentChannel];

                            int currentLsb = value % 2;
                            int newLsb = randomizer.Next(2);

                            original[linearIndex] = value;
                            shuffled[linearIndex] = (byte)(value - currentLsb + newLsb);
                            linearIndex++;
                        }
                    }
                }

                // Размеры после сжатия обоих массивов блоков
                long originalLength = GetCompressedLength(original, settings.CompressionAlgorithm, compressed);
                long randomizedLength = GetCompressedLength(shuffled, settings.CompressionAlgorithm, compressed);

                // Разница коэффициентов сжатия блоков и сравнение с порогом
                double difference = Math.Abs((double)(originalLength - randomizedLength) / blockLength);
                bool suspicious = difference <= settings.Threshold;

                if (suspicious)
                    suspiciousBlocks++;

                if (blockLogs is not null)
                {
                    blockLogs[index] = $"Block={index}; y={block.Lt.Y}; x={block.Lt.X}; bytes={blockLength}; "
                        + $"original={originalLength}; randomized={randomizedLength}; delta={difference:G17}; suspicious={suspicious}";
                }
            }

            return suspiciousBlocks;
        }, minPartSize: 4);

        if (blockLogs is not null)
            foreach (string message in blockLogs)
                writeToLog?.Invoke(message);

        int suspiciousCount = parts.Sum();

        writeToLog?.Invoke($"Channel={channel?.ToString() ?? "combined"}; blocks={blocks.BlocksNum}; suspicious={suspiciousCount}");
        return suspiciousCount > blocks.BlocksNum / 2;
    }

    private AnalysisSettings CaptureSettings()
    {
        var parameters = Params;

        ArgumentNullException.ThrowIfNull(parameters);
        parameters.Validate();

        return new AnalysisSettings(
            parameters.ImgBlocks, 
            parameters.Channels.ToArray(),
            parameters.CompressionDifferenceThreshold, 
            parameters.CombineChannels,
            parameters.CompressingAlgorithm, 
            parameters.RandomSeed);
    }

    private sealed record AnalysisSettings(
        ImageBlocks Blocks, 
        ImgChannel[] Channels, 
        double Threshold, 
        bool CombineChannels, 
        CompressingAlgorithm CompressionAlgorithm, 
        int? Seed);

    internal static long GetCompressedLength(ReadOnlySpan<byte> data, CompressingAlgorithm algorithm, MemoryStream? reusable = null)
    {
        var output = reusable ?? new MemoryStream();

        try
        {
            output.SetLength(0);
            output.Position = 0;

            switch (algorithm)
            {
                case CompressingAlgorithm.ZIP:
                    using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
                    {
                        var entry = zip.CreateEntry("image");
                        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

                        using var stream = entry.Open();
                        stream.Write(data);
                    }
                    break;
                case CompressingAlgorithm.GZIP:
                    using (var gzip = new GZipStream(output, CompressionMode.Compress, leaveOpen: true))
                    {
                        gzip.Write(data);
                    }
                    break;
                case CompressingAlgorithm.BZIP2:
                    using (var bzip = BZip2Stream.Create(output, SharpCompress.Compressors.CompressionMode.Compress, decompressConcatenated: false, leaveOpen: true))
                    {
                        bzip.Write(data);
                    }
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(algorithm));
            }
            return output.Length;
        }
        finally
        {
            if (reusable is null)
                output.Dispose();
        }
    }
}
