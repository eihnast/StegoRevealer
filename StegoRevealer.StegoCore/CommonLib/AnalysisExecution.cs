namespace StegoRevealer.StegoCore.CommonLib;

// Организует допуск к выполнению анализа: позволяет запускать только одну задачу анализа одновременно,
// а также создаёт сессию анализа для вложенных вызовов
// Т.е. рассчитываем на хорошую параллельность одного анализа, и несколько внешних задач анализа ставим в очередь
// (быстрее отдать первый результат и не плодить одновременно много массивов в ходе обработки разных изображений)
// (другая цепочка исполнения на анализ ждёт текущей, т.к. у неё ещё нет сессии, и она дождётся освобождения семафора)
public static class AnalysisExecution
{
    private static readonly SemaphoreSlim _semaphore = new(1, 1);

    // Точка входа большой сложной задачи анализа, запуск через неё обеспечивает создание сессии и выбранную стратегию параллельности
    public static async Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Сессия есть - выполняется внешняя операция, не должны получить дедлок; в этом случае выполняется в этом же потоке
        // Наличие сессии считается признаком вложенности (даже если не создана RunAsync-ом)
        if (AnalysisSession.IsActive)
            return work();

        await _semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await Task.Run(() =>
            {
                using var session = AnalysisSession.Begin(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                return work();
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _semaphore.Release();
        }
    }
}
