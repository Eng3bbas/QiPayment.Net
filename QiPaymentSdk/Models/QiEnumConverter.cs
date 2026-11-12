using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>
/// Maps gateway strings to enum members via <see cref="JsonStringEnumMemberNameAttribute"/>.
/// Unrecognized values read as the enum's <c>Unknown</c> (0) member instead of failing deserialization.
/// </summary>
internal sealed class QiEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    private static readonly Dictionary<string, T> FromWire = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<T, string> ToWire = new();

    static QiEnumConverter()
    {
        foreach (var field in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var name = field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name;
            if (name is null) continue;
            var value = (T)field.GetValue(null)!;
            FromWire[name] = value;
            ToWire[value] = name;
        }
    }

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Expected a string for {typeof(T).Name}, got {reader.TokenType}.");

        return FromWire.TryGetValue(reader.GetString()!, out var value) ? value : default;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        if (!ToWire.TryGetValue(value, out var name))
            throw new JsonException($"{typeof(T).Name}.{value} can't be sent to the gateway.");

        writer.WriteStringValue(name);
    }
}
