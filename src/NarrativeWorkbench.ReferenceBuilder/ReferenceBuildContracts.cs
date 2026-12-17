using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.ReferenceBuilder;

public sealed record ReferenceBuildRequest(
    string SourcePluginPath,
    string OutputPath);

public sealed record ReferenceBuildProgress(
    string Phase,
    int RecordsScanned,
    int IdentitiesWritten,
    string? CurrentRecordType = null,
    int ActorBaseCount = 0,
    int PlacedReferenceCount = 0);

public sealed record ReferenceIdentityScanResult(
    string SourceModKey,
    IReadOnlyList<NwrefIdentityRecord> Identities,
    IReadOnlyList<NwrefActorRecord> ActorRecords,
    IReadOnlyList<string> DeclaredMasters,
    IReadOnlyList<string> Omissions);

public sealed record ReferenceBuildResult(
    string SourcePluginPath,
    string OutputPath,
    long SourceFileSize,
    long OutputFileSize,
    int IdentityCount,
    int ActorBaseCount,
    int PlacedReferenceCount,
    int UniqueActorCount,
    int LinkedReferenceCount,
    int UnresolvedActorLikeCount,
    TimeSpan Elapsed,
    double CompressionRatio,
    IReadOnlyList<string> Diagnostics);

public interface IReferenceIdentityScanner
{
    Task<ReferenceIdentityScanResult> ScanAsync(
        string sourcePluginPath,
        IProgress<ReferenceBuildProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
