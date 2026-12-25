using System.Text.Json;
using System.Text.Json.Serialization;

namespace Struct.BLL.Core;

[JsonConverter(typeof(PurposeJsonConverter))]
public enum Purpose { Gaming, Work, Office }

public static class Purposes
{
    /// <summary>What a user can ask for. Office only scores the office task of Work.</summary>
    public static readonly IReadOnlyList<Purpose> Offered = [Purpose.Gaming, Purpose.Work];
}

// JsonStringEnumConverter also accepts numbers and "Gaming, Work"; only an exact name may bind.
public sealed class PurposeJsonConverter : JsonConverter<Purpose>
{
    public override Purpose Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var name = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        foreach (var purpose in Purposes.Offered)
            if (string.Equals(purpose.ToString(), name, StringComparison.OrdinalIgnoreCase))
                return purpose;
        throw new JsonException($"Purpose must be one of: {string.Join(", ", Purposes.Offered)}.");
    }

    public override void Write(Utf8JsonWriter writer, Purpose value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
