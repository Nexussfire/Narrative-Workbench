using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace NarrativeWorkbench.ReferenceFormat;

public sealed class NwrefHeader
{
    [JsonConstructor]
    public NwrefHeader(
        int formatVersion,
        string adapterIdentifier,
        string sourcePluginFilename,
        string? sourcePluginModKey,
        long sourceFileSize,
        DateTimeOffset sourceLastModifiedUtc,
        string sourceSha256,
        DateTimeOffset cacheCreatedUtc,
        int totalIdentityRecordCount,
        IReadOnlyDictionary<string, int> recordCountsByType,
        int totalActorRecordCount = 0,
        IReadOnlyDictionary<string, int>? actorCountsByKind = null,
        IReadOnlyList<string>? declaredMasters = null)
    {
        FormatVersion = formatVersion;
        AdapterIdentifier = adapterIdentifier;
        SourcePluginFilename = sourcePluginFilename;
        SourcePluginModKey = sourcePluginModKey;
        SourceFileSize = sourceFileSize;
        SourceLastModifiedUtc = sourceLastModifiedUtc;
        SourceSha256 = sourceSha256;
        CacheCreatedUtc = cacheCreatedUtc;
        TotalIdentityRecordCount = totalIdentityRecordCount;
        RecordCountsByType = new ReadOnlyDictionary<string, int>(
            new SortedDictionary<string, int>(
                (recordCountsByType ?? throw new ArgumentNullException(
                    nameof(recordCountsByType))).ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value,
                        StringComparer.Ordinal),
                StringComparer.Ordinal));
        TotalActorRecordCount = totalActorRecordCount;
        ActorCountsByKind = new ReadOnlyDictionary<string, int>(
            new SortedDictionary<string, int>(
                (actorCountsByKind ?? new Dictionary<string, int>())
                    .ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value,
                        StringComparer.Ordinal),
                StringComparer.Ordinal));
        DeclaredMasters = Array.AsReadOnly(
            (declaredMasters ?? [])
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .ToArray());
    }

    public int FormatVersion { get; }

    public string AdapterIdentifier { get; }

    public string SourcePluginFilename { get; }

    public string? SourcePluginModKey { get; }

    public long SourceFileSize { get; }

    public DateTimeOffset SourceLastModifiedUtc { get; }

    public string SourceSha256 { get; }

    public DateTimeOffset CacheCreatedUtc { get; }

    public int TotalIdentityRecordCount { get; }

    public IReadOnlyDictionary<string, int> RecordCountsByType { get; }

    public int TotalActorRecordCount { get; }

    public IReadOnlyDictionary<string, int> ActorCountsByKind { get; }

    public IReadOnlyList<string> DeclaredMasters { get; }
}
