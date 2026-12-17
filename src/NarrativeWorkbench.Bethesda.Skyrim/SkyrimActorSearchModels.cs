using System.Collections.ObjectModel;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum SkyrimActorRepresentation
{
    Player,
    BaseOnly,
    PlacedReference,
    UniqueActorConfirmed,
    ExternalIdentity,
    Unresolved,
    Unknown,
}

public enum SkyrimActorSourceScope
{
    SelectedPlugin,
    DeclaredMaster,
    EngineCanonical,
}

public enum SkyrimActorSelectionKind
{
    ActorBaseIdentity,
    PlacedReferenceIdentity,
    PlayerIdentity,
    UnresolvedIdentity,
}

public sealed record SkyrimActorSearchDiagnostic(
    QuestReadDiagnosticSeverity Severity,
    string Message,
    string? SourceContext = null);

public sealed record SkyrimActorSearchQuery(
    string? SearchText = null,
    string? SourcePlugin = null,
    SkyrimActorRepresentation? Representation = null,
    NwrefActorRecordKind? RecordKind = null,
    bool UniqueOnly = false,
    string? VoiceType = null,
    string? Race = null,
    bool? HasPlacedReference = null,
    bool IncludePlayer = true);

public sealed class SkyrimActorSearchRecord
{
    internal SkyrimActorSearchRecord(
        NwrefActorRecord source,
        SkyrimActorSourceScope sourceScope,
        SkyrimActorRepresentation representation,
        string displayName,
        string? raceDisplayName,
        string? voiceTypeDisplayName,
        IEnumerable<string> placedReferenceIdentities)
    {
        Source = source;
        SourceScope = sourceScope;
        Representation = representation;
        DisplayName = displayName;
        RaceDisplayName = raceDisplayName;
        VoiceTypeDisplayName = voiceTypeDisplayName;
        PlacedReferenceIdentities = Array.AsReadOnly(
            placedReferenceIdentities
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray());
    }

    public NwrefActorRecord Source { get; }

    public string SourceIdentity => Source.SourceIdentity;

    public string SourcePlugin => Source.SourcePluginName;

    public string? EditorId => Source.EditorId;

    public string DisplayName { get; }

    public NwrefActorRecordKind RecordKind => Source.Kind;

    public SkyrimActorSourceScope SourceScope { get; }

    public SkyrimActorRepresentation Representation { get; }

    public NwrefActorUniquenessState UniquenessState =>
        Source.UniquenessState;

    public string? ActorBaseIdentity => Source.Kind switch
    {
        NwrefActorRecordKind.ActorBase => Source.SourceIdentity,
        NwrefActorRecordKind.PlacedReference => Source.ActorBaseIdentity,
        _ => null,
    };

    public string? RaceIdentity => Source.RaceIdentity;

    public string? RaceDisplayName { get; }

    public string? VoiceTypeIdentity => Source.VoiceTypeIdentity;

    public string? VoiceTypeDisplayName { get; }

    public IReadOnlyList<string> PlacedReferenceIdentities { get; }

    public int PlacedReferenceCount => PlacedReferenceIdentities.Count;

    public bool CanBindAsActorIdentity =>
        !Source.IsDeleted
        && (Source.Kind == NwrefActorRecordKind.ActorBase
            || Source.IsPlayer);

    public bool CanBindAsPlacedReference =>
        !Source.IsDeleted
        && Source.Kind == NwrefActorRecordKind.PlacedReference
        && Source.ActorBaseIdentity is not null;

    public bool IsPlayer => Source.IsPlayer;

    public bool IsUniqueConfirmed =>
        Source.UniquenessState
            == NwrefActorUniquenessState.UniqueConfirmed;

    public bool HasConfirmedPlacedReference =>
        PlacedReferenceCount > 0
        || (Source.Kind == NwrefActorRecordKind.PlacedReference
            && Source.ActorBaseIdentity is not null);

    public bool RequiresReferenceChoice =>
        Source.Kind == NwrefActorRecordKind.ActorBase
        && PlacedReferenceCount > 1;

    public SkyrimActorSearchSelection ToSelection()
    {
        var kind = IsPlayer
            ? SkyrimActorSelectionKind.PlayerIdentity
            : Source.Kind switch
            {
                NwrefActorRecordKind.ActorBase =>
                    SkyrimActorSelectionKind.ActorBaseIdentity,
                NwrefActorRecordKind.PlacedReference
                    when Source.ActorBaseIdentity is not null =>
                    SkyrimActorSelectionKind.PlacedReferenceIdentity,
                _ => SkyrimActorSelectionKind.UnresolvedIdentity,
            };
        return new SkyrimActorSearchSelection(
            kind,
            SourceIdentity,
            ActorBaseIdentity,
            SourcePlugin,
            DisplayName,
            Representation,
            SourceScope);
    }
}

