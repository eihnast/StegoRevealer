using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.Logger;
using System.Text.Json.Serialization;

namespace StegoRevealer.StegoCore.AnalysisMethods.ChiSquareAnalysis;

/// <summary>
/// Результаты стегоанализа по методу Хи-квадрат
/// </summary>
public class ChiSquareResult : LoggedResult, ILoggedAnalysisResult
{
    /// <inheritdoc/>
    public LoggedResult AsLog()
    {
        return this;
    }


    /// <summary>
    /// Относительный объём сообщения
    /// </summary>
    [JsonIgnore]
    [Newtonsoft.Json.JsonIgnore]
    public double MessageRelativeVolume { get; set; } = double.NaN;

    public bool HasVolumeEstimate => MethodSuccessful && double.IsFinite(MessageRelativeVolume);

    /// <summary>Оценка для вывода. При недостатке данных возвращается null.</summary>
    [JsonPropertyName("messageRelativeVolume")]
    [Newtonsoft.Json.JsonProperty("MessageRelativeVolume")]
    public double? VolumeEstimate
    {
        get => HasVolumeEstimate ? MessageRelativeVolume : null;
        init => MessageRelativeVolume = value ?? double.NaN;
    }

    /// <summary>
    /// Относительные объёмы сообщения по каналам
    /// null при совместном расчёте каналов
    /// </summary>
    [JsonIgnore]
    [Newtonsoft.Json.JsonIgnore]
    public Dictionary<ImgChannel, double>? MessageRelativeVolumesByChannels { get; set; } = new();

    [JsonPropertyName("messageRelativeVolumesByChannels")]
    [Newtonsoft.Json.JsonProperty("MessageRelativeVolumesByChannels")]
    public Dictionary<ImgChannel, double?>? VolumeEstimatesByChannels
    {
        get => MessageRelativeVolumesByChannels?.ToDictionary(pair => pair.Key,
            pair => double.IsFinite(pair.Value) ? (double?)pair.Value : null);
        init => MessageRelativeVolumesByChannels = value?.ToDictionary(pair => pair.Key, pair => pair.Value ?? double.NaN);
    }

    /// <summary>
    /// Изображение (если визуализация включена)
    /// </summary>
    [JsonIgnore]
    [Newtonsoft.Json.JsonIgnore]
    public ImageHandler? Image { get; set; }
    
    /// <summary>
    /// Время, затраченное на анализ
    /// </summary>
    public long ElapsedTime { get; set; }


    public ChiSquareResult() { }
}
