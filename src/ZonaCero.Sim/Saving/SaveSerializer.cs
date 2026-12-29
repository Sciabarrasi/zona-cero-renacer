using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ZonaCero.Sim.Saving;

public static class SaveSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase), new PackedDoublesConverter() },
    };

    /// <summary>Conversions from an old format to the next one. Key = format it starts from.</summary>
    private static readonly Dictionary<int, Action<JsonObject>> Migrations = [];

    public static string Serialize(SaveData data) => JsonSerializer.Serialize(data, Options);

    public static SaveData Deserialize(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root || (int?)root["format"] is not { } format)
                throw new SaveException("It is not a saved game.");
            if (format > SaveData.CurrentFormat)
                throw new SaveException($"It was saved by a newer version of the game (format {format}).");
            for (; format < SaveData.CurrentFormat; format++)
            {
                if (!Migrations.TryGetValue(format, out var migrate))
                    throw new SaveException($"Format {format} is no longer supported.");
                migrate(root);
                root["format"] = format + 1;
            }
            return root.Deserialize<SaveData>(Options) ?? throw new SaveException("It is empty.");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            throw new SaveException("The file is damaged.", e);
        }
    }

    /// <summary>Writes long lists of numbers as base64: smaller, faster and without losing a single bit.</summary>
    private sealed class PackedDoublesConverter : JsonConverter<double[]>
    {
        public override double[] Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var bytes = reader.GetBytesFromBase64();
            if (bytes.Length % sizeof(double) != 0) throw new JsonException("Truncated list of numbers.");
            return MemoryMarshal.Cast<byte, double>(bytes).ToArray();
        }

        public override void Write(Utf8JsonWriter writer, double[] value, JsonSerializerOptions options) =>
            writer.WriteBase64StringValue(MemoryMarshal.AsBytes<double>(value));
    }
}
