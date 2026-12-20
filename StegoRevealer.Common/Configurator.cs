using System.Text.Json;
using StegoRevealer.Common.Entities.AppConfig;

namespace StegoRevealer.Common;

public class Configurator : IDisposable
{
    // Описание синглтона
    private static Configurator? _instance;
    private static readonly object _lock = new object();
    public static Configurator Instance
    {
        get
        {
            if (_instance is null)
            {
                lock (_lock)
                {
                    if (_instance is null)
                        _instance = new Configurator();
                }
            }
            return _instance;
        }
    }

    public static AppConfig Settings { get => Instance.AppConfig; }
    public static void SaveConfig() => Instance.SaveConfigToFile();

    // При ошибке инициализации конфигурации обращение к Settings из логгера повторно вызовет конструктор
    internal static bool IsLoggingEnabled => Monitor.IsEntered(_lock) 
        ? new AppConfig().IsLoggingEnabled 
        : Settings.IsLoggingEnabled;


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

        if (disposing)
        {
            SaveConfigToFile();
        }

        _isDisposed = true;
    }
    ~Configurator() => Dispose(false);


    private const string SettingsFileName = "StegoRevealerSettings.json";
    private readonly string SettingsPath = SettingsFileName;
    private readonly object _configFileLock = new object();

    public AppConfig AppConfig { get; private set; } = null!;

    private Configurator()
    {
        try
        {
            SettingsPath = Tools.GetConfigurationFilePath(SettingsFileName);

            if (File.Exists(SettingsPath))
            {
                var loadedAppConfig = LoadConfigFromFile();
                if (loadedAppConfig is not null)
                    AppConfig = loadedAppConfig;
                else
                    CreateAndSaveNewAppConfig();
            }
            else
            {
                CreateAndSaveNewAppConfig();
            }
        }
        catch (Exception ex)
        {
            CommonLogger.LogError($"Configuration initializing failed due to an error:\n" + ex.Message);
            AppConfig = new AppConfig();
            CommonLogger.LogInfo($"Created default AppConfig with no saving operation");
        }
    }

    private void CreateAndSaveNewAppConfig()
    {
        AppConfig = new AppConfig();
        SaveConfigToFile();
    }

    private AppConfig? LoadConfigFromFile()
    {
        try
        {
            string configJson = File.ReadAllText(SettingsPath);
            var appConfig = JsonSerializer.Deserialize<AppConfig>(configJson, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = null
            });

            return appConfig;
        }
        catch (Exception ex)
        {
            CommonLogger.LogError($"Loading AppConfig from '{SettingsPath}' failed due to an error:\n" + ex.Message);
        }

        return null;
    }

    private void SaveConfigToFile()
    {
        try
        {
            string configJson = JsonSerializer.Serialize(AppConfig, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = null
            });

            lock (_configFileLock)
            {
                string tempConfigPath = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";

                File.WriteAllText(tempConfigPath, configJson);
                File.Move(tempConfigPath, SettingsPath, overwrite: true);
            }
        }
        catch (Exception ex)
        {
            CommonLogger.LogError($"Saving actual AppConfig to '{SettingsPath}' failed due to an error:\n" + ex.Message);
        }
    }
}
