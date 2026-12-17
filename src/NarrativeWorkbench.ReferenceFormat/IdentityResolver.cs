using System.Diagnostics.CodeAnalysis;

namespace NarrativeWorkbench.ReferenceFormat;

public interface IIdentityResolver
{
    bool HasPlugin(string sourcePluginName);

    bool TryResolve(
        string sourceIdentity,
        [NotNullWhen(true)] out ResolvedReferenceIdentity? identity);

    string ResolveDisplayLabel(string sourceIdentity);
}

public sealed class NwrefIdentityResolver : IDetailedIdentityResolver
{
    public static NwrefIdentityResolver Empty { get; } =
        new(Array.Empty<ReferenceLibraryEntry>());

    private readonly IReadOnlyDictionary<string, NwrefIdentityRecord>
        _identities;
    private readonly IReadOnlyDictionary<string, NwrefActorRecord> _actors;
    private readonly IReadOnlySet<string> _plugins;
    private readonly IReadOnlyDictionary<string, ReferenceLibraryEntry>
        _entriesByPlugin;

    public NwrefIdentityResolver(
        IEnumerable<ReferenceLibraryEntry> entries,
        IEnumerable<string>? includedPlugins = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var pluginFilter = includedPlugins?.ToHashSet(
            StringComparer.OrdinalIgnoreCase);
        var allEntries = entries.ToArray();
        _entriesByPlugin = allEntries
            .Where(entry => entry.SourcePluginName is not null)
            .GroupBy(
                entry => entry.SourcePluginName!,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First(),
                StringComparer.OrdinalIgnoreCase);
        var usableEntries = allEntries.Where(entry =>
            entry.CanResolveIdentities
            && entry.Document is not null
            && entry.SourcePluginName is not null
            && (pluginFilter is null
                || pluginFilter.Contains(entry.SourcePluginName)));
        var plugins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var identities = new Dictionary<string, NwrefIdentityRecord>(
            StringComparer.OrdinalIgnoreCase);
        var actors = new Dictionary<string, NwrefActorRecord>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var entry in usableEntries)
        {
            plugins.Add(entry.SourcePluginName!);
            foreach (var identity in entry.Document!.Identities)
            {
                identities.TryAdd(
                    identity.SourceIdentity,
                    identity);
            }
            foreach (var actor in entry.Document.ActorRecords)
            {
                actors.TryAdd(actor.SourceIdentity, actor);
            }
        }

        _plugins = plugins;
        _identities = identities;
        _actors = actors;
    }

    public bool HasPlugin(string sourcePluginName)
    {
        return !string.IsNullOrWhiteSpace(sourcePluginName)
            && _plugins.Contains(sourcePluginName);
    }

    public bool TryResolve(
        string sourceIdentity,
        [NotNullWhen(true)] out ResolvedReferenceIdentity? identity)
    {
        if (string.IsNullOrWhiteSpace(sourceIdentity))
        {
            identity = null;
            return false;
        }

        if (_identities.TryGetValue(sourceIdentity, out var record))
        {
            identity = ResolveRecord(record);
            return true;
        }

        identity = null;
        return false;
    }

    public IdentityResolutionResult Resolve(string? sourceIdentity)
    {
        if (SerializedSourceIdentity.IsAbsent(sourceIdentity))
        {
            return new IdentityResolutionResult(
                sourceIdentity,
                null,
                IdentityResolutionState.Absent,
                Diagnostic: "No source identity is present.");
        }
        if (!SerializedSourceIdentity.TryGetSourcePlugin(
                sourceIdentity,
                out var plugin))
        {
            return new IdentityResolutionResult(
                sourceIdentity,
                null,
                IdentityResolutionState.InvalidIdentity,
                Diagnostic:
                    $"'{sourceIdentity}' is not a valid serialized source identity.");
        }
        if (!_entriesByPlugin.TryGetValue(plugin, out var entry))
        {
            return new IdentityResolutionResult(
                sourceIdentity,
                plugin,
                IdentityResolutionState.MissingReferenceContext,
                Diagnostic:
                    $"No NWREF cache is loaded for '{plugin}'.");
        }
        if (!entry.CanResolveIdentities)
        {
            return new IdentityResolutionResult(
                sourceIdentity,
                plugin,
                IdentityResolutionState.MissingReferenceContext,
                CachePath: entry.CachePath,
                CacheStatus: entry.Status,
                Diagnostic:
                    $"The NWREF cache for '{plugin}' is {entry.Status} and cannot provide authoritative identity resolution.");
        }
        if (_identities.TryGetValue(sourceIdentity!, out var record))
        {
            return new IdentityResolutionResult(
                sourceIdentity,
                plugin,
                IdentityResolutionState.Resolved,
                ResolveRecord(record),
                entry.CachePath,
                entry.Status,
                $"Resolved through '{Path.GetFileName(entry.CachePath)}'.");
        }

        return new IdentityResolutionResult(
            sourceIdentity,
            plugin,
            IdentityResolutionState.UnresolvedIdentity,
            CachePath: entry.CachePath,
            CacheStatus: entry.Status,
            Diagnostic:
                $"Identity '{sourceIdentity}' was not found in the valid cache for '{plugin}'.");
    }

    public string ResolveDisplayLabel(string sourceIdentity)
    {
        return TryResolve(sourceIdentity, out var identity)
            ? identity.HumanReadableLabel
            : $"[Unresolved {sourceIdentity}]";
    }

    private ResolvedReferenceIdentity ResolveRecord(
        NwrefIdentityRecord record)
    {
        if (_actors.TryGetValue(record.SourceIdentity, out var actor)
            && actor.Kind == NwrefActorRecordKind.PlacedReference
            && actor.ActorBaseIdentity is { } actorBaseIdentity
            && _identities.TryGetValue(actorBaseIdentity, out var actorBase))
        {
            return new ResolvedReferenceIdentity(record, actorBase);
        }

        return new ResolvedReferenceIdentity(record);
    }
}
