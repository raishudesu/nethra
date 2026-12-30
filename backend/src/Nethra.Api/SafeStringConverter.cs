using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nethra.Api;

/// <summary>Rejects NUL characters, which PostgreSQL cannot store, so they give a 400 and not a 500.</summary>
public class SafeStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException();

        var value = reader.GetString()!;
        return value.Contains('\0') ? throw new JsonException("NUL characters are not allowed.") : value;
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
