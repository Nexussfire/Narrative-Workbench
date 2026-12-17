using System.Text.Json;
using System.Text.Json.Serialization;

namespace NarrativeWorkbench.ReferenceFormat;

internal static class NwrefJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };
}
