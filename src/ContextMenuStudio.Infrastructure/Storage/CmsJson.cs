using System.Text.Json;
using System.Text.Json.Serialization;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Storage;

/// <summary>Central JSON options: camel case, enums as strings, readable backups.</summary>
public static class CmsJson
{
    public static readonly JsonSerializerOptions Default = Create(writeIndented: true);
    public static readonly JsonSerializerOptions Compact = Create(writeIndented: false);

    public static JsonSerializerOptions Create(bool writeIndented) => new()
    {
        WriteIndented = writeIndented,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase),
            new RegistryValueDataConverter(),
        },
    };

    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Default);

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Default);

    public static string SerializeCompact<T>(T value) => JsonSerializer.Serialize(value, Compact);
}
