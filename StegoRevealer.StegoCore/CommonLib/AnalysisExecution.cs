namespace StegoRevealer.StegoCore.CommonLib;

// Организует допуск к выполнению анализа: позволяет запускать только указанное число задач анализа одновременно,
// а также создаёт сессию анализа для вложенных вызовов.
// У приложения и у каждого запущенного сервера API своя очередь.
public sealed class AnalysisExecution : IDisposable
{
    private static readonly AnalysisExecution _default = new(1);
    private static readonly AsyncLocal<AnalysisExecution?> _current = new();

    private readonly SemaphoreSlim _semaphore;


    public AnalysisExecution(int maxConcurrentAnalyses)
    {
        _semaphore = new SemaphoreSlim(maxConcurrentAnalyses, maxConcurrentAnalyses);
    }


    // Ограничиваем число одновременно выполняемых задач анализа (в т.ч. с учётом подготовки данных для них)
    public async Task<T> RunWithLimitAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Если в этой очереди уже заняли место (например, в API до загрузки изображения), повторно ждать не нужно
        var previous = _current.Value;
        if (previous == this)
            return await work().ConfigureAwait(false);

        await _semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            _current.Value = this;
            return await work().ConfigureAwait(false);
        }
        finally
        {
            _current.Value = previous;
            _semaphore.Release();
        }
    }

    // Точка входа большой сложной задачи анализа, запуск через неё обеспечивает создание сессии и выбранную стратегию параллельности
    // Если очередь не задана снаружи - по умолчанию выполняем по одной задаче
    public static async Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Сессия есть - выполняется внешняя операция, не должны получить дедлок; в этом случае выполняется в этом же потоке
        // Наличие сессии считается признаком вложенности (даже если не создана RunAsync-ом)
        if (AnalysisSession.IsActive)
            return work();

        // Сессия нужна только на время самого анализа - до освобождения изображения должны снять с него блокировку
        T RunInSession()
        {
            using var session = AnalysisSession.Begin(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return work();
        }

        var execution = _current.Value ?? _default;
        return await execution.RunWithLimitAsync(() => Task.Run(RunInSession, cancellationToken), cancellationToken).ConfigureAwait(false);
    }


    public void Dispose() => _semaphore.Dispose();
}
