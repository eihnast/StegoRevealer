namespace StegoRevealer.StegoCore.CommonLib;

// Обёртка над Parallel, инкапуслирующая опции запуска методов Parallel и котролирующая вложенность и степень параллелизма
public static class AnalysisParallel
{
    private const int MinItemsPerWorker = 16;  // Минимальное число элементов, при котором распараллеливаем задачу
    private const int ItemsNumToCheckCancellation = 32;  // Проверяем отмену каждый 32 элемента

    private static readonly AsyncLocal<int> _parallelDepth = new();  // Вложенность вызова метода AnalysisParallel в текущей цепочке исполнения

    private static int _maxDegree = Math.Max(1, Environment.ProcessorCount);
    public static int MaxDegreeOfParallelism  // Общий предел числа потоков
    {
        get => Volatile.Read(ref _maxDegree);
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(value));
            Volatile.Write(ref _maxDegree, value);
        }
    }

    public static void For(int fromInclusive, int toExclusive, Action<int> body)
    {
        var token = AnalysisSession.CancellationToken;
        int degree = _parallelDepth.Value == 0 ? MaxDegreeOfParallelism : 1;  // Для вложенного вызова используется 1 поток, не параллельно

        _parallelDepth.Value++;

        try
        {
            if (degree == 1 || toExclusive - fromInclusive < MinItemsPerWorker)
            {
                // Иметь в виду, что даже если в итоге запустили обычный for, глубина - +1, т.е. вложенный AnalysisParallel.For в любом случае будет последовательно
                for (int i = fromInclusive; i < toExclusive; i++)
                {
                    if (i % ItemsNumToCheckCancellation == 0)  // Проверка отмены
                        token.ThrowIfCancellationRequested();
                    body(i);
                }
            }
            else
            {
                Parallel.For(fromInclusive, toExclusive, new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = token }, body);
            }
        }
        finally
        {
            _parallelDepth.Value--;
        }
    }

    // Выполнение по частям с возвратом массива результатов вычисления частей
    public static T[] ExecuteInParts<T>(int count, Func<int, int, T> work, int minPartSize = 16, int? maxPartsNum = null)
    {
        // Если вложенный - 1; иначе - минимум о переданного и определённых в AnalysisParallel.MaxDegreeOfParallelism числа
        int partsNum = _parallelDepth.Value == 0 ? Math.Min(maxPartsNum ?? MaxDegreeOfParallelism, MaxDegreeOfParallelism) : 1;

        // Если элементов мало - не распараллеливаем, иначе - определяем число частей по минимальному размеру части
        partsNum = Math.Max(1, Math.Min(partsNum, (count + minPartSize - 1) / minPartSize));

        var results = new T[partsNum];
        var token = AnalysisSession.CancellationToken;

        _parallelDepth.Value++;

        try
        {
            void Run(int i)
            {
                token.ThrowIfCancellationRequested();
                results[i] = work((int)((long)count * i / partsNum), (int)((long)count * (i + 1) / partsNum));
                token.ThrowIfCancellationRequested();
            }

            if (partsNum == 1)
                Run(0);
            else
                Parallel.For(0, partsNum, new ParallelOptions { MaxDegreeOfParallelism = partsNum, CancellationToken = token }, Run);

            return results;
        }
        finally
        {
            _parallelDepth.Value--;
        }
    }

    // Обёртка над обычным Parallel.For с учётом вложенности и степени параллелизма AnalysisParallel
    public static void For<T>(int start, int end, Func<T> init, Func<int, ParallelLoopState, T, T> body, Action<T> finish)
    {
        int degree = _parallelDepth.Value == 0 ? MaxDegreeOfParallelism : 1;

        _parallelDepth.Value++;

        try
        {
            Parallel.For(start, end, new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = AnalysisSession.CancellationToken }, init, body, finish);
        }
        finally
        {
            _parallelDepth.Value--;
        }
    }

    // Обёртка над обычным Parallel.ForEach с учётом вложенности и степени параллелизма AnalysisParallel
    public static void ForEach<T, TLocal>(IEnumerable<T> items, Func<TLocal> init, Func<T, ParallelLoopState, TLocal, TLocal> body, Action<TLocal> finish)
    {
        int degree = _parallelDepth.Value == 0 ? MaxDegreeOfParallelism : 1;

        _parallelDepth.Value++;

        try
        {
            Parallel.ForEach(items, new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = AnalysisSession.CancellationToken }, init, body, finish);
        }
        finally
        {
            _parallelDepth.Value--;
        }
    }

    // Выполнение набора задач через For с учётом логики обработки вложенности и степени параллелизма AnalysisParallel
    // (например, если будут переданы 2 задачи - выполнятся последовательно)
    public static void Invoke(params Action[] actions) => For(0, actions.Length, i => actions[i]());
}
