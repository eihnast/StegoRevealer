namespace StegoRevelaer.API.Entities.ApiConfig;

public class ApiConfig
{
    public const int MaxConcurrentAnalysesLimit = 64;

    public static int DefaultMaxConcurrentAnalyses { get; } = Math.Min(32, Environment.ProcessorCount * 2);

    private int _maxConcurrentAnalyses = DefaultMaxConcurrentAnalyses;
    public int MaxConcurrentAnalyses
    {
        get => _maxConcurrentAnalyses;
        set => _maxConcurrentAnalyses = Math.Clamp(value, 1, MaxConcurrentAnalysesLimit);
    }

    public string HttpAddress { get; set; } = "http://localhost:11038";
    public bool EnableHttps { get; set; } = false;
    public string HttpsAddress { get; set; } = "https://localhost:11040";
    public bool HttpsRedirection { get; set; } = false;
}
