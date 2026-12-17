using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.ReferenceBuilder;

public sealed record SkyrimIdentitySource(
    string SourceIdentity,
    string SourcePluginName,
    string RecordType,
    string? EditorId,
    bool HasDisplayNameField,
    string? ResolvedDisplayName,
    bool IsDeleted);

public static class SkyrimIdentityMapper
{
    public static NwrefIdentityRecord Map(SkyrimIdentitySource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var displayName = Clean(source.ResolvedDisplayName);
        var localizationState = !source.HasDisplayNameField
            ? NwrefLocalizationState.Absent
            : displayName is null
                ? NwrefLocalizationState.Unresolved
                : NwrefLocalizationState.Resolved;

        return new NwrefIdentityRecord(
            source.SourceIdentity,
            source.SourcePluginName,
            source.RecordType,
            Clean(source.EditorId),
            displayName,
            localizationState,
            source.IsDeleted);
    }

    private static string? Clean(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
