using Microsoft.AspNetCore.Mvc.Filters;
using StegoRevealer.StegoCore.CommonLib;

namespace StegoRevelaer.API.Services;

// Ограничиваем число одновременных запросов анализа до загрузки изображений, чтобы не держать в памяти всю очередь
public sealed class AnalysisRequestGate : IAsyncResourceFilter, IDisposable
{
    private readonly AnalysisExecution _analysisExecution;

    public AnalysisRequestGate(int maxConcurrentAnalyses)
    {
        _analysisExecution = new AnalysisExecution(maxConcurrentAnalyses);
    }

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        await _analysisExecution.RunWithLimitAsync(next.Invoke, context.HttpContext.RequestAborted).ConfigureAwait(false);
    }

    public void Dispose() => _analysisExecution.Dispose();
}
