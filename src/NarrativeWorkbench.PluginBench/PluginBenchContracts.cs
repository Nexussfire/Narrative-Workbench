using System.Collections.ObjectModel;

namespace NarrativeWorkbench.PluginBench;

public static class PluginBenchManifestVersion
{
    public const int Current = 2;
    public const int OldestSupported = 1;
}

public enum PluginBenchPluginType
{
    Esp,
    Esl,
    Esm,
}

public enum PluginImportEligibility
{
    Eligible,
    ReferenceOnly,
    Unsupported,
    Uncertain,
}

public enum PluginBenchOriginalSourceStatus
{
    Unchanged,
    Changed,
    Missing,
    Unavailable,
}

public enum PluginBenchBaselineStatus
{
    Valid,
    ChangedExternally,
    Missing,
    Corrupt,
}

public enum PluginBenchAuthoringGateState
{
    Allowed,
    ImportRequired,
    ReferenceOnly,
    BaselineInvalid,
}

public sealed record PluginBenchProjectId
{
    public PluginBenchProjectId(string value)
    {
        if (!Guid.TryParse(value, out var parsed))
        {
            throw new ArgumentException(
                "PluginBench project IDs must be GUIDs.",
                nameof(value));
        }

        Value = parsed.ToString("D");
    }

    public string Value { get; }

    public static PluginBenchProjectId Create() =>
        new(Guid.NewGuid().ToString("D"));

    public override string ToString() => Value;
}

public sealed record PluginBenchFingerprint(
    long FileSize,
    DateTimeOffset LastModifiedUtc,
    string Sha256)
{
    public PluginBenchFingerprint Normalize()
    {
        if (FileSize < 0 || string.IsNullOrWhiteSpace(Sha256))
        {
            throw new ArgumentException("The file fingerprint is invalid.");
        }

        return this with
        {
            LastModifiedUtc = LastModifiedUtc.ToUniversalTime(),
            Sha256 = Sha256.ToUpperInvariant(),
        };
    }
}

public sealed record PluginBenchPluginMetadata
{
    public PluginBenchPluginMetadata(
        string adapterId,
        string pluginFilename,
        string modKey,
        PluginBenchPluginType pluginType,
        IEnumerable<string> headerFlags,
        bool isLight,
        bool isMaster,
        IEnumerable<string> declaredMasters,
        PluginBenchFingerprint fingerprint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adapterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginFilename);
        ArgumentException.ThrowIfNullOrWhiteSpace(modKey);
        ArgumentNullException.ThrowIfNull(headerFlags);
        ArgumentNullException.ThrowIfNull(declaredMasters);
        AdapterId = adapterId;
        PluginFilename = Path.GetFileName(pluginFilename);
        ModKey = modKey;
        PluginType = pluginType;
        HeaderFlags = Array.AsReadOnly(headerFlags
            .OrderBy(flag => flag, StringComparer.Ordinal)
            .ToArray());
        IsLight = isLight;
        IsMaster = isMaster;
        DeclaredMasters = Array.AsReadOnly(declaredMasters.ToArray());
        Fingerprint = fingerprint.Normalize();
    }

    public string AdapterId { get; }

    public string PluginFilename { get; }

    public string ModKey { get; }

    public PluginBenchPluginType PluginType { get; }

    public IReadOnlyList<string> HeaderFlags { get; }

    public bool IsLight { get; }

    public bool IsMaster { get; }

    public IReadOnlyList<string> DeclaredMasters { get; }

    public PluginBenchFingerprint Fingerprint { get; }
}

public sealed record PluginImportEligibilityResult(
    PluginImportEligibility Eligibility,
    string Reason)
{
    public bool IsImportable =>
        Eligibility == PluginImportEligibility.Eligible;
}

public interface IPluginImportPolicy
{
    PluginImportEligibilityResult Evaluate(
        PluginBenchPluginMetadata metadata);
}

public interface IPluginMetadataReader
{
    Task<PluginBenchPluginMetadata> ReadAsync(
        string pluginPath,
        CancellationToken cancellationToken = default);
}

