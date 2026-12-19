using StegoRevealer.StegoCore.CommonLib;
using System.Diagnostics;
using Accord.Math;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.ImageHandlerLib.Blocks;
using StegoRevealer.StegoCore.ScMath;

namespace StegoRevealer.StegoCore.AnalysisMethods.ChiSquareAnalysis;

/*
 * Westfeld, A. Attacks on Steganographic Systems Breaking the Steganographic Utilities EzStego, Jsteg, Steganos, and S-Tools-and Some Lessons Learned 
 * / A. Westfeld, A. Pfitzmann // Lecture Notes in Computer Science. – 2000. – № 1768 – С. 61–76.
 * https://www.researchgate.net/publication/237443197_Attacks_on_Steganographic_Systems_Breaking_the_Steganographic_Utilities_EzStego_Jsteg_Steganos_and_S-Tools-and_Some_Lessons_Learned
 */
public class ChiSquareAnalyser
{
    private const string MethodName = "CSA (Chi-Square Attack)";
    private const int HistogramSize = 256;

    // Т.к. матрица пикселей в ScImage - массив, при вертикальном обходе "скачем" по массиву, читая через длину строки
    // Для оптимизации - последовательного чтения - читаем хотя бы по 32 подряд идущих пикселя в строке - т.е.
    // идущих последовательно - даже при вертикальном обходе и заранее прибавляем их частоты к нужным строкам
    private const int LinesInPart = 32;  // Считаем частоты сразу для нескольких соседних строк или столбцов
    private const int MaxLinesNum = 4096;  // До 4 МБ на временные гистограммы

    private bool _verboseLog = false;

    /// <summary>
    /// Параметры метода
    /// </summary>
    public ChiSquareParameters Params { get; set; }

    /// <summary>
    /// Внутренний метод-прослойка для записи в лог
    /// </summary>
    private Action<string>? _writeToLog = null;

    public ChiSquareAnalyser(ImageHandler image)
    {
        Params = new ChiSquareParameters(image);
    }

    public ChiSquareAnalyser(ChiSquareParameters parameters)
    {
        Params = parameters;
    }

    /// <summary>
    /// Запуск стегоанализа
    /// </summary>
    /// <param name = "verboseLog">Вести подробный лог</param>
    public ChiSquareResult Analyse(bool verboseLog = false)
    {
        using var session = AnalysisSession.Enter(Params.Image);
        _verboseLog = verboseLog;

        var timer = Stopwatch.StartNew();
        var result = new ChiSquareResult();

        _writeToLog = result.LogInfo;
        _writeToLog($"Started steganalysis by method '{MethodName}' for image '{Params.Image.ImgName}'");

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
            result.LogError($"Fatal error while executing '{MethodName}': [{ex.GetType().Name}] {ex.Message}");
            result.MessageRelativeVolume = double.NaN;
            result.MethodSuccessful = false;
        }

        timer.Stop();
        _writeToLog($"Steganalysis by method '{MethodName}' ended for {timer.ElapsedMilliseconds} ms");
        result.ElapsedTime = timer.ElapsedMilliseconds;

