using System.Text.Json;
using System.Text.Json.Serialization;

namespace StegoRevelaer.API.Entities.RequestData;

internal sealed class CkzhaCoefficientsJsonConverter : JsonConverter<(int, int)[]>
{
    private sealed record CoefficientPair(
        [property: JsonRequired, JsonPropertyName("item1")] int First,
        [property: JsonRequired, JsonPropertyName("item2")] int Second);

    public override (int, int)[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var pairs = JsonSerializer.Deserialize<CoefficientPair?[]>(ref reader, options)
            ?? throw new JsonException("Expected an array of coefficient pairs.");
        var result = new (int, int)[pairs.Length];

        for (int i = 0; i < pairs.Length; i++)
        {
            var pair = pairs[i] ?? throw new JsonException("A coefficient pair must be an object.");
            result[i] = (pair.First, pair.Second);
        }

        return result;
    }

    public override void Write(Utf8JsonWriter writer, (int, int)[] value, JsonSerializerOptions options)
    {
        var pairs = value.Select(pair => new CoefficientPair(pair.Item1, pair.Item2)).ToArray();
        JsonSerializer.Serialize(writer, pairs, options);
    }
}
