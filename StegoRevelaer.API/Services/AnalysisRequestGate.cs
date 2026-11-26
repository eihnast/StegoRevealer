using Microsoft.AspNetCore.Mvc.Filters;

namespace StegoRevelaer.API.Services;

// Блокирует выполнение нескольких запросов анализа одновременно, чтобы не плодить одновременно много массивов в ходе обработки разных изображений
// Фактически, являтеся фильтром, который ставит в очередь запросы анализа, и пропускает их по одному
public sealed class AnalysisRequestGate : IAsyncResourceFilter, IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        await _semaphore.WaitAsync(context.HttpContext.RequestAborted).ConfigureAwait(false);

        try
        {
            await next().ConfigureAwait(false);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public void Dispose() => _semaphore.Dispose();
}
