using System.Collections;
using System.Diagnostics;
using StegoRevealer.StegoCore.CommonLib;
using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.ImageHandlerLib.Blocks;

namespace StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;

/*
 * Белим, С. В. Стегоанализ алгоритма Коха-Жао 
 * / С. В. Белим, Д. Э. Вильховский // Математические структуры и моделирование. – 2018. – Т. 4, № 48. – С. 113–119.
 * https://cyberleninka.ru/article/n/steganoanaliz-algoritma-koha-zhao
 */
public class KzhaAnalyser
{
    private const string MethodName = "CKZhA (Consecutive Koch-Zhao Attack)";

    /// <summary>
    /// Параметры метода
    /// </summary>
    public KzhaParameters Params { get; set; }

    public KzhaAnalyser(ImageHandler image)
    {
        Params = new KzhaParameters(image);
    }

    public KzhaAnalyser(KzhaParameters parameters)
    {
        Params = parameters;
    }

    /// <summary>
    /// Запуск стегоанализа
    /// </summary>
    /// <param name="verboseLog">Записывать также причины отбрасывания коротких участков</param>
    public KzhaResult Analyse(bool verboseLog = false)
    {
        using var session = AnalysisSession.Enter(Params.Image);
        var timer = Stopwatch.StartNew();
        var result = new KzhaResult();
        result.LogInfo($"Запущен {MethodName}; изображение '{Params.Image.ImgName}'; поиск={Params.SearchMethod}.");

        try
        {
            AnalyseInner(result, verboseLog);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            result.LogError($"Ошибка {MethodName}: [{ex.GetType().Name}] {ex.Message}");
            result.MethodSuccessful = false;
        }

        timer.Stop();
        result.ElapsedTime = timer.ElapsedMilliseconds;
        result.LogInfo($"Анализ завершён за {result.ElapsedTime} мс.");
        return result;
    }

    private void AnalyseInner(KzhaResult result, bool verboseLog)
    {
        using var session = AnalysisSession.Enter(Params.Image);
        KzhaIntervalFinder.ValidateParameters(Params);
        if (Params.AnalysisCoeffs is null || Params.AnalysisCoeffs.Count == 0 || Params.Channels.Count == 0)
            throw new ArgumentException("Не выбраны каналы или пары коэффициентов.");

        result.SearchMethod = Params.SearchMethod;
        result.SuspiciousIntervalIsFound = false;
        result.SuspiciousInterval = null;
        result.Threshold = 0;
        result.DetectionLevel = 0;
        result.MessageBitsVolume = 0;
        result.ExtractedData = null;
        result.Coefficients = Params.AnalysisCoeffs[0];

        var cache = DctCoefficientsCache.GetOrCreate(Params.Image, Params.CalculateAllDctCoeffs);
        cache.Enrich(Params.Channels, Params.AnalysisCoeffs);
        ExecuteSteganalysisAlgorithm(result, verboseLog);

        if (!Params.TryToExtract || !result.SuspiciousIntervalIsFound || result.SuspiciousInterval is not { } interval)
            return;

        // Извлекаем найденный непрерывный участок
        var bits = new BitArray(result.MessageBitsVolume);
        var blocks = new ImageBlocks(new ImageBlocksParameters(Params.Image, Params.BlockSize));
        int count = 0;
        for (int i = interval.leftInd; i <= interval.rightInd; i++)
        {
            if (count % 1024 == 0)
                AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            int channel = i / blocks.BlocksNum;
            int linearIndex = i % blocks.BlocksNum;

            var block = BlocksTraverseHelper.GetBlockIndexesBy2DLinearIndex(linearIndex, blocks, Params.TraverseType);
            int blockIndex = block.Y * blocks.BlocksInRow + block.X;

            var pair = cache.GetPairValues((int)Params.Channels[channel], blockIndex, result.Coefficients);

            bits[count] = Math.Abs(pair.First) > Math.Abs(pair.Second);
            count++;
        }

        result.ExtractedData = StringBitsTools.BitArrayToString(bits, linearBitArrays: true);
    }

