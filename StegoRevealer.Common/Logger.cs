using System.Diagnostics;

namespace StegoRevealer.Common;

public class Logger : IDisposable
{
    private const long MaxLogTime = 1000 * 60 * 60 * 2; // 2 часа

    public void Log(string message, Constants.LogMessageType type, bool lineFeed = true) => LogInner(message, type, lineFeed);


    private readonly Stopwatch _timer = Stopwatch.StartNew();

    public string LogName { get; private set; } = string.Empty;
    public string FileSuffix { get; set; } = string.Empty;


    private readonly object _logLock = new object();
    private bool _isDisposed = false;
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }
    protected virtual void Dispose(bool disposing)
    {
        lock (_logLock)
        {
            if (_isDisposed)
                return;

            if (disposing)
                CloseLog();

            _isDisposed = true;
        }
    }
    ~Logger() => Dispose(false);


    private StreamWriter? _logWriter;
    public bool CanLog { get => _logWriter is not null; }
    private bool _logWasCreated = false;

    public Logger(string? fileSuffix = null)
    {
        FileSuffix = string.IsNullOrEmpty(fileSuffix) ? string.Empty : fileSuffix;
        CreateLogWriter();
    }

    private void CreateLogWriter()
    {
        if (_logWasCreated)
            return;

        try
        {
            string logsDir = Tools.GetOrCreateLogsDirPath();
            string suffix = string.IsNullOrEmpty(FileSuffix) ? string.Empty : $"_{FileSuffix}";

            for (int i = 0; i < 5; i++)
            {
                string logName = $"sr_log{suffix}_{Random.Shared.Next(10_000_000, 100_000_000)}_{DateTime.Now:yy-MM-dd-HH-mm-ss}.log";
                string logPath = Path.Combine(logsDir, logName);

                try
                {
                    _logWriter = new StreamWriter(File.Open(logPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
                    LogName = logName;
                    _logWasCreated = true;
                    _timer.Restart();
                    return;
                }
                catch (IOException) when (File.Exists(logPath))
                {
                    // При совпадении имён логов нескольких экземпляров приложения пробуем другое имя
                }
            }
        }
        catch
        {
            _logWriter = null;
        }
    }

    private void CheckSettingAndTryCreateLog()
    {
        if (_logWriter is null)
            CreateLogWriter();
    }

    private void WriteStringInLog(string message, bool lineFeed)
    {
        if (_logWriter is null)
            CreateLogWriter();

        if (_timer.ElapsedMilliseconds >= MaxLogTime)
        {
            _timer.Restart();

            string oldLogName = LogName;
            CloseLog();
            CheckSettingAndTryCreateLog();

            LogInner($"This log is a continuation of the '{oldLogName}' (cut-off log time is {MaxLogTime} ms)", Constants.LogMessageType.Info, lineFeed: true);
        }

        if (_logWriter is not null)
        {
            try
            {
                if (lineFeed)
                    _logWriter.WriteLine(message);
                else
                    _logWriter.Write(message);
                _logWriter.Flush();
            }
            catch
            {
                // Любая ошибка записи в лог на этом этапе игнорируется, т.к. записать в лог её нельзя, но это недостаточно критично для завершения программы
            }
        }
    }

    private void CloseLog()
    {
        _logWriter?.Close();
        _logWriter?.Dispose();
        _logWriter = null;
        _logWasCreated = false;
    }

    private void LogInner(string message, Constants.LogMessageType type, bool lineFeed)
    {
        lock (_logLock)
        {
            if (_isDisposed)
                return;

            string dateTimePrefix = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss:fff ");
            string typePrefix = Constants.LogPrefixDictionary[type];
            WriteStringInLog(dateTimePrefix + typePrefix + message, lineFeed);
        }
    }

}
