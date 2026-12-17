using System.Collections.ObjectModel;
using System.Diagnostics;

namespace NarrativeWorkbench.ReferenceFormat;

public enum ReferenceContextState
{
    Ready,
    PartialContext,
    MissingReferenceLibrary,
    MissingRequiredCache,
    StaleCache,
    UnsupportedCacheVersion,
    CorruptCache,
    SourceUnavailable,
    Unknown,
}

public enum ReferenceRequirementStatus
{
    Valid,
    Missing,
    Stale,
    UnsupportedVersion,
    Corrupt,
    SourceMissing,
    PartialIndex,
    Duplicate,
    Unknown,
}

public enum ReferenceContextDiagnosticSeverity
{
    Information,
    Warning,
    Error,
}

public sealed record ReferenceContextDiagnostic(
    ReferenceContextDiagnosticSeverity Severity,
    string Message,
    string? SourceContext = null);

public sealed record GameReferenceProfile
{
    public GameReferenceProfile(
        string adapterIdentifier,
        string displayName,
        string? dataDirectory,
        string referenceLibraryPath,
        IEnumerable<string> baselinePlugins)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adapterIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceLibraryPath);
        AdapterIdentifier = adapterIdentifier.Trim();
        DisplayName = displayName.Trim();
        DataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
            ? null
            : Path.GetFullPath(dataDirectory);
        ReferenceLibraryPath = Path.GetFullPath(referenceLibraryPath);
        BaselinePlugins = Array.AsReadOnly(baselinePlugins
            .Select(Path.GetFileName)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray()!);
    }

    public string AdapterIdentifier { get; }
    public string DisplayName { get; }
    public string? DataDirectory { get; }
    public string ReferenceLibraryPath { get; }
    public IReadOnlyList<string> BaselinePlugins { get; }
}

public sealed record ReferenceRequirement(
    string SourcePluginName,
    string ExpectedCachePath,
    string? SourcePath,
    bool IsRequired,
    ReferenceRequirementStatus Status,
    int? FormatVersion,
    int IdentityCount,
    int ActorCount,
    string? Diagnostic)
{
    public bool CanResolveIdentities => Status is
        ReferenceRequirementStatus.Valid
        or ReferenceRequirementStatus.SourceMissing
        or ReferenceRequirementStatus.PartialIndex;
}

public sealed class PluginReferenceContext
{
    public PluginReferenceContext(
        GameReferenceProfile profile,
        string? sourcePluginName,
        IEnumerable<string> declaredMasters,
        IEnumerable<ReferenceRequirement> requirements,
        ReferenceContextState state,
        IEnumerable<ReferenceContextDiagnostic> diagnostics,
        TimeSpan loadTime)
    {
        Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        SourcePluginName = sourcePluginName;
        DeclaredMasters = Array.AsReadOnly(declaredMasters
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        Requirements = Array.AsReadOnly(requirements.ToArray());
        State = state;
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        LoadTime = loadTime;
    }

    public GameReferenceProfile Profile { get; }
    public string? SourcePluginName { get; }
    public IReadOnlyList<string> DeclaredMasters { get; }
    public IReadOnlyList<ReferenceRequirement> Requirements { get; }
    public ReferenceContextState State { get; }
    public IReadOnlyList<ReferenceContextDiagnostic> Diagnostics { get; }
    public TimeSpan LoadTime { get; }
    public long UsableIdentityCount => Requirements
        .Where(requirement => requirement.CanResolveIdentities)
        .Sum(requirement => (long)requirement.IdentityCount);
}

public sealed class ReferenceContextService
{
    private readonly IReferenceLibrary _library;

    public ReferenceContextService(IReferenceLibrary library)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
    }

