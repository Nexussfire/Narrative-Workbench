using System.Collections.ObjectModel;

namespace NarrativeWorkbench.ReferenceFormat;

public enum ReferenceLibraryCacheStatus
{
    Valid,
    SourceUnavailable,
    SourceChanged,
    Corrupt,
    UnsupportedVersion,
    Duplicate,
    Incomplete,
}

public enum ReferenceLibraryDiagnosticSeverity
{
    Information,
    Warning,
    Error,
}

public sealed record ReferenceLibraryDiagnostic(
    ReferenceLibraryDiagnosticSeverity Severity,
    string Message,
    string? SourceContext = null);

public sealed class ReferenceLibraryEntry
{
    internal ReferenceLibraryEntry(
        string cachePath,
        string? sourcePluginName,
        int identityCount,
        long cacheFileSize,
        ReferenceLibraryCacheStatus status,
        TimeSpan loadTime,
        long estimatedMemoryBytes,
        IEnumerable<ReferenceLibraryDiagnostic> diagnostics,
        NwrefDocument? document)
    {
        CachePath = cachePath;
        SourcePluginName = sourcePluginName;
        IdentityCount = identityCount;
        ActorRecordCount = document?.ActorRecords.Count ?? 0;
        CacheFileSize = cacheFileSize;
        Status = status;
        LoadTime = loadTime;
        EstimatedMemoryBytes = Math.Max(0, estimatedMemoryBytes);
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        Document = document;
    }

    public string CachePath { get; }

    public string? SourcePluginName { get; }

    public int IdentityCount { get; }

    public int ActorRecordCount { get; }

    public long CacheFileSize { get; }

    public ReferenceLibraryCacheStatus Status { get; }

    public TimeSpan LoadTime { get; }

    public long EstimatedMemoryBytes { get; }

    public IReadOnlyList<ReferenceLibraryDiagnostic> Diagnostics { get; }

    public bool CanResolveIdentities =>
        Status is ReferenceLibraryCacheStatus.Valid
            or ReferenceLibraryCacheStatus.SourceUnavailable;

    public bool HasActorIndex =>
        Document?.Header.FormatVersion >= NwrefFormatVersion.ActorIndex;

    public IReadOnlyList<NwrefActorRecord> ActorRecords =>
        Document?.ActorRecords ?? [];

    public IReadOnlyList<string> DeclaredMasters =>
        Document?.Header.DeclaredMasters ?? [];

    public int? FormatVersion => Document?.Header.FormatVersion;

    public string? AdapterIdentifier => Document?.Header.AdapterIdentifier;

    public string? SourceSha256 => Document?.Header.SourceSha256;

    internal NwrefDocument? Document { get; }

    internal ReferenceLibraryEntry WithStatus(
        ReferenceLibraryCacheStatus status,
        ReferenceLibraryDiagnostic diagnostic)
    {
        return new ReferenceLibraryEntry(
            CachePath,
            SourcePluginName,
            IdentityCount,
            CacheFileSize,
            status,
            LoadTime,
            EstimatedMemoryBytes,
            Diagnostics.Append(diagnostic),
            Document);
    }
}

public sealed class ReferenceLibraryLoadResult
{
    public ReferenceLibraryLoadResult(
        string libraryPath,
        IEnumerable<ReferenceLibraryEntry> entries,
        IEnumerable<ReferenceLibraryDiagnostic> diagnostics,
        TimeSpan loadTime)
    {
        LibraryPath = libraryPath;
        Entries = Array.AsReadOnly(entries.ToArray());
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        LoadTime = loadTime;
        TotalIdentityCount = Entries
            .Where(entry => entry.CanResolveIdentities)
            .Sum(entry => (long)entry.IdentityCount);
        EstimatedMemoryBytes = Entries.Sum(
            entry => entry.EstimatedMemoryBytes);
    }

    public string LibraryPath { get; }

    public IReadOnlyList<ReferenceLibraryEntry> Entries { get; }

    public IReadOnlyList<ReferenceLibraryDiagnostic> Diagnostics { get; }

    public TimeSpan LoadTime { get; }

    public long TotalIdentityCount { get; }

    public long EstimatedMemoryBytes { get; }
}

public sealed record ResolvedReferenceIdentity
{
    public ResolvedReferenceIdentity(
        NwrefIdentityRecord identity,
        NwrefIdentityRecord? actorBaseIdentity = null)
    {
        Identity = identity;
        ActorBaseIdentity = actorBaseIdentity;
        HumanReadableLabel = actorBaseIdentity?.DisplayName
            ?? actorBaseIdentity?.EditorId
            ?? identity.DisplayName
            ?? identity.EditorId
            ?? identity.SourceIdentity;
        var technicalName = identity.EditorId
            ?? identity.DisplayName
            ?? "[Unnamed]";
        TechnicalLabel =
            $"{identity.RecordType} / {technicalName} / {identity.SourceIdentity}";
        if (actorBaseIdentity is not null)
        {
            var actorBaseName = actorBaseIdentity.EditorId
                ?? actorBaseIdentity.DisplayName
                ?? "[Unnamed]";
            TechnicalLabel +=
                $" -> actor base {actorBaseIdentity.RecordType} / "
                + $"{actorBaseName} / {actorBaseIdentity.SourceIdentity}";
        }
    }

    public NwrefIdentityRecord Identity { get; }

    public NwrefIdentityRecord? ActorBaseIdentity { get; }

    public string HumanReadableLabel { get; }

    public string TechnicalLabel { get; }

    public string RawIdentity => Identity.SourceIdentity;
}
