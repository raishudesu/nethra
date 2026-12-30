using System.Text.Json;
using System.Text.Json.Serialization;
using Nethra.Domain;

namespace Nethra.Api;

/// <summary>
/// Text that any device on the network can choose. It is cleaned while it is read, so one odd device cannot
/// make the whole request fail. The value is null when nothing usable is left.
/// </summary>
[JsonConverter(typeof(Converter))]
public record UntrustedText(string? Value)
{
    private class Converter : JsonConverter<UntrustedText>
    {
        public override UntrustedText Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
                throw new JsonException();

            try
            {
                return new UntrustedText(AdvertisedText.Clean(reader.GetString()));
            }
            catch (InvalidOperationException)
            {
                // The text is not valid Unicode.
                return new UntrustedText((string?)null);
            }
        }

        public override void Write(Utf8JsonWriter writer, UntrustedText value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Value);
    }
}