public sealed record PluginBenchManifest
{
    public PluginBenchManifest(
        int formatVersion,
        PluginBenchProjectId projectId,
        string projectDisplayName,
        string adapterId,
        DateTimeOffset createdUtc,
        DateTimeOffset lastOpenedUtc,
        string originalPluginPath,
        string originalPluginFilename,
        string originalModKey,
        PluginBenchFingerprint originalFingerprint,
        string baselineRelativePath,
        PluginBenchFingerprint baselineFingerprint,
        PluginBenchPluginType pluginType,
        IReadOnlyList<string> headerFlags,
        bool isLight,
        bool isMaster,
        IReadOnlyList<string> declaredMasters,
        PluginImportEligibilityResult importEligibility,
        string draftsRelativePath,
        string outputRelativePath,
        PluginBenchPublishingIntent? publishingIntent = null)
    {
        FormatVersion = formatVersion;
        ProjectId = projectId
            ?? throw new ArgumentNullException(nameof(projectId));
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDisplayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(adapterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(originalPluginPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(originalPluginFilename);
        ArgumentException.ThrowIfNullOrWhiteSpace(originalModKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(baselineRelativePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(draftsRelativePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputRelativePath);
        ProjectDisplayName = projectDisplayName.Trim();
        AdapterId = adapterId;
        CreatedUtc = createdUtc.ToUniversalTime();
        LastOpenedUtc = lastOpenedUtc.ToUniversalTime();
        OriginalPluginPath = Path.GetFullPath(originalPluginPath);
        OriginalPluginFilename = Path.GetFileName(originalPluginFilename);
        OriginalModKey = originalModKey;
        OriginalFingerprint = originalFingerprint.Normalize();
        BaselineRelativePath = NormalizeRelative(baselineRelativePath);
        BaselineFingerprint = baselineFingerprint.Normalize();
        PluginType = pluginType;
        HeaderFlags = Array.AsReadOnly(headerFlags
            .OrderBy(flag => flag, StringComparer.Ordinal)
            .ToArray());
        IsLight = isLight;
        IsMaster = isMaster;
        DeclaredMasters = Array.AsReadOnly(declaredMasters.ToArray());
        ImportEligibility = importEligibility;
        DraftsRelativePath = NormalizeRelative(draftsRelativePath);
        OutputRelativePath = NormalizeRelative(outputRelativePath);
        PublishingIntent = publishingIntent
            ?? PluginBenchPublishingIntent.FromDeclaredMasters(DeclaredMasters);
    }

    public int FormatVersion { get; }

    public PluginBenchProjectId ProjectId { get; }

    public string ProjectDisplayName { get; }

    public string AdapterId { get; }

    public DateTimeOffset CreatedUtc { get; }

    public DateTimeOffset LastOpenedUtc { get; }

    public string OriginalPluginPath { get; }

    public string OriginalPluginFilename { get; }

    public string OriginalModKey { get; }

    public PluginBenchFingerprint OriginalFingerprint { get; }

    public string BaselineRelativePath { get; }

    public PluginBenchFingerprint BaselineFingerprint { get; }

    public PluginBenchPluginType PluginType { get; }

    public IReadOnlyList<string> HeaderFlags { get; }

    public bool IsLight { get; }

    public bool IsMaster { get; }

    public IReadOnlyList<string> DeclaredMasters { get; }

    public PluginImportEligibilityResult ImportEligibility { get; }

    public string DraftsRelativePath { get; }

    public string OutputRelativePath { get; }

    public PluginBenchPublishingIntent PublishingIntent { get; }

    public PluginBenchManifest UpgradeToCurrentVersion() =>
        new(
            PluginBenchManifestVersion.Current,
            ProjectId,
            ProjectDisplayName,
            AdapterId,
            CreatedUtc,
            LastOpenedUtc,
            OriginalPluginPath,
            OriginalPluginFilename,
            OriginalModKey,
            OriginalFingerprint,
            BaselineRelativePath,
            BaselineFingerprint,
            PluginType,
            HeaderFlags,
            IsLight,
            IsMaster,
            DeclaredMasters,
            ImportEligibility,
            DraftsRelativePath,
            OutputRelativePath,
            PublishingIntent);

    private static string NormalizeRelative(string value)
    {
        if (Path.IsPathRooted(value))
        {
            throw new ArgumentException(
                "PluginBench internal paths must be relative.");
        }

        return value.Replace('\\', '/');
    }
}

public sealed record PluginBenchProject(
    string ProjectDirectory,
    string ManifestPath,
    PluginBenchManifest Manifest,
    string BaselinePath,
    string DraftsDirectory,
    string OutputDirectory,
    PluginBenchOriginalSourceStatus OriginalSourceStatus,
    PluginBenchBaselineStatus BaselineStatus,
    PluginBenchFingerprint? CurrentOriginalFingerprint,
    PluginBenchFingerprint? CurrentBaselineFingerprint,
    string StatusMessage)
{
    public bool IsAuthoringAllowed =>
        BaselineStatus == PluginBenchBaselineStatus.Valid
        && Manifest.ImportEligibility.IsImportable;
}

public sealed record PluginBenchProjectLookupResult(
    PluginBenchProject? Project,
    IReadOnlyList<string> Diagnostics)
{
    public bool Found => Project is not null;
}

public sealed record PluginBenchImportRequest(
    string SourcePluginPath,
    string ProjectDisplayName,
    string GameFolderId);

public sealed record PluginBenchImportResult(
    PluginBenchProject Project,
    long BytesCopied);

public sealed record PluginBenchAuthoringGateResult(
    PluginBenchAuthoringGateState State,
    string Message)
{
    public bool IsAllowed =>
        State == PluginBenchAuthoringGateState.Allowed;
}

public sealed class PluginBenchException : IOException
{
    public PluginBenchException(string message)
        : base(message)
    {
    }

    public PluginBenchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
