using MathNet.Numerics.Statistics;

namespace StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;

/// <summary>
/// Поиск подозрительных интервалов в последовательности C
/// </summary>
internal sealed class KzhaIntervalFinder
{
    private const int MinimumLength = 8;
    private const int BackgroundWindow = 8;

    private readonly KzhaParameters _parameters;
    private readonly Action<string> _writeToLog;
    private readonly CancellationToken _cancellationToken;
    private readonly bool _verboseLog;

    public KzhaIntervalFinder(KzhaParameters parameters, Action<string> writeToLog, CancellationToken cancellationToken = default, bool verboseLog = false)
    {
        _parameters = parameters;
        _writeToLog = writeToLog;
        _cancellationToken = cancellationToken;
        _verboseLog = verboseLog;
    }

    // Ищет интервалы "ступенек" - непрерывных областей высоких значений C-sequence
    public List<KzhaInterval> Find(IReadOnlyList<double> sequence)
    {
        ValidateParameters(_parameters);
        _cancellationToken.ThrowIfCancellationRequested();

        for (int i = 0; i < sequence.Count; i++)
        {
            CheckCancellation(i);
            if (!double.IsFinite(sequence[i]) || sequence[i] < 0)
                throw new ArgumentException("Последовательность C должна содержать конечные неотрицательные значения.");
        }

        if (sequence.Count < MinimumLength)
        {
            _writeToLog("Недостаточно блоков для извлечения хотя бы одного байта.");
            return new List<KzhaInterval>();
        }

        switch (_parameters.SearchMethod)
        {
            case KzhaSearchMethod.Original:
                return FindByOriginalMethod(sequence);
            case KzhaSearchMethod.StegAnalyzer:
                return FindByStegAnalyzerMethod(sequence);
            case KzhaSearchMethod.Hybrid:
                return FindByHybridMethod(sequence);
            default:
                throw new ArgumentOutOfRangeException(nameof(_parameters.SearchMethod));
        }
    }

    internal static void ValidateParameters(KzhaParameters parameters)
    {
        if (!Enum.IsDefined(parameters.SearchMethod))
            throw new ArgumentOutOfRangeException(nameof(parameters.SearchMethod), "Неизвестный способ поиска.");
        if (!double.IsFinite(parameters.Threshold) || parameters.Threshold < 0)
            throw new ArgumentOutOfRangeException(nameof(parameters.Threshold), "Минимальный уровень должен быть конечным и неотрицательным.");
        if (!double.IsFinite(parameters.CutCoefficient) || parameters.CutCoefficient <= 0 || parameters.CutCoefficient > 1)
            throw new ArgumentOutOfRangeException(nameof(parameters.CutCoefficient), "Коэффициент отсечки должен находиться в интервале (0; 1].");
    }

    /// <summary>
    /// Согласно методу Белима и Вильховского
    /// </summary>
    private List<KzhaInterval> FindByOriginalMethod(IReadOnlyList<double> sequence)
    {
        var result = new List<KzhaInterval>();

        // 1. Считаем модули конечных разностей соседних значений C - массив перепадов d
        var differences = new double[sequence.Count - 1];
        for (int i = 1; i < sequence.Count; i++)
        {
            CheckCancellation(i);
            differences[i - 1] = Math.Abs(sequence[i] - sequence[i - 1]);
        }

        // 2. Находим среднее и сумму квадратов отклонений, сохраняем три максимальных перепада
        double mean = 0;
        double squaredDeviations = 0;
        double firstMaximum = 0;
        double secondMaximum = 0;
        double thirdMaximum = 0;

        for (int i = 0; i < differences.Length; i++)
        {
            CheckCancellation(i);
            double value = differences[i];
            double differenceFromMean = value - mean;
            mean += differenceFromMean / (i + 1);
            squaredDeviations += differenceFromMean * (value - mean);

            if (value > firstMaximum)
            {
                thirdMaximum = secondMaximum;
                secondMaximum = firstMaximum;
                firstMaximum = value;
            }
            else if (value > secondMaximum)
            {
                thirdMaximum = secondMaximum;
                secondMaximum = value;
            }
            else if (value > thirdMaximum)
            {
                thirdMaximum = value;
            }
        }

        // 3. СКО последовательности разностей и нижний уровень R
        double variance = Math.Max(0, squaredDeviations / differences.Length);
        double standardDeviation = Math.Sqrt(variance);
        double lowerLevel = mean + standardDeviation;  // R - среднее + СКО массива d - разниц соседних (перепадов)
        _writeToLog($"Поиск интервала методом Original: max={firstMaximum:F4}; среднее={mean:F4}; СКО={standardDeviation:F4}; R={lowerLevel:F4}.");

        // 4. Y, выше которого находятся ровно два элемента C: max(R, третий максимум) <= Y < второй максимум <= первый максимум
        // Поиск согласно статье, но без перебора: третий максимум можно принять как Y, выше него только два первых максимума,
        // если он больше R - подходит, если меньше - то R - минимальное значение, с которого ищем
        double searchLevel = Math.Max(lowerLevel, thirdMaximum);
        if (!double.IsFinite(searchLevel) || searchLevel >= secondMaximum)
        {
            _writeToLog("Поиск интервала методом Original: уровня Y с ровно двумя строгими превышениями нет.");
            return result;
        }

        // 5. Находим индексы двух максимальных перепадов
        int firstTransition = -1;
        int secondTransition = -1;
        for (int i = 0; i < differences.Length; i++)
        {
            CheckCancellation(i);
            if (differences[i] <= searchLevel)
                continue;

            int blockIndex = i + 1;
            if (firstTransition < 0)
                firstTransition = blockIndex;
            else
                secondTransition = blockIndex;
        }

        // 6. Перевод в границы блоков (последний - включительный)
        int left = firstTransition;
        int right = secondTransition - 1;
        _writeToLog($"Поиск интервала методом Original: Y={searchLevel:F4}; переходы={firstTransition}, {secondTransition}; интервал=[{left}:{right}].");
        if (right - left + 1 < MinimumLength)
        {
            _writeToLog($"Поиск интервала методом Original: найденная область короче {MinimumLength} блоков.");
            return result;
        }

        // 7. Оценка порога - минимум последовательности C внутри интервала
        double minimum = GetMinimum(sequence, left, right);
        result.Add(new KzhaInterval(left, right, minimum, minimum));  // Этот метод всегда находит один интервал
        return result;
    }

