using System.Threading;
using Avalonia.Threading;
using ReactiveUI;
using StegoRevealer.UI.Tools.MvvmTools;
using StegoRevealer.UI.ViewModels.BaseViewModels;
using StegoRevelaer.API;
using StegoRevelaer.API.Entities.ApiConfig;
using StegoRevelaer.API.Services;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using System.Text;
using System.Threading.Tasks;

namespace StegoRevealer.UI.ViewModels.MainWindowViewModels;

public class ApiLauncherViewModel : MainWindowViewModelBaseChild
{
    private ApiHost? _apiHost;

    private readonly ConcurrentQueue<string> _pending = new();
    private int _pendingCharsNum = 0;  // Сколько символов ещё не запушили
    private int _droppedLinesNum = 0;  // Количество удалённых при переполнении очереди
    private Task? _launchTask;  // Задача запуска API
    private Task? _stopTask;    // Задача остановки API

    private readonly StringBuilder _logsSb = new();
    private readonly DispatcherTimer _flushTimer;

    private const int FlushIntervalMs = 33;
    private const int MaxChars = 1_000_000;   // Лимит размера текста логов
    private const int TrimToChars = 800_000;

    /// <summary>Запущен ли сервер API</summary>
    public bool IsApiLaunched
    {
        get => _isApiLaunched;
        set => this.RaiseAndSetIfChanged(ref _isApiLaunched, value);
    }
    private bool _isApiLaunched = false;

    /// <summary>Текст кнопки запуска/остановки</summary>
    public string LaunchBtnLabel
    {
        get => _launchBtnLabel;
        set => this.RaiseAndSetIfChanged(ref _launchBtnLabel, value);
    }
    private string _launchBtnLabel = string.Empty;


    // Настройки

    private bool _configHttpsRedirectionEnabled = ApiConfigurator.Settings.HttpsRedirection;
    public bool ConfigHttpsRedirectionEnabled
    {
        get => _configHttpsRedirectionEnabled;
        set
        {
            ApiConfigurator.Settings.HttpsRedirection = value;
            ApiConfigurator.SaveConfig();
            this.RaiseAndSetIfChanged(ref _configHttpsRedirectionEnabled, value);
        }
    }

    private bool _configHttpsEnabled = ApiConfigurator.Settings.EnableHttps;
    public bool ConfigHttpsEnabled
    {
        get => _configHttpsEnabled;
        set
        {
            ApiConfigurator.Settings.EnableHttps = value;
            ApiConfigurator.SaveConfig();
            this.RaiseAndSetIfChanged(ref _configHttpsEnabled, value);
        }
    }

    private string _configHttpsAddressValue = ApiConfigurator.Settings.HttpsAddress;
    public string ConfigHttpsAddressValue
    {
        get => _configHttpsAddressValue;
        set
        {
            ApiConfigurator.Settings.HttpsAddress = value;
            ApiConfigurator.SaveConfig();
            this.RaiseAndSetIfChanged(ref _configHttpsAddressValue, value);
        }
    }

    private string _configHttpAddressValue = ApiConfigurator.Settings.HttpAddress;
    public string ConfigHttpAddressValue
    {
        get => _configHttpAddressValue;
        set
        {
            ApiConfigurator.Settings.HttpAddress = value;
            ApiConfigurator.SaveConfig();
            this.RaiseAndSetIfChanged(ref _configHttpAddressValue, value);
        }
    }

    public List<int> MaxConcurrentAnalysesValues { get; } = Enumerable.Range(1, ApiConfig.MaxConcurrentAnalysesLimit).ToList();

    private int _configMaxConcurrentAnalyses = ApiConfigurator.Settings.MaxConcurrentAnalyses;
    public int ConfigMaxConcurrentAnalyses
    {
        get => _configMaxConcurrentAnalyses;
        set
        {
            if (IsApiLaunched || value < 1 || value > ApiConfig.MaxConcurrentAnalysesLimit || value == _configMaxConcurrentAnalyses)
                return;

            ApiConfigurator.Settings.MaxConcurrentAnalyses = value;
            ApiConfigurator.SaveConfig();
            this.RaiseAndSetIfChanged(ref _configMaxConcurrentAnalyses, value);
        }
    }