public sealed record SkyrimActorSearchSelection(
    SkyrimActorSelectionKind Kind,
    string SelectedIdentity,
    string? ActorBaseIdentity,
    string SourcePlugin,
    string DisplayName,
    SkyrimActorRepresentation Representation,
    SkyrimActorSourceScope SourceScope);

public sealed class SkyrimActorSearchIndex
{
    private readonly IReadOnlyList<SkyrimActorSearchRecord> _records;

    internal SkyrimActorSearchIndex(
        IEnumerable<SkyrimActorSearchRecord> records)
    {
        _records = Array.AsReadOnly(records.ToArray());
    }

    public IReadOnlyList<SkyrimActorSearchRecord> Records => _records;

    public IReadOnlyList<SkyrimActorSearchRecord> Search(
        SkyrimActorSearchQuery? query = null)
    {
        query ??= new SkyrimActorSearchQuery();
        var search = Clean(query.SearchText);
        return Array.AsReadOnly(_records
            .Where(record => query.IncludePlayer || !record.IsPlayer)
            .Where(record => query.SourcePlugin is null
                || record.SourcePlugin.Equals(
                    query.SourcePlugin,
                    StringComparison.OrdinalIgnoreCase))
            .Where(record => query.Representation is null
                || record.Representation == query.Representation)
            .Where(record => query.RecordKind is null
                || record.RecordKind == query.RecordKind)
            .Where(record => !query.UniqueOnly
                || record.IsUniqueConfirmed)
            .Where(record => query.HasPlacedReference is null
                || record.HasConfirmedPlacedReference
                    == query.HasPlacedReference)
            .Where(record => MatchesFilter(
                query.Race,
                record.RaceIdentity,
                record.RaceDisplayName))
            .Where(record => MatchesFilter(
                query.VoiceType,
                record.VoiceTypeIdentity,
                record.VoiceTypeDisplayName))
            .Select(record => new
            {
                Record = record,
                Match = MatchRank(record, search),
            })
            .Where(value => search is null || value.Match < 10)
            .OrderBy(value => value.Match)
            .ThenBy(value => ScopeRank(value.Record.SourceScope))
            .ThenBy(
                value => value.Record.DisplayName,
                StringComparer.OrdinalIgnoreCase)
            .ThenBy(
                value => value.Record.EditorId,
                StringComparer.OrdinalIgnoreCase)
            .ThenBy(
                value => value.Record.SourceIdentity,
                StringComparer.Ordinal)
            .Select(value => value.Record)
            .ToArray());
    }

    private static int MatchRank(
        SkyrimActorSearchRecord record,
        string? search)
    {
        if (search is null)
        {
            return 0;
        }
        if (EqualsText(record.DisplayName, search))
        {
            return 0;
        }
        if (EqualsText(record.EditorId, search))
        {
            return 1;
        }
        if (EqualsText(record.SourceIdentity, search))
        {
            return 2;
        }
        if (StartsWith(record.DisplayName, search)
            || StartsWith(record.EditorId, search))
        {
            return 3;
        }
        return SearchFields(record).Any(value => Contains(value, search))
            ? 4
            : 10;
    }

    private static IEnumerable<string?> SearchFields(
        SkyrimActorSearchRecord record)
    {
        yield return record.DisplayName;
        yield return record.EditorId;
        yield return record.SourceIdentity;
        yield return record.SourcePlugin;
        yield return record.RaceDisplayName;
        yield return record.RaceIdentity;
        yield return record.VoiceTypeDisplayName;
        yield return record.VoiceTypeIdentity;
    }

    private static bool MatchesFilter(
        string? filter,
        string? identity,
        string? label)
    {
        var cleaned = Clean(filter);
        return cleaned is null
            || Contains(identity, cleaned)
            || Contains(label, cleaned);
    }

    private static int ScopeRank(SkyrimActorSourceScope scope) => scope switch
    {
        SkyrimActorSourceScope.SelectedPlugin => 0,
        SkyrimActorSourceScope.DeclaredMaster => 1,
        SkyrimActorSourceScope.EngineCanonical => 2,
        _ => 3,
    };

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool EqualsText(string? value, string search) =>
        value?.Equals(search, StringComparison.OrdinalIgnoreCase) == true;

    private static bool StartsWith(string? value, string search) =>
        value?.StartsWith(search, StringComparison.OrdinalIgnoreCase) == true;

    private static bool Contains(string? value, string search) =>
        value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
}

public sealed record SkyrimActorSearchLoadResult(
    SkyrimActorSearchIndex Index,
    IReadOnlyList<SkyrimActorSearchDiagnostic> Diagnostics,
    IReadOnlyList<string> LoadedPlugins,
    TimeSpan LoadTime,
    long EstimatedMemoryBytes);
