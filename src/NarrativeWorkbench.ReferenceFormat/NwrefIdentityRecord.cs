using System.Text.Json.Serialization;

namespace NarrativeWorkbench.ReferenceFormat;

public sealed record NwrefIdentityRecord
{
    [JsonConstructor]
    public NwrefIdentityRecord(
        string sourceIdentity,
        string sourcePluginName,
        string recordType,
        string? editorId,
        string? displayName,
        NwrefLocalizationState localizationState,
        bool isDeleted)
    {
        SourceIdentity = sourceIdentity;
        SourcePluginName = sourcePluginName;
        RecordType = recordType;
        EditorId = editorId;
        DisplayName = displayName;
        LocalizationState = localizationState;
        IsDeleted = isDeleted;
    }

    public string SourceIdentity { get; }

    public string SourcePluginName { get; }

    public string RecordType { get; }

    public string? EditorId { get; }

    public string? DisplayName { get; }

    public NwrefLocalizationState LocalizationState { get; }

    public bool IsDeleted { get; }
}