        return result;
    }

    private void AnalyseInner(ChiSquareResult result)
    {
        _writeToLog = result.LogInfo;
        result.MessageRelativeVolume = double.NaN;
        result.MessageRelativeVolumesByChannels = Params.UseSeparateChannelsCalc ? new() : null;
        result.Image = null;

        Params.Validate();

        var channels = Params.Channels.Select(c => (int)c).ToArray();
        int operations = Params.UseSeparateChannelsCalc ? channels.Length : 1;  // Если отдельно по каналам - 3 операции (независимых расчёта), иначе всё в 1 операции
        int cnumLength = Params.UseSeparateChannelsCalc || Params.UseUnitedCnum ? HistogramSize : channels.Length * HistogramSize;  // 768 для трёх каналов, если UseUnitedCnum = false
        var cnums = Enumerable.Range(0, operations).Select(_ => new int[cnumLength]).ToArray();  // Счётчики для каждой операции (гистограммы по операциям)

        var channelNames = Params.UseSeparateChannelsCalc
            ? Params.Channels.Select(channel => channel.ToString()).ToArray()
            : new[] { $"combined ({string.Join(", ", Params.Channels)})" };

        _writeToLog($"CSA settings: blocks={Params.ImgBlocks.BlocksNum}; block size={Params.BlockWidth}x{Params.BlockHeight}; " +
            $"traversal={Params.TraverseType}; accumulation={Params.UsePreviousCnums}; separate channels={Params.UseSeparateChannelsCalc}; " +
            $"united histogram={Params.UseUnitedCnum}; exclude zero pairs={Params.ExcludeZeroPairs}; " +
            $"exclude one category={Params.ExcludeOneColorBlocks}; unify categories={Params.UseUnifiedCategories}; " +
            $"unifying threshold={Params.UnifyingCategoriesThreshold}; normalize expected frequencies={Params.NormalizeExpectedFrequencies}; " +
            $"pseudocounts (cnum +1)={Params.UseIncreasedCnum}; p-value threshold={Params.Threshold:G17}");

        if (Params.UseIncreasedCnum)
            foreach (var histogram in cnums)
                Array.Fill(histogram, 1);

        var hidden = new int[operations];  // Число блоков со скрытием на основе сравнения pValue с порогом
        var analyzedBlocks = new int[operations];  // Число проанализированных блоков (не считая тех, для которых посчитали анализ невозможным)
        var coloring = Params.Visualize ? new byte[Params.ImgBlocks.BlocksNum] : [];  // Визуализация, если включена

        var expected = new List<double>(cnumLength / 2);
        var observed = new List<double>(cnumLength / 2);
        var lowExpected = new List<double>(cnumLength / 2);
        var lowObserved = new List<double>(cnumLength / 2);

        var image = Params.Image.GetScImage();
        long processedPixels = 0;

        // Для общей гистограммы RGB по целым строкам или столбцам можно заранее посчитать частоты каждого блока
        bool byRows = Params.BlockWidth == image.Width && Params.BlockHeight == 1;
        bool byColumns = Params.BlockWidth == 1 && Params.BlockHeight == image.Height;
        bool useRgb = channels.Length == 3 && 
                      channels[0] == (int)ImgChannel.Red &&
                      channels[1] == (int)ImgChannel.Green && 
                      channels[2] == (int)ImgChannel.Blue;
        bool useLineHistograms = (byRows || byColumns) && useRgb && Params.UseUnitedCnum && !Params.UseSeparateChannelsCalc;

        int linesNum = Math.Min(Params.ImgBlocks.BlocksNum, MaxLinesNum);
        var lineHistograms = useLineHistograms ? new int[linesNum * HistogramSize] : null;

        // Обходим по блокам
        for (int index = 0; index < Params.ImgBlocks.BlocksNum; index++)
        {
            if (index % 32 == 0)
                AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

            var block = BlocksTraverseHelper.GetBlockIndexesBy2DLinearIndex(index, Params.ImgBlocks, Params.TraverseType);
            var blockCoords = Params.ImgBlocks[block.Y, block.X];
            long blockPixels = (long)(blockCoords.Rd.X - blockCoords.Lt.X + 1) * (blockCoords.Rd.Y - blockCoords.Lt.Y + 1);  // Количество пикселей в блоке
            processedPixels += blockPixels;

            // Сколько всего обработаем значений цветовых байт
            long sampleSize = Params.UsePreviousCnums ? processedPixels : blockPixels;
            if (!Params.UseSeparateChannelsCalc)
                sampleSize *= channels.Length;

            if (!Params.UsePreviousCnums)  // Если не используем накопление - для каждого блока считаем с 0
                foreach (var histogram in cnums)
                    Array.Fill(histogram, Params.UseIncreasedCnum ? 1 : 0);

            // Считаем частоты цветов
            if (lineHistograms is not null)
            {
                int line = index % linesNum;
                if (line == 0)
                {
                    if (index > 0)
                        Array.Clear(lineHistograms);

                    int count = Math.Min(linesNum, Params.ImgBlocks.BlocksNum - index);
                    CalculateLineHistograms(image, byColumns, index, count, lineHistograms);
                }

                // Добавляем частоты строго в порядке обхода блоков, т.к. при накоплении каждый результат зависит от предыдущих
                int offset = line * HistogramSize;
                for (int i = 0; i < HistogramSize; i++)
                    cnums[0][i] += lineHistograms[offset + i];
            }
            else
            {
                for (int y = blockCoords.Lt.Y; y <= blockCoords.Rd.Y; y++)
                {
                    var row = image.GetPixelRow(y);
                    for (int x = blockCoords.Lt.X; x <= blockCoords.Rd.X; x++)
                    {
                        var pixel = row[x];
                        for (int c = 0; c < channels.Length; c++)
                        {
                            int histogramIndex = 0;
                            int valueIndex = pixel[channels[c]];

                            if (Params.UseSeparateChannelsCalc)
                                histogramIndex = c;
                            else if (!Params.UseUnitedCnum)
                                valueIndex += c * HistogramSize;

                            cnums[histogramIndex][valueIndex]++;
                        }
                    }
                }
            }

            // Из полученных частот цветов формируем массивы наблюдаемых и ожидаемых значений
            for (int operation = 0; operation < operations; operation++)
            {
                expected.Clear();
                observed.Clear();

                // Формируем массивы
                var cnum = cnums[operation];
                for (int i = 0; i < cnumLength; i += 2)
                {
                    double value = ((double)cnum[i] + cnum[i + 1]) / 2;
                    if (value > 0 || !Params.ExcludeZeroPairs)
                    {
                        expected.Add(value);
                        observed.Add(cnum[i]);
                    }
                }

                // Объединяем низкочастотные категории
                int categoriesBeforeUnifying = expected.Count;
                if (Params.UseUnifiedCategories && expected.Count >= 2)
                    UnifyCategories(expected, observed, lowExpected, lowObserved);

                // Проверяем, что блок можем проанализировать
                if (expected.Count == 0 || (expected.Count == 1 && Params.ExcludeOneColorBlocks))
                {
                    if (_verboseLog)
                        _writeToLog($"Block {index + 1}, channel {channelNames[operation]}: samples={sampleSize}; " +
                            $"categories before/after unifying={categoriesBeforeUnifying}/{expected.Count}; skipped: insufficient categories.");
                    continue;
                }

                // Пустую наблюдаемую выборку нельзя использовать для нормировки.
                // Пропускаем такую проверку, чтобы не получить деление на ноль или ложное pValue = 1.
                if (Params.NormalizeExpectedFrequencies && !observed.Any(value => value > 0))
                {
                    if (_verboseLog)
                        _writeToLog($"Block {index + 1}, channel {channelNames[operation]}: skipped: observed total is zero; cannot normalize expected frequencies.");
                    continue;
                }

                // Анализ по критерию Хи-квадрат и расчёт и сравнение pValue
                analyzedBlocks[operation]++;
                var chi = MathMethods.ChiSqr(expected, observed, normalizeExpectedFrequencies: Params.NormalizeExpectedFrequencies);
                if (chi.pValue > Params.Threshold)  // Считаем по порогу для автоматической попытки определения объёма встроенных данных вместо поиска перепадов на гистограмме
                {
                    hidden[operation]++;

                    // Считаем, в скольки каналах этот блок помечен как hidden, если анализ раздельный по каналам
                    // те блоки, для которых больше каналов вернуло, что со скрытием, будут более "красными"
                    if (Params.Visualize)
                        coloring[block.Y * Params.ImgBlocks.BlocksInRow + block.X]++;
                }

                if (_verboseLog)
                {
                    double expectedScale = 1;
                    if (Params.NormalizeExpectedFrequencies)
                        expectedScale = observed.Sum() / expected.Sum();

                    _writeToLog($"Block {index + 1}, channel {channelNames[operation]}: samples={sampleSize}; " +
                        $"categories before/after unifying={categoriesBeforeUnifying}/{expected.Count}; " +
                        $"degrees of freedom={Math.Max(1, expected.Count - 1)}; expected scale={expectedScale:G17}; " +
                        $"minimum expected={expected.Min() * expectedScale:G17}; " +
                        $"statistic={chi.statistic:G17}; p-value={chi.pValue:G17}; positive={chi.pValue > Params.Threshold}");
                }
            }
        }

        double overallVolume = 0;
        for (int operation = 0; operation < operations; operation++)
        {
            // Если не оказалось ни одного пригодного для анализа блока - NaN
            double volume = analyzedBlocks[operation] == 0 ? double.NaN : (double)hidden[operation] / analyzedBlocks[operation];  // Относительный объём встраивания

            overallVolume += volume;
            if (Params.UseSeparateChannelsCalc)  // Если по каналам - дописываем в соответствующий результат
                result.MessageRelativeVolumesByChannels![(ImgChannel)channels[operation]] = volume;

            int skipped = Params.ImgBlocks.BlocksNum - analyzedBlocks[operation];
            _writeToLog($"CSA channel {channelNames[operation]}: analyzed={analyzedBlocks[operation]}; skipped={skipped}; positive (hidden)={hidden[operation]}");

            if (analyzedBlocks[operation] == 0)
                result.LogWarning($"Insufficient data for CSA channel {channelNames[operation]}: no usable checks. The volume estimate is unavailable.");
            else
                _writeToLog($"Relative message volume at channel {channelNames[operation]} = {volume:G17}");
        }

        // Если по одному из каналов - NaN, общей оценки не будет
        result.MessageRelativeVolume = overallVolume / operations;
        if (double.IsFinite(result.MessageRelativeVolume))
            _writeToLog($"Average relative message volume = {result.MessageRelativeVolume:G17}");
        else
            result.LogWarning("Average CSA volume estimate is unavailable: insufficient data for at least one selected channel.");

        if (Params.Visualize)
        {
            result.Image = Params.Image.DeepClone();
            result.Image.GetScImage().EditPixelRows((y, row) =>
            {
                int blockY = y / Params.BlockHeight;
                if (blockY >= Params.ImgBlocks.BlocksInColumn)
                    return;

                for (int x = 0; x < row.Length; x++)
                {
                    int blockX = x / Params.BlockWidth;
                    if (blockX >= Params.ImgBlocks.BlocksInRow)
                        break;

                    int coloringBlockValue = coloring[blockY * Params.ImgBlocks.BlocksInRow + blockX];
                    int strength = 66;

                    if (coloringBlockValue > 0)
                        strength = Params.UseSeparateChannelsCalc ? 100 * coloringBlockValue / channels.Length : 100;

                    var pixel = row[x];
                    int red = coloringBlockValue == 0 ? 0 : 255;
                    int green = coloringBlockValue == 0 ? 255 : 0;

                    row[x] = new ScPixel(
                        MixChannel(pixel.Red, red, strength),
                        MixChannel(pixel.Green, green, strength),
                        MixChannel(pixel.Blue, 0, strength),
                        pixel.Alpha);
                }
            });
        }
    }

    // Для вертикального обхода берём полосу столбцов и проходим её по строкам
    // Так соседние пиксели читаются подряд, а частоты каждого столбца записываются в свою гистограмму
    private static void CalculateLineHistograms(ScImage image, bool byColumns, int firstLine, int linesNum, int[] histograms)
    {
        int partsNum = (linesNum + LinesInPart - 1) / LinesInPart;

        AnalysisParallel.For(0, partsNum, part =>
        {
            int start = firstLine + part * LinesInPart;
            int end = Math.Min(start + LinesInPart, firstLine + linesNum);

            int startY = byColumns ? 0 : start;
            int endY = byColumns ? image.Height : end;
            int startX = byColumns ? start : 0;
            int endX = byColumns ? end : image.Width;

            for (int y = startY; y < endY; y++)
            {
                if (y % 32 == 0)
                    AnalysisSession.CancellationToken.ThrowIfCancellationRequested();

                var row = image.GetPixelRow(y);
                for (int x = startX; x < endX; x++)
                {
                    int line = byColumns ? x : y;
                    int offset = (line - firstLine) * HistogramSize;
                    var pixel = row[x];

                    histograms[offset + pixel.Red]++;
                    histograms[offset + pixel.Green]++;
                    histograms[offset + pixel.Blue]++;
                }
            }
        });
    }

    // Раскрашивание пикселя для визуализации
    private static byte MixChannel(byte original, int target, int strength)
    {
        return (byte)((original * (255 - strength) + target * strength + 127) / 255);
    }

    // Объединение низкочастотных категорий
    private void UnifyCategories(List<double> expected, List<double> observed, List<double> lowExpected, List<double> lowObserved)
    {
        lowExpected.Clear();
        lowObserved.Clear();

        // Нормальные категории переписываем в начало, те, которые меньше порога записываем в отдельные массивы
        int kept = 0;
        for (int i = 0; i < expected.Count; i++)
        {
            if (expected[i] > Params.UnifyingCategoriesThreshold)
            {
                expected[kept] = expected[i];
                observed[kept] = observed[i];
                kept++;
            }
            else
            {
                lowExpected.Add(expected[i]);
                lowObserved.Add(observed[i]);
            }
        }

        // Из изначальных массивов убираем лишние данные (хвосты, если сохранённых категорий меньше всего изначальных)
        expected.RemoveRange(kept, expected.Count - kept);
        observed.RemoveRange(kept, observed.Count - kept);

        // Обходим низкочастотные, добавляем к текущей каждую следующую и убираем в основной массив, когда достигает порога
        while (lowExpected.Count > 1)
        {
            int remaining = 0;
            for (int i = 0; i < lowExpected.Count; i += 2)
            {
                double e = lowExpected[i];
                double o = lowObserved[i];

                if (i + 1 < lowExpected.Count)
                {
                    e += lowExpected[i + 1];
                    o += lowObserved[i + 1];
                }

                if (e > Params.UnifyingCategoriesThreshold)
                {
                    expected.Add(e);
                    observed.Add(o);
                }
                else
                {
                    lowExpected[remaining] = e;
                    lowObserved[remaining] = o;
                    remaining++;
                }
            }

            lowExpected.RemoveRange(remaining, lowExpected.Count - remaining);
            lowObserved.RemoveRange(remaining, lowObserved.Count - remaining);
        }

        // Если осталась категориях
        if (lowExpected.Count == 1)
        {
            if (expected.Count == 0)  // Если единственная категория - записываем
            {
                expected.Add(lowExpected[0]);
                observed.Add(lowObserved[0]);
            }
            else  // Иначе последнюю оставшуюся категорию добавляем к минимальной по ожидаемым частотам
            {
                int minimum = 0;

                for (int i = 1; i < expected.Count; i++)
                    if (expected[i] < expected[minimum])
                        minimum = i;

                expected[minimum] += lowExpected[0];
                observed[minimum] += lowObserved[0];
            }
        }
    }
}

