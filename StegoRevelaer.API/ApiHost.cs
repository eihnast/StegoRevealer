using System.Text.Json.Serialization;
using StegoRevelaer.API.Services;

namespace StegoRevelaer.API;

public class ApiHost
{
    private CancellationTokenSource? _apiCts;
    private Task? _shutdownWaitTask;

    private Action<string>? LogsPush;

    public ApiHost(Action<string>? logsPush = null)
    {
        LogsPush = logsPush;

        var config = ApiConfigurator.Instance.ApiConfig;
        var builder = WebApplication.CreateBuilder();

        // Логирование
        if (LogsPush is not null)
        {
            // builder.Logging.ClearProviders();
            builder.Logging.AddProvider(new SrLoggerProvider(LogsPush));
        }

        if (config.EnableHttps)
            builder.WebHost.UseUrls(config.HttpAddress, config.HttpsAddress);
        else
            builder.WebHost.UseUrls(config.HttpAddress);

        builder.Services
            .AddControllers()
            .AddJsonOptions(options => options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)
            .AddApplicationPart(typeof(ApiHost).Assembly)
            .AddControllersAsServices();

        int maxConcurrentAnalyses = config.MaxConcurrentAnalyses;
        builder.Services.AddSingleton(_ => new AnalysisRequestGate(maxConcurrentAnalyses));
        builder.Services.AddOpenApi();

        ApiLogger.LogInfo("Starting StegoRevelaer API...");

        var app = builder.Build();

        ApiLogger.DefaultLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ApiHost");
        ApiLogger.LogInfo("Building StegoRevelaer API Host...");
        ApiLogger.LogInfo($"Maximum concurrent analyses: {maxConcurrentAnalyses}");

        RegisterClosingOperations(app.Lifetime);

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
        }

        if (config.EnableHttps && config.HttpsRedirection)
            app.UseHttpsRedirection();

        app.UseAuthorization();
        app.MapControllers();

        App = app;
    }

    private bool ClosingOperationsExecuted = false;

    private WebApplication? App;

    public CancellationTokenSource Start() => StartAsync().GetAwaiter().GetResult();

    public async Task<CancellationTokenSource> StartAsync()
    {
        if (App is null)
            throw new InvalidOperationException("API application is not initialized");

        _apiCts = new CancellationTokenSource();
        await App.StartAsync(_apiCts.Token).ConfigureAwait(false);
        _shutdownWaitTask = App.WaitForShutdownAsync(_apiCts.Token);  // При завершении через _apiCts?.Cancel() завершит работу хоста

        ApiLogger.LogInfo($"StegoRevelaer API started on {string.Join("; ", App.Urls)}");

        return _apiCts;
    }

    public void StartSync()
    {
        ApiLogger.LogInfo($"StegoRevelaer API started at {DateTime.Now}.");
        App?.Run();
    }

    public async Task Stop()
    {
        try
        {
            if (App is not null)
            {
                try
                {
                    if (_shutdownWaitTask is not null)
                    {
                        _apiCts?.Cancel();
                        await _shutdownWaitTask.ConfigureAwait(false);  // WaitForShutdownAsync вызовет StopAsync
                    }
                    else
                    {
                        await App.StopAsync().ConfigureAwait(false);
                    }
                }
                finally
                {
                    _shutdownWaitTask = null;
                    await App.DisposeAsync().ConfigureAwait(false);
                    App = null;
                }
            }
        }
        finally
        {
            _apiCts?.Dispose();
            _apiCts = null;
            ExecuteClosingOperations();
        }
    }

    private void ExecuteClosingOperations()
    {
        if (!ClosingOperationsExecuted)
        {
            ApiLogger.LogInfo("StegoRevelaer API is stopping...");
            ApiConfigurator.SaveConfig();
            ApiLogger.LogInfo("StegoRevelaer API stopped successfully.");

            ClosingOperationsExecuted = true;
        }
    }

    private void RegisterClosingOperations(IHostApplicationLifetime lifetime)
    {
        lifetime.ApplicationStopped.Register(ExecuteClosingOperations);
    }
}