    public async Task<PluginReferenceContext> EvaluateAsync(
        GameReferenceProfile profile,
        string? sourcePluginName,
        IEnumerable<string> declaredMasters,
        bool includeSelectedPlugin = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(declaredMasters);
        var stopwatch = Stopwatch.StartNew();
        var masters = declaredMasters
            .Select(Path.GetFileName)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray()!;
        var requested = masters.AsEnumerable();
        if (includeSelectedPlugin && !string.IsNullOrWhiteSpace(sourcePluginName))
        {
            requested = requested.Append(
                Path.GetFileName(sourcePluginName)!);
        }

        var requestedPlugins = requested
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var result = await _library.RefreshSelectedAsync(
            requestedPlugins,
            profile.DataDirectory,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        var entries = result.Entries
            .Where(entry => entry.SourcePluginName is not null)
            .ToDictionary(
                entry => entry.SourcePluginName!,
                StringComparer.OrdinalIgnoreCase);
        var requirements = requestedPlugins.Select(plugin =>
        {
            var required = masters.Contains(
                plugin,
                StringComparer.OrdinalIgnoreCase);
            var expectedCache = Path.Combine(
                profile.ReferenceLibraryPath,
                plugin + ".nwref");
            var sourcePath = profile.DataDirectory is null
                ? null
                : Path.Combine(profile.DataDirectory, plugin);
            if (!entries.TryGetValue(plugin, out var entry))
            {
                return new ReferenceRequirement(
                    plugin,
                    expectedCache,
                    sourcePath,
                    required,
                    ReferenceRequirementStatus.Missing,
                    null,
                    0,
                    0,
                    $"{plugin}.nwref is missing.");
            }

            if (!string.Equals(
                    entry.AdapterIdentifier,
                    profile.AdapterIdentifier,
                    StringComparison.Ordinal))
            {
                return new ReferenceRequirement(
                    plugin,
                    entry.CachePath,
                    sourcePath,
                    required,
                    ReferenceRequirementStatus.Corrupt,
                    entry.FormatVersion,
                    entry.IdentityCount,
                    entry.ActorRecordCount,
                    $"Cache adapter '{entry.AdapterIdentifier}' does not match profile '{profile.AdapterIdentifier}'.");
            }

            return new ReferenceRequirement(
                plugin,
                entry.CachePath,
                sourcePath,
                required,
                Map(entry),
                entry.FormatVersion,
                entry.IdentityCount,
                entry.ActorRecordCount,
                entry.Diagnostics.LastOrDefault()?.Message);
        }).ToArray();
        var diagnostics = requirements
            .Where(requirement => requirement.Status
                != ReferenceRequirementStatus.Valid)
            .Select(requirement => new ReferenceContextDiagnostic(
                requirement.CanResolveIdentities
                    ? ReferenceContextDiagnosticSeverity.Information
                    : requirement.IsRequired
                        ? ReferenceContextDiagnosticSeverity.Warning
                        : ReferenceContextDiagnosticSeverity.Information,
                DiagnosticMessage(requirement),
                requirement.ExpectedCachePath))
            .ToList();
        var state = OverallState(profile, sourcePluginName, requirements);
        if (state == ReferenceContextState.Ready)
        {
            diagnostics.Add(new ReferenceContextDiagnostic(
                ReferenceContextDiagnosticSeverity.Information,
                "All declared-master reference caches are present and valid.",
                sourcePluginName));
        }

        stopwatch.Stop();
        return new PluginReferenceContext(
            profile,
            sourcePluginName,
            masters,
            requirements,
            state,
            diagnostics,
            stopwatch.Elapsed);
    }

    private static ReferenceRequirementStatus Map(
        ReferenceLibraryEntry entry) => entry.Status switch
        {
            ReferenceLibraryCacheStatus.Valid when !entry.HasActorIndex =>
                ReferenceRequirementStatus.PartialIndex,
            ReferenceLibraryCacheStatus.Valid =>
                ReferenceRequirementStatus.Valid,
            ReferenceLibraryCacheStatus.SourceUnavailable =>
                entry.HasActorIndex
                    ? ReferenceRequirementStatus.SourceMissing
                    : ReferenceRequirementStatus.PartialIndex,
            ReferenceLibraryCacheStatus.SourceChanged =>
                ReferenceRequirementStatus.Stale,
            ReferenceLibraryCacheStatus.UnsupportedVersion =>
                ReferenceRequirementStatus.UnsupportedVersion,
            ReferenceLibraryCacheStatus.Corrupt =>
                ReferenceRequirementStatus.Corrupt,
            ReferenceLibraryCacheStatus.Duplicate =>
                ReferenceRequirementStatus.Duplicate,
            ReferenceLibraryCacheStatus.Incomplete =>
                ReferenceRequirementStatus.PartialIndex,
            _ => ReferenceRequirementStatus.Unknown,
        };

    private static ReferenceContextState OverallState(
        GameReferenceProfile profile,
        string? sourcePluginName,
        IReadOnlyList<ReferenceRequirement> requirements)
    {
        if (profile.DataDirectory is null
            || !Directory.Exists(profile.DataDirectory))
        {
            return ReferenceContextState.SourceUnavailable;
        }
        if (sourcePluginName is null && requirements.Count == 0)
        {
            return ReferenceContextState.PartialContext;
        }
        var required = requirements.Where(value => value.IsRequired).ToArray();
        if (required.Any(value => value.Status
            == ReferenceRequirementStatus.Corrupt))
        {
            return ReferenceContextState.CorruptCache;
        }
        if (required.Any(value => value.Status
            == ReferenceRequirementStatus.UnsupportedVersion))
        {
            return ReferenceContextState.UnsupportedCacheVersion;
        }
        if (required.Any(value => value.Status
            == ReferenceRequirementStatus.Stale))
        {
            return ReferenceContextState.StaleCache;
        }
        if (required.Any(value => value.Status
            == ReferenceRequirementStatus.Missing))
        {
            return ReferenceContextState.MissingRequiredCache;
        }
        if (required.Any(value => value.Status
            != ReferenceRequirementStatus.Valid))
        {
            return ReferenceContextState.PartialContext;
        }
        return ReferenceContextState.Ready;
    }

    private static string DiagnosticMessage(ReferenceRequirement value) =>
        value.Status switch
        {
            ReferenceRequirementStatus.Missing =>
                $"{value.SourcePluginName}.nwref is missing. Some external identities may remain unresolved until it is built.",
            ReferenceRequirementStatus.Stale =>
                $"{value.SourcePluginName}.nwref was built from a different source fingerprint. Rebuild recommended.",
            ReferenceRequirementStatus.UnsupportedVersion =>
                $"{value.SourcePluginName}.nwref uses an unsupported format version.",
            ReferenceRequirementStatus.Corrupt =>
                $"{value.SourcePluginName}.nwref is corrupt and was not used.",
            ReferenceRequirementStatus.SourceMissing =>
                $"The source for {value.SourcePluginName}.nwref is unavailable; cached identities remain usable for display.",
            ReferenceRequirementStatus.PartialIndex =>
                $"{value.SourcePluginName}.nwref provides legacy identity lookup but not every current index capability.",
            _ => value.Diagnostic
                ?? $"Reference status for {value.SourcePluginName} is unknown.",
        };
}
