using System.Text.Json;
using System.Text.Json.Serialization;
using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Infrastructure.Storage;

/// <summary>
/// Serializes RegistryValueData with type-faithful Data. A plain object round trip
/// would turn values into JsonElement instances and corrupt backup/restore.
/// </summary>
public sealed class RegistryValueDataConverter : JsonConverter<RegistryValueData>
{
    private const string NameKey = "name";
    private const string KindKey = "kind";
    private const string StrKey = "string";
    private const string IntKey = "int";
    private const string LongKey = "long";
    private const string Base64Key = "base64";
    private const string MultiKey = "multi";

    public override RegistryValueData? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("RegistryValueData must be an object.");
        }

        string name = string.Empty;
        var kind = RegistryValueKindKind.String;
        string? str = null;
        int intData = 0;
        long longData = 0;
        string? base64 = null;
        string[]? multi = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                object data = kind switch
                {
                    RegistryValueKindKind.DWord => intData,
                    RegistryValueKindKind.QWord => longData,
                    RegistryValueKindKind.Binary => base64 is null ? Array.Empty<byte>() : Convert.FromBase64String(base64),
                    RegistryValueKindKind.MultiString => multi ?? Array.Empty<string>(),
                    RegistryValueKindKind.None => string.Empty,
                    _ => str ?? string.Empty,
                };

                return new RegistryValueData { Name = name, Kind = kind, Data = data };
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                continue;
            }

            var prop = reader.GetString();
            reader.Read();
            switch (prop)
            {
                case NameKey:
                    name = reader.GetString() ?? string.Empty;
                    break;
                case KindKey:
                    kind = JsonSerializer.Deserialize<RegistryValueKindKind>(ref reader, options);
                    break;
                case StrKey:
                    str = reader.GetString();
                    break;
                case IntKey:
                    intData = reader.GetInt32();
                    break;
                case LongKey:
                    longData = reader.GetInt64();
                    break;
                case Base64Key:
                    base64 = reader.GetString();
                    break;
                case MultiKey:
                    multi = JsonSerializer.Deserialize<string[]>(ref reader, options);
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        throw new JsonException("RegistryValueData object not terminated.");
    }

    public override void Write(Utf8JsonWriter writer, RegistryValueData value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString(NameKey, value.Name);
        writer.WritePropertyName(options.PropertyNamingPolicy?.ConvertName(KindKey) ?? KindKey);
        JsonSerializer.Serialize(writer, value.Kind, options);

        switch (value.Kind)
        {
            case RegistryValueKindKind.DWord:
                writer.WriteNumber(IntKey, value.AsInt32());
                break;
            case RegistryValueKindKind.QWord:
                writer.WriteNumber(LongKey, value.Data is long l ? l : (long)value.AsInt32());
                break;
            case RegistryValueKindKind.Binary:
                var bytes = value.Data as byte[] ?? Array.Empty<byte>();
                writer.WriteString(Base64Key, Convert.ToBase64String(bytes));
                break;
            case RegistryValueKindKind.MultiString:
                writer.WritePropertyName(MultiKey);
                JsonSerializer.Serialize(writer, value.Data as string[] ?? Array.Empty<string>(), options);
                break;
            case RegistryValueKindKind.None:
                writer.WriteString(StrKey, string.Empty);
                break;
            default:
                writer.WriteString(StrKey, value.AsString() ?? string.Empty);
                break;
        }

        writer.WriteEndObject();
    }
}