    private void ExecuteSteganalysisAlgorithm(KzhaResult result, bool verboseLog)
    {
        var blocks = new ImageBlocks(new ImageBlocksParameters(Params.Image, Params.BlockSize));
        var cache = DctCoefficientsCache.GetOrCreate(Params.Image, Params.CalculateAllDctCoeffs);

        int volume = blocks.BlocksNum * Params.Channels.Count;
        var sequences = new Dictionary<ScIndexPair, List<double>>();
        
        // Ранее: по каналу - по блоку - по коэффициентам
        // Теперь: по коэффициентам - по каналу - по блоку

        // Сначала строим исходные C для всех выбранных пар
        foreach (var coefficients in Params.AnalysisCoeffs)
        {
            var sequence = new List<double>(volume);
            sequences.Add(coefficients, sequence);

            foreach (var channel in Params.Channels)
            {
                // Получаем из кэша сразу все значения пары для данного канала
                var first = cache.GetValues((int)channel, coefficients.FirstIndex, coefficients.SecondIndex);
                var second = cache.GetValues((int)channel, coefficients.SecondIndex, coefficients.FirstIndex);

                if (Params.TraverseType == TraverseType.Horizontal)
                {
                    // Блоки в кэше уже идут в порядке горизонтального обхода
                    for (int i = 0; i < blocks.BlocksNum; i++)
                    {
                        if (i % 1024 == 0)
                            AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                        double difference = Math.Abs(first[i]) - Math.Abs(second[i]);
                        sequence.Add(Math.Abs(difference));
                    }
                }
                else
                {
                    // При вертикальном обходе переходим к следующему блоку столбца с шагом в ширину строки
                    for (int x = 0; x < blocks.BlocksInRow; x++)
                    {
                        AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                        for (int i = x; i < blocks.BlocksNum; i += blocks.BlocksInRow)
                        {
                            double difference = Math.Abs(first[i]) - Math.Abs(second[i]);
                            sequence.Add(Math.Abs(difference));
                        }
                    }
                }
            }
        }

        // Поиск интервала со встраиванием
        KzhaInterval? finalInterval = null;
        int longestShortInterval = 0;
        ScIndexPair selectedCoefficients = Params.AnalysisCoeffs[0];
        int foundCount = 0;

        foreach (var coefficients in Params.AnalysisCoeffs)
        {
            var sequence = sequences[coefficients];

            string pairName = $"({coefficients.FirstIndex}, {coefficients.SecondIndex})";
            result.LogInfo($"Анализ пары {pairName}.");
            if (Params.LoggingCSequences)
                result.LogInfo("Исходный C: [" + string.Join("; ", sequence) + "]");

            var intervalFinder = new KzhaIntervalFinder(Params, result.LogInfo, AnalysisSession.CancellationToken, verboseLog);
            var foundIntervals = intervalFinder.Find(sequence);
            // Важно помнить, что поиск "ступеньки" вряд ли обнаружит 100%-е встреивание
            // (чистый StegAnalyzer с некоторым шансом, у оригинального не будет двух перепадов, гибридный отсечёт по отсутствию фона, если дойдёт)

            // Для более надёжного детектирования нужно:
            // 1. Искать общий минимум: если заполнены 100%, то во всех блоках соблюдён порог для разницы коэффициентов, т.е. вся гистограмма равномерно "повышена".
            // 2. Пытаться извлекать и оценивать "осмысленность" извлечённых данных (но не поможет, если закодирован бинарник и т.д.)

            foreach (var foundInterval in foundIntervals)
            {
                foundCount++;
                result.LogInfo($"Коэффициенты {pairName}: найден участок [{foundInterval.Left}:{foundInterval.Right}], длина={foundInterval.Length}, min(C)={foundInterval.Minimum:F4}, уровень решения={foundInterval.DetectionLevel:F4}.");
            }

            // Отбрасываем те, которые ниже порога и выбираем один самый длинный интервал
            var resultInterval = SelectResultInterval(foundIntervals, Params.Threshold);
            if (resultInterval is null)
                continue;

            // Короткий кандидат сохраняем для диагностики, но не сравниваем с принятыми интервалами.
            if (resultInterval.Length < KzhaResult.MinimumDetectedBits)
            {
                longestShortInterval = Math.Max(longestShortInterval, resultInterval.Length);
                continue;
            }

            // Определяем выбор результирующего набора пары коэффициентов и интервала
            // С наибольшим уровнем, при равенстве - наиболее длинный, при равенстве - самый левый
            bool needUpdateFinalInterval = finalInterval is null || resultInterval.DetectionLevel > finalInterval.DetectionLevel;
            if (!needUpdateFinalInterval && finalInterval!.DetectionLevel == resultInterval.DetectionLevel)
            {
                needUpdateFinalInterval = resultInterval.Length > finalInterval.Length;
                if (!needUpdateFinalInterval && finalInterval.Length == resultInterval.Length)
                    needUpdateFinalInterval = resultInterval.Left < finalInterval.Left;
            }

            if (needUpdateFinalInterval)
            {
                finalInterval = resultInterval;
                selectedCoefficients = coefficients;
            }
        }

        result.LogInfo($"Всего найдено достаточно длинных участков: {foundCount}.");
        if (finalInterval is null)
        {
            if (longestShortInterval > 0)
            {
                result.ShortIntervalBits = longestShortInterval;
                result.LogInfo($"Найден участок длиной {longestShortInterval} бит. Минимальная длина для обнаружения - {KzhaResult.MinimumDetectedBits} бит.");
                return;
            }
            result.LogInfo("Подозрительный участок, прошедший условия выбранного режима, не найден.");
            return;
        }

        result.Coefficients = selectedCoefficients;
        result.Threshold = finalInterval.Minimum;
        result.DetectionLevel = finalInterval.DetectionLevel;
        result.SuspiciousInterval = (finalInterval.Left, finalInterval.Right);
        result.MessageBitsVolume = finalInterval.Length;
        result.SuspiciousIntervalIsFound = true;
        result.LogInfo($"Для извлечения выбран один участок [{finalInterval.Left}:{finalInterval.Right}], пара ({selectedCoefficients.FirstIndex}, {selectedCoefficients.SecondIndex}); поиск={Params.SearchMethod}.");
    }

    // Возвращает один наибольший найденный интервал для текущей пары коэффициентов, уровень которого превышает порог
    private static KzhaInterval? SelectResultInterval(List<KzhaInterval> intervals, double threshold)
    {
        if (intervals.Count == 0)
            return null;

        var acceptedIntervals = intervals.Where(x => x.DetectionLevel > threshold);
        if (!acceptedIntervals.Any())
            return null;

        var result = acceptedIntervals.First();
        foreach (var interval in acceptedIntervals)
        {
            if (interval.Length > result.Length)
                result = interval;
        }

        return result;
    }
}
