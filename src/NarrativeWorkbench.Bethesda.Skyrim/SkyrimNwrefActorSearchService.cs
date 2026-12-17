using System.Diagnostics;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public interface ISkyrimActorCandidateProvider
{
    Task<SkyrimActorSearchLoadResult> LoadAsync(
        string referenceLibraryPath,
        string selectedPluginFilename,
        IEnumerable<string> declaredMasterFilenames,
        CancellationToken cancellationToken = default,
        IEnumerable<NwrefActorRecord>? selectedPluginActorRecords = null,
        IEnumerable<NwrefIdentityRecord>? selectedPluginActorIdentities = null);
}

public sealed class SkyrimNwrefActorSearchService
    : ISkyrimActorCandidateProvider
{
    private const string PlayerBaseIdentity = "000007:Skyrim.esm";
    private const string PlayerReferenceIdentity = "000014:Skyrim.esm";

    private readonly NwrefReader _reader;
    private readonly Dictionary<string, CachedDocument> _cache =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();

    public SkyrimNwrefActorSearchService(NwrefReader? reader = null)
    {
        _reader = reader ?? new NwrefReader();
    }

    public async Task<SkyrimActorSearchLoadResult> LoadAsync(
        string referenceLibraryPath,
        string selectedPluginFilename,
        IEnumerable<string> declaredMasterFilenames,
        CancellationToken cancellationToken = default,
        IEnumerable<NwrefActorRecord>? selectedPluginActorRecords = null,
        IEnumerable<NwrefIdentityRecord>? selectedPluginActorIdentities = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceLibraryPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(selectedPluginFilename);
        ArgumentNullException.ThrowIfNull(declaredMasterFilenames);
        cancellationToken.ThrowIfCancellationRequested();

        var stopwatch = Stopwatch.StartNew();
        var libraryPath = Path.GetFullPath(referenceLibraryPath);
        var selected = SafePluginFilename(selectedPluginFilename);
        var selectedActors = selectedPluginActorRecords?.ToArray();
        var selectedIdentities = selectedPluginActorIdentities?.ToArray();
        var requested = new List<(string Plugin, SkyrimActorSourceScope Scope)>();
        if (selectedActors is null)
        {
            requested.Add((selected, SkyrimActorSourceScope.SelectedPlugin));
        }
        requested.AddRange(declaredMasterFilenames
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(SafePluginFilename)
            .Where(value => !value.Equals(
                selected,
                StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(value => (
                value,
                SkyrimActorSourceScope.DeclaredMaster)));

        var diagnostics = new List<SkyrimActorSearchDiagnostic>();
        var loaded = new List<LoadedActorSource>();
        if (selectedActors is not null)
        {
            loaded.Add(new LoadedActorSource(
                selected,
                selectedIdentities ?? [],
                selectedActors,
                SkyrimActorSourceScope.SelectedPlugin));
            diagnostics.Add(new SkyrimActorSearchDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"Indexed {selectedActors.Length:N0} actor record(s) "
                    + $"directly from selected plugin '{selected}'."));
        }
        foreach (var request in requested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(
                libraryPath,
                request.Plugin + ".nwref");
            if (!File.Exists(path))
            {
                diagnostics.Add(new SkyrimActorSearchDiagnostic(
                    QuestReadDiagnosticSeverity.Information,
                    request.Scope == SkyrimActorSourceScope.SelectedPlugin
                        ? $"No NWREF actor cache was found for selected "
                            + $"plugin '{request.Plugin}'."
                        : $"Declared master '{request.Plugin}' has no NWREF "
                            + "actor cache. Build it with NWREF Builder to "
                            + "include its actors.",
                    path));
                continue;
            }

            try
            {
                var document = await ReadCachedAsync(
                    path,
                    cancellationToken).ConfigureAwait(false);
                if (!document.Header.SourcePluginFilename.Equals(
                        request.Plugin,
                        StringComparison.OrdinalIgnoreCase))
                {
                    diagnostics.Add(new SkyrimActorSearchDiagnostic(
                        QuestReadDiagnosticSeverity.Warning,
                        $"Cache '{Path.GetFileName(path)}' identifies source "
                            + $"plugin '{document.Header.SourcePluginFilename}' "
                            + "and was excluded from actor search.",
                        path));
                    continue;
                }
                if (document.Header.FormatVersion
                    < NwrefFormatVersion.ActorIndex)
                {
                    diagnostics.Add(new SkyrimActorSearchDiagnostic(
                        QuestReadDiagnosticSeverity.Warning,
                        $"'{request.Plugin}.nwref' is an identity-only "
                            + "version 1 cache. Rebuild it with NWREF Builder "
                            + "to add searchable actor metadata.",
                        path));
                }

                loaded.Add(new LoadedActorSource(
                    document.Header.SourcePluginFilename,
                    document.Identities,
                    document.ActorRecords,
                    request.Scope));
            }
            catch (NwrefUnsupportedVersionException exception)
            {
                diagnostics.Add(new SkyrimActorSearchDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    exception.Message,
                    path));
            }
            catch (NwrefValidationException exception)
            {
                diagnostics.Add(new SkyrimActorSearchDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    $"Actor cache validation failed: {exception.Message}",
                    path));
            }
            catch (NwrefReadException exception)
            {
                diagnostics.Add(new SkyrimActorSearchDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    exception.Message,
                    path));
            }
        }

        var index = BuildIndex(loaded, diagnostics);
        stopwatch.Stop();
        return new SkyrimActorSearchLoadResult(
            index,
            Array.AsReadOnly(diagnostics.ToArray()),
            Array.AsReadOnly(loaded
                .Select(value => value.PluginName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray()),
            stopwatch.Elapsed,
            EstimateMemory(index));
    }

    private async Task<NwrefDocument> ReadCachedAsync(
        string path,
        CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        lock (_sync)
        {
            if (_cache.TryGetValue(path, out var cached)
                && cached.FileSize == info.Length
                && cached.LastModifiedUtc == info.LastWriteTimeUtc)
            {
                return cached.Document;
            }
        }

        var document = await _reader.ReadAsync(path, cancellationToken)
            .ConfigureAwait(false);
        lock (_sync)
        {
            _cache[path] = new CachedDocument(
                info.Length,
                info.LastWriteTimeUtc,
                document);
        }
        return document;
    }

    private static SkyrimActorSearchIndex BuildIndex(
        IReadOnlyList<LoadedActorSource> sources,
        ICollection<SkyrimActorSearchDiagnostic> diagnostics)
    {
        var identities = sources
            .SelectMany(source => source.Identities)
            .GroupBy(
                identity => identity.SourceIdentity,
                StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.First(),
                StringComparer.Ordinal);
        var actorOwners = new Dictionary<
            string,
            (NwrefActorRecord Actor, SkyrimActorSourceScope Scope)>(
                StringComparer.Ordinal);
        foreach (var source in sources)
        {
            foreach (var actor in source.ActorRecords)
            {
                if (actorOwners.TryGetValue(actor.SourceIdentity, out _))
                {
                    diagnostics.Add(new SkyrimActorSearchDiagnostic(
                        QuestReadDiagnosticSeverity.Warning,
                        $"Actor identity '{actor.SourceIdentity}' occurs in "
                            + "more than one requested cache; the first scoped "
                            + "record was retained.",
                        actor.SourceIdentity));
                    continue;
                }
                actorOwners.Add(actor.SourceIdentity, (actor, source.Scope));
            }
        }

        var referencesByBase = actorOwners.Values
            .Where(value =>
                value.Actor.Kind == NwrefActorRecordKind.PlacedReference
                && value.Actor.ActorBaseIdentity is not null)
            .GroupBy(
                value => value.Actor.ActorBaseIdentity!,
                StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(value => value.Actor.SourceIdentity)
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);
        var records = new List<SkyrimActorSearchRecord>();
        foreach (var value in actorOwners.Values
            .Where(value => !value.Actor.IsPlayer)
            .OrderBy(value => value.Actor.SourceIdentity, StringComparer.Ordinal))
        {
            var actor = value.Actor;
            var placements = actor.Kind == NwrefActorRecordKind.ActorBase
                ? referencesByBase.GetValueOrDefault(
                    actor.SourceIdentity,
                    [])
                : Array.Empty<string>();
            var baseActor = actor.Kind == NwrefActorRecordKind.PlacedReference
                && actor.ActorBaseIdentity is { } baseId
                ? actorOwners.GetValueOrDefault(baseId).Actor
                : null;
            var display = actor.DisplayName
                ?? actor.EditorId
                ?? baseActor?.DisplayName
                ?? baseActor?.EditorId
                ?? actor.SourceIdentity;
            if (actor.Kind == NwrefActorRecordKind.PlacedReference
                && actor.DisplayName is null
                && actor.EditorId is null
                && baseActor is not null)
            {
                display += " reference";
            }
            records.Add(new SkyrimActorSearchRecord(
                actor,
                value.Scope,
                Representation(actor, value.Scope, placements.Length),
                display,
                ResolveLabel(actor.RaceIdentity, identities),
                ResolveLabel(actor.VoiceTypeIdentity, identities),
                placements));
        }

        records.Add(PlayerRecord(actorOwners, identities));
        AddTruthfulDiagnostics(records, diagnostics);
        return new SkyrimActorSearchIndex(records);
    }

    private static SkyrimActorSearchRecord PlayerRecord(
        IReadOnlyDictionary<
            string,
            (NwrefActorRecord Actor, SkyrimActorSourceScope Scope)> actors,
        IReadOnlyDictionary<string, NwrefIdentityRecord> identities)
    {
        var actual = actors.GetValueOrDefault(PlayerBaseIdentity).Actor;
        var source = new NwrefActorRecord(
            PlayerBaseIdentity,
            "Skyrim.esm",
            NwrefActorRecordKind.ActorBase,
            actual?.EditorId ?? "Player",
            actual?.DisplayName ?? "Player",
            actual?.LocalizationState ?? NwrefLocalizationState.Resolved,
            isPlayer: true,
            uniquenessState: NwrefActorUniquenessState.UniqueConfirmed,
            sex: actual?.Sex ?? NwrefActorSex.Unknown,
            isEssential: actual?.IsEssential,
            isProtected: actual?.IsProtected,
            raceIdentity: actual?.RaceIdentity,
            voiceTypeIdentity: actual?.VoiceTypeIdentity,
            templateActorIdentity: actual?.TemplateActorIdentity,
            isDeleted: false);
        return new SkyrimActorSearchRecord(
            source,
            SkyrimActorSourceScope.EngineCanonical,
            SkyrimActorRepresentation.Player,
            "Player",
            ResolveLabel(source.RaceIdentity, identities),
            ResolveLabel(source.VoiceTypeIdentity, identities),
            [PlayerReferenceIdentity]);
    }

    private static SkyrimActorRepresentation Representation(
        NwrefActorRecord actor,
        SkyrimActorSourceScope scope,
        int placedReferenceCount)
    {
        if (scope == SkyrimActorSourceScope.DeclaredMaster)
        {
            return SkyrimActorRepresentation.ExternalIdentity;
        }
        if (actor.IsDeleted
            || actor.Kind == NwrefActorRecordKind.Unresolved
            || (actor.Kind == NwrefActorRecordKind.PlacedReference
                && actor.ActorBaseIdentity is null))
        {
            return SkyrimActorRepresentation.Unresolved;
        }
        if (actor.Kind == NwrefActorRecordKind.PlacedReference)
        {
            return SkyrimActorRepresentation.PlacedReference;
        }
        if (actor.UniquenessState
            == NwrefActorUniquenessState.UniqueConfirmed)
        {
            return SkyrimActorRepresentation.UniqueActorConfirmed;
        }
        return placedReferenceCount == 0
            ? SkyrimActorRepresentation.BaseOnly
            : SkyrimActorRepresentation.Unknown;
    }

    private static string? ResolveLabel(
        string? identity,
        IReadOnlyDictionary<string, NwrefIdentityRecord> identities) =>
        identity is not null
        && identities.TryGetValue(identity, out var record)
            ? record.DisplayName ?? record.EditorId ?? identity
            : identity;

    private static void AddTruthfulDiagnostics(
        IEnumerable<SkyrimActorSearchRecord> records,
        ICollection<SkyrimActorSearchDiagnostic> diagnostics)
    {
        var recordArray = records.ToArray();
        var multiple = recordArray.Count(record =>
            record.RequiresReferenceChoice);
        if (multiple > 0)
        {
            diagnostics.Add(new SkyrimActorSearchDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"{multiple:N0} actor base(s) have multiple confirmed "
                    + "placed references. No primary reference was selected."));
        }
        var unresolved = recordArray.Count(record =>
            record.Representation == SkyrimActorRepresentation.Unresolved);
        if (unresolved > 0)
        {
            diagnostics.Add(new SkyrimActorSearchDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"{unresolved:N0} actor-like record(s) retain unresolved "
                    + "base or source identity information."));
        }
        var baseOnly = recordArray.Count(record =>
            record.Representation == SkyrimActorRepresentation.BaseOnly);
        if (baseOnly > 0)
        {
            diagnostics.Add(new SkyrimActorSearchDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"{baseOnly:N0} actor base(s) have no confirmed placed "
                    + "reference in the available caches. This is a valid "
                    + "base-only state."));
        }
        var external = recordArray.Count(record =>
            record.SourceScope == SkyrimActorSourceScope.DeclaredMaster);
        if (external > 0)
        {
            diagnostics.Add(new SkyrimActorSearchDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"{external:N0} actor record(s) came from declared-master "
                    + "caches and are labeled as external identities."));
        }
        var unresolvedMetadata = recordArray.Count(record =>
            record.RecordKind == NwrefActorRecordKind.ActorBase
            && (record.RaceIdentity is not null
                    && record.RaceDisplayName == record.RaceIdentity
                || record.VoiceTypeIdentity is not null
                    && record.VoiceTypeDisplayName
                        == record.VoiceTypeIdentity));
        if (unresolvedMetadata > 0)
        {
            diagnostics.Add(new SkyrimActorSearchDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"{unresolvedMetadata:N0} actor base(s) retain raw race or "
                    + "voice-type identities because no display identity "
                    + "was available."));
        }
    }

    private static long EstimateMemory(SkyrimActorSearchIndex index) =>
        index.Records.Sum(record =>
            256L
            + (record.SourceIdentity.Length
                + record.DisplayName.Length
                + (record.EditorId?.Length ?? 0)
                + (record.RaceDisplayName?.Length ?? 0)
                + (record.VoiceTypeDisplayName?.Length ?? 0)) * 2L
            + record.PlacedReferenceIdentities.Sum(value =>
                24L + value.Length * 2L));

    private static string SafePluginFilename(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var trimmed = value.Trim();
        if (!Path.GetFileName(trimmed).Equals(
                trimmed,
                StringComparison.Ordinal)
            || Path.IsPathRooted(trimmed))
        {
            throw new ArgumentException(
                "Actor-search plugin names must be filenames without paths.",
                nameof(value));
        }
        return trimmed;
    }

    private sealed record CachedDocument(
        long FileSize,
        DateTime LastModifiedUtc,
        NwrefDocument Document);

    private sealed record LoadedActorSource(
        string PluginName,
        IReadOnlyList<NwrefIdentityRecord> Identities,
        IReadOnlyList<NwrefActorRecord> ActorRecords,
        SkyrimActorSourceScope Scope);
}
