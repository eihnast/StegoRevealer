using System.Text.Json;
using System.Text.Json.Serialization;

namespace StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;

internal sealed class KzhaIntervalJsonConverter : JsonConverter<(int Left, int Right)>
{
    private sealed record IntervalBounds(
        [property: JsonRequired, JsonPropertyName("leftInd")] int Left,
        [property: JsonRequired, JsonPropertyName("rightInd")] int Right);

    public override (int Left, int Right) Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var bounds = JsonSerializer.Deserialize<IntervalBounds>(ref reader, options)
            ?? throw new JsonException("Expected an object containing interval bounds.");
        return (bounds.Left, bounds.Right);
    }

    public override void Write(Utf8JsonWriter writer, (int Left, int Right) value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, new IntervalBounds(value.Left, value.Right), options);
    }
}