    /// <summary>
    /// Модицифированный поиск, разработанный для StegAnalyzer
    /// </summary>
    private List<KzhaInterval> FindByStegAnalyzerMethod(IReadOnlyList<double> sequence)
    {
        var result = new List<KzhaInterval>();

        // 1. Максимальное значение последовательности C
        double maximum = GetMaximum(sequence);

        // 2. Получаем реальный уровень отсечки (то, что ниже - не рассматриваем для отбора интервала)
        double cut = maximum * _parameters.CutCoefficient;
        _writeToLog($"Поиск интервала методом StegAnalyzer: max(C)={maximum:F4}; отсечка={cut:F4}.");

        // 3. Проходим по C слева направо и выделяем непрерывные участки высоких значений (больше отсечки)
        int left = 0;
        for (int i = 0; i <= sequence.Count; i++)
        {
            CheckCancellation(i);
            if (i < sequence.Count && sequence[i] >= cut)
                continue;

            int right = i - 1;  // Сохраняем сразу включительный правый индекс "ступеньки"
            int length = right - left + 1;
            if (length >= MinimumLength)  // Не рассматриваем интервалы с длиной меньше допустимой
            {
                // 4. Ищем минимум участка и сохраняем
                double minimum = GetMinimum(sequence, left, right);
                result.Add(new KzhaInterval(left, right, minimum, minimum));
            }
            else if (_verboseLog && length > 0)
            {
                _writeToLog($"Поиск интервала методом StegAnalyzer: участок [{left}:{right}] короче восьми блоков.");
            }

            left = i + 1;
        }

        // Этот метод возвращает все найденные интервалы
        return result;
    }

