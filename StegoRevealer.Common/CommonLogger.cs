namespace StegoRevealer.Common;

public class CommonLogger : IDisposable, ILoggerService
{
    // Описание синглтона
    private static CommonLogger? _instance;
    private static readonly object _lock = new object();
    public static CommonLogger Instance
    {
        get
        {
            if (_instance is null)
            {
                lock (_lock)
                {
                    if (_instance is null)
                        _instance = new CommonLogger();
                }
            }
            return _instance;
        }
    }

    private readonly Lazy<Logger> _logger = new(() => new Logger());
    private CommonLogger() { }


    private bool _isDisposed = false;
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }
    protected virtual void Dispose(bool disposing)
    {
        if (_isDisposed)
            return;

        if (disposing && _logger.IsValueCreated)
            _logger.Value.Dispose();

        _isDisposed = true;
    }
    ~CommonLogger() => Dispose(false);

    public void Log(Constants.LogMessageType messageType, string message)
    {
        if (!_isDisposed && Configurator.IsLoggingEnabled)
            _logger.Value.Log(message, messageType);
    }

    public static void LogInfo(string message) => Instance.Log(Constants.LogMessageType.Info, message);
    public static void LogWarning(string message) => Instance.Log(Constants.LogMessageType.Warning, message);
    public static void LogError(string message) => Instance.Log(Constants.LogMessageType.Error, message);
}