    // Логи API
    // private readonly StringBuilder _logsBuilder = new();
    private string _logs = string.Empty;

    public string Logs
    {
        get => _logs;
        set => this.RaiseAndSetIfChanged(ref _logs, value);
    }

    public void Push(string line)
    {
        // Ограничиваем сообщение на всякий случай
        if (line.Length > MaxChars)
            line = line[^MaxChars..];

        Interlocked.Add(ref _pendingCharsNum, line.Length + Environment.NewLine.Length);
        _pending.Enqueue(line);

        // При слишком большой очереди удаляем старые записи
        // (т.е. теряем старые ещё не отрисованные логи, если очередь отрисовки логов переполнена)
        while (Volatile.Read(ref _pendingCharsNum) > MaxChars && _pending.TryDequeue(out var discarded))
        {
            Interlocked.Add(ref _pendingCharsNum, -(discarded.Length + Environment.NewLine.Length));
            Interlocked.Increment(ref _droppedLinesNum);
        }
    }

    private void FlushPending()
    {
        if (_pending.IsEmpty)
            return;

        int dropped = Interlocked.Exchange(ref _droppedLinesNum, 0);
        if (dropped > 0)
            _logsSb.AppendLine($"[WARNING] Пропущено старых строк логов в очереди вывода: {dropped}");

        // Выводим пачками по 256 тыс. символов
        int chars = 0;
        while (chars < 256_000 && _pending.TryDequeue(out var line))
        {
            int length = line.Length + Environment.NewLine.Length;
            Interlocked.Add(ref _pendingCharsNum, -length);
            _logsSb.AppendLine(line);
            chars += length;
        }

        // Обрезка истории логов
        if (_logsSb.Length > MaxChars)
            _logsSb.Remove(0, _logsSb.Length - TrimToChars);

        Logs = _logsSb.ToString();
    }


    // Конструкторы и установка начальных значений

    // Установка стандартных значений
    private void CreateDefaults()
    {
        LaunchBtnLabel = L["ApiLauncherTab.LaunchBtn.Start"];
    }

    public ApiLauncherViewModel(MainWindowViewModel rootViewModel, InstancesListAccessor viewModelsList) : base(rootViewModel, viewModelsList)
    {
        CreateDefaults();

        _flushTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(FlushIntervalMs)
        };
        _flushTimer.Tick += (_, __) => FlushPending();
        _flushTimer.Start();
    }

    [Experimental]
    public ApiLauncherViewModel() : base()
    {
        CreateDefaults();

        _flushTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(FlushIntervalMs)
        };
        _flushTimer.Tick += (_, __) => FlushPending();
        _flushTimer.Start();
    }

    public Task LaunchApi()
    {
        if (_stopTask is { IsCompleted: false })
            return _stopTask;
        if (_launchTask is not null && (!_launchTask.IsCompleted || IsApiLaunched))
            return _launchTask;

        _stopTask = null;
        _launchTask = LaunchApiInner();
        return _launchTask;
    }

    private async Task LaunchApiInner()
    {
        _logsSb.Clear();
        Logs = string.Empty;
        _pending.Clear();
        _pendingCharsNum = 0;
        _droppedLinesNum = 0;

        try
        {
            _apiHost = await Task.Run(() => new ApiHost(Push));
            await _apiHost.StartAsync();
            IsApiLaunched = true;
        }
        catch (Exception ex)
        {
            Push($"[ERROR] Не удалось запустить API: {ex.Message}");
            try
            {
                if (_apiHost is not null)
                    await _apiHost.Stop();
            }
            catch { }

            _apiHost = null;
            IsApiLaunched = false;
        }
    }

    // Если окно закрыли во время остановки по кнопке, дожидаемся той же операции
    public Task StopApi() => _stopTask ??= StopApiInner();

    private async Task StopApiInner()
    {
        try
        {
            if (_launchTask is not null)
                await _launchTask;

            if (_apiHost is not null)
                await _apiHost.Stop();
        }
        finally
        {
            _apiHost = null;
            _launchTask = null;
            IsApiLaunched = false;
        }
    }

    public async Task Shutdown()
    {
        _flushTimer.Stop();
        await StopApi();
    }
}
