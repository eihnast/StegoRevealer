namespace StegoRevealer.Common.Entities.AppConfig;

public enum AppTheme
{
    System,
    Dark,
    Light
}

public class AppConfig
{
    private int _maxConcurrentAnalyses = 1;
    public int MaxConcurrentAnalyses
    {
        get => _maxConcurrentAnalyses;
        set => _maxConcurrentAnalyses = Math.Max(1, value);
    }

    public bool IsLoggingEnabled { get; set; } = true;
    public AppTheme Theme { get; set; } = AppTheme.System;
    public string Language { get; set; } = Constants.Languages.First().Key;
}