#region Notes

/*
 * При оценке частот сразу по всему изображению гораздо легче пропустить встроенные сообщения не очень больших объёмов. Фактически, такой способ имел бы точность (шанс обнаружения), сильно зависящую от (неизвестному стегоаналитику) объёму встраивания - при близких к 100 и вероятность обнаружения высокая, при более низких в любых местах встраивания - и шанс обнаружения низкий. Но не зная заранее объём встраивания, и не имея дополнительных аналитических/эмпирических данных крайне тяжело было бы оценить и точность полученной оценки, т.е. такую оценку в принципе сложно интерпретировать с точки зрения СА.
 * При оценке без накопления: главная проблема - меньше статистических данных при оценке одной строки, а значит, и сложнее отклонить устойчивое отклонение от случайного (вообще говоря, в обе стороны: т.е. можем ошибочно оценить строку как аномальную, так и аномальную строку "пропустить").
 * При этом накопление всё так же лучше показывает аномалии на большем объёме встраивания: если сохраняется при накопление большое отклонение, то оно есть. Однако при нём возможна и лучшая подтверждаемость аномалий на меньших объёмах и в отдельных участках при последовательном обходе, и вероятность обнаружения скрытия не зависит только от объёма встроенных данных (хотя и продолжает влиять).
 * В некотором роде, при использовании накопления мы принимаем риск "размытия"/"заглушения" отдельных и небольших или слабо проявленных, но реальных аномалий (встраивания), но защищаемся от постоянных случайных вбросов аномальных наблюдений на каждой отдельной строке из-за потенциального недостатка данных.
 * (Везде тут с точки зрения CSA "аномальность"/"отклонение" - это равномерность, равновероятность исходов (близость значений частот), т.к. это и есть маркер встраивания).
 * Фактически, для изображений с "длинными" строками ("блоками" в общем случае) накопление может быть излишним или даже более вредным - если для каждой "строки" достаточно статистических данных, при определённом их объёме накопление может стать "большим риском" и ухудшать точность, но это в равной степени зависит и от реального распределения частот (при малом дисбалансе частот в пустом контейнере результат может быть сильно ошибочным - т.е. требуется, как минимум, согласно гипотезе метода CSA получить оценку того, какие дисбалансы частот можно считать "естественны" для незаполненного изображения (если согласно CSA считаем, что в изображениях без встраивания дисбаланс должен быть заметно выше); т.е. вопрос отключения накопления для "длинных" изображений требует по-хорошему отдельного исследования и получения неких эмпирических оценок).
 * В статистике Пирсона в числителе квадрат сильнее увеличивает перекос значений. Поэтому после накопленной части со встроенным сообщением (где ~поровну частоты) быстрее "восстанавливаемся" и получаем оценки не заполненных строк.
 * В целом, CSA лучше всего работает со встраиванием в начале изображения: с накоплением лучше и точнее подтверждается аномальность и наличие встроенных данных, а затем "пустые" строки довольно быстро (из-за квадратичного роста разницы в числителе статистике Пирсона) "сбивают" накопленную статистику (если их остаётся достаточно, зависит, конечно, и от длин строк), благодаря чему из-за них формируется условно более-менее корректная оценка доли "пустых", не-аномальных. Т.е. именно такой сценарий лучше всего должен детектироваться методом, встраивания в середину/конец даже при том же контейнере и объёме сообщения - теоретически, сильнее сбивают оценку долей заполненных и нет.
 * Скрытые сообщения низкого объёма в начале изображения принципиально тяжело обнаружить: накопления ещё не произошло, и статистических данных мало для более корректной оценки по критерию Хи-квадрат Пирсона. Особенно проблемно для малых изображений. Тут и возникает в т.ч. проблема, что тяжело отличить аномалии малого объёма статистических данных (которые тут в обе стороны работают в начале анализа) от малого объёма встроенных данных в начале и от зашумлённости контейнера в целом (т.е. близости частот на незаполенном изображении).
 * Разумный выход - скользящее окно с захватом нескольких строк вместо накопления overall, но это уже де-факто другой метод (хотя и на основе CSA, отдельное расширение) - см. "Defending Against Statistical Steganalysis" (Niels Provos).
 */

#endregion