    /// <summary>
    /// Гибридный метод с поиском медианы трёх соседних значений, анализом непрерывных высоких участков и проверкой "фона"
    /// </summary>
    private List<KzhaInterval> FindByHybridMethod(IReadOnlyList<double> sequence)
    {
        var result = new List<KzhaInterval>();

        // 1. Сглаживание последовательности C
        // для каждого значения берём медиану трёх соседних (чтобы исключить одиночный выброс/провал)
        // крайние повторяют значения 2-го и 2-го от конца
        var smoothed = new double[sequence.Count];
        smoothed[0] = MedianOfThree(sequence[0], sequence[1], sequence[2]);
        for (int i = 1; i < sequence.Count - 1; i++)
        {
            CheckCancellation(i);
            smoothed[i] = MedianOfThree(sequence[i - 1], sequence[i], sequence[i + 1]);
        }
        int last = sequence.Count - 1;
        smoothed[last] = MedianOfThree(sequence[last - 2], sequence[last - 1], sequence[last]);

        // 2. Считаем относительную отсечку (аналогично StegAnalyzer), теперь по сглаженному C
        // По идее, решает одну из главных проблема подхода с "обрезкой" по методу StegAnalyzer -
        // единичные выбросы максимумов не дают обрезать так, что либо слишком много длинных участков шумов,
        // либо слишком "высокая" обрезка, не дающая зацепить участки встраивания.
        double maximum = GetMaximum(smoothed);
        double cut = maximum * _parameters.CutCoefficient;
        _writeToLog($"Поиск интервала гибридным методом: max после медианы={maximum:F4}; отсечка={cut:F4}.");

        // 3. Ищем все непрерывные участки высоких значений (аналогично StegAnalyzer, но с учётом фона)
        var backgroundBuffer = new double[BackgroundWindow];  // "Фон"
        int left = 0;
        for (int i = 0; i <= smoothed.Length; i++)
        {
            CheckCancellation(i);
            if (i < smoothed.Length && smoothed[i] != 0 && smoothed[i] >= cut)
                continue;

            int right = i - 1;
            int length = right - left + 1;
            if (length >= MinimumLength)  // Достигли конца интервала
            {
                // 4. Ищем реальный минимум участка (оригинальной последовательности C) и сохраняем
                // И ищем минимум сглаженного участка (для принятия решения далее, чтобы единичный провал ниже Params.Threshold
                // не отклонил весь интервал, т.е. сравнивать будем минимальный порог со сглаженным минимумом), т.о. тут Minimum != DetectionLevel
                double minimum = GetMinimum(sequence, left, right);
                double detectionLevel = GetMinimum(smoothed, left, right);

                // 5. Сравниваем уровень области с фоном с обеих сторон (фон - медиана 8 соседей слева и 8 - справа)
                double background = 0;
                int boundaryCount = 0;  // Количество сторон рассмотрения фона (лево / право, оба или одна)
                if (left > 0)
                {
                    int count = Math.Min(BackgroundWindow, left);
                    background = GetMedian(smoothed, left - count, count, backgroundBuffer);
                    boundaryCount++;
                }
                if (right < last)
                {
                    int count = Math.Min(BackgroundWindow, last - right);
                    double rightBackground = GetMedian(smoothed, right + 1, count, backgroundBuffer);
                    background = boundaryCount == 0 ? rightBackground : Math.Max(background, rightBackground);  // Выбираем фон по максимальном значению слева или справа
                    boundaryCount++;
                }
                double contrast = detectionLevel - background;  // Условно - высота ступени над фоном
                _writeToLog($"Поиск интервала гибридным методом: участок [{left}:{right}]; min(C)={minimum:F4}; уровень={detectionLevel:F4}; границ={boundaryCount}; контраст={contrast:F4}.");

                // 6. Финальная проверка: если фона не было или высота интервала над фоном недостаточная - отбрасываем интервал
                if (boundaryCount == 0)
                {
                    _writeToLog("Поиск интервала гибридным методом: область отклонена — наблюдаемый фон отсутствует.");
                }
                else if (detectionLevel <= _parameters.Threshold || contrast <= _parameters.Threshold)  // Пока считаем для обоих значений мин. порог одинаковым
                {
                    _writeToLog("Поиск интервала гибридным методом: область отклонена — недостаточный уровень или контраст.");
                }
                else
                {
                    var interval = new KzhaInterval(left, right, minimum, detectionLevel)
                    {
                        BoundaryCount = boundaryCount,
                        Contrast = contrast
                    };
                    result.Add(interval);
                }
            }
            else if (_verboseLog && length > 0)
            {
                _writeToLog($"Поиск интервала гибридным методом: участок [{left}:{right}] короче восьми блоков.");
            }

            left = i + 1;
        }

        // Шаг 7. Возвращаем все прошедшие проверку участки в порядке слева направо.
        // Анализатор запишет их в журнал и выберет самый длинный участок, прошедший порог.
        return result;
    }

    private double GetMaximum(IReadOnlyList<double> sequence)
    {
        double maximum = 0;
        for (int i = 0; i < sequence.Count; i++)
        {
            CheckCancellation(i);
            maximum = Math.Max(maximum, sequence[i]);
        }
        return maximum;
    }

    private double GetMinimum(IReadOnlyList<double> sequence, int left, int right)
    {
        double minimum = double.PositiveInfinity;
        for (int i = left; i <= right; i++)
        {
            CheckCancellation(i);
            minimum = Math.Min(minimum, sequence[i]);
        }
        return minimum;
    }

    // Можно было бы использовать MathNet.Numerics Median (ArrayStatistics.MedianInplace), но пришлось бы формировать много 3-хэлементных массивчиков
    // или часто перезаписывать 3-хэлементный буфер. Такой метод выделенно для 3-х элементов должен быть быстрее.
    private static double MedianOfThree(double first, double second, double third)
    {
        if (first > second)
        {
            double temporary = first;
            first = second;
            second = temporary;
        }

        if (second > third)
        {
            double temporary = second;
            second = third;
            third = temporary;
        }

        if (first > second)
            second = first;

        return second;
    }

    private static double GetMedian(IReadOnlyList<double> sequence, int start, int count, double[] buffer)
    {
        for (int i = 0; i < count; i++)
            buffer[i] = sequence[start + i];

        if (count == buffer.Length)
            return ArrayStatistics.MedianInplace(buffer);

        // Для неполного окна (< BackgroundWindow) передаём только реально заполненные значения
        var values = new double[count];
        Array.Copy(buffer, values, count);

        return ArrayStatistics.MedianInplace(values);
    }

    private void CheckCancellation(int index)
    {
        if (index % 1024 == 0)
            _cancellationToken.ThrowIfCancellationRequested();
    }
}

/// <summary>
/// Один непрерывный участок
/// </summary>
internal sealed class KzhaInterval
{
    public int Left { get; }
    public int Right { get; }
    public int Length => Right - Left + 1;
    public double Minimum { get; }
    public double DetectionLevel { get; }
    public int BoundaryCount { get; set; }
    public double Contrast { get; set; }

    public KzhaInterval(int left, int right, double minimum, double detectionLevel)
    {
        Left = left;
        Right = right;
        Minimum = minimum;
        DetectionLevel = detectionLevel;
    }
}
