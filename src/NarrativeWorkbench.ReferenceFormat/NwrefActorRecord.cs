using System.Text.Json.Serialization;

namespace NarrativeWorkbench.ReferenceFormat;

public enum NwrefActorRecordKind
{
    ActorBase,
    PlacedReference,
    Unresolved,
}

public enum NwrefActorSex
{
    Unknown,
    Male,
    Female,
}

public enum NwrefActorUniquenessState
{
    Unknown,
    NotUnique,
    UniqueConfirmed,
}

public sealed record NwrefActorRecord
{
    [JsonConstructor]
    public NwrefActorRecord(
        string sourceIdentity,
        string sourcePluginName,
        NwrefActorRecordKind kind,
        string? editorId = null,
        string? displayName = null,
        NwrefLocalizationState localizationState =
            NwrefLocalizationState.Absent,
        bool isPlayer = false,
        NwrefActorUniquenessState uniquenessState =
            NwrefActorUniquenessState.Unknown,
        NwrefActorSex sex = NwrefActorSex.Unknown,
        bool? isEssential = null,
        bool? isProtected = null,
        string? raceIdentity = null,
        string? voiceTypeIdentity = null,
        string? templateActorIdentity = null,
        string? actorBaseIdentity = null,
        string? cellIdentity = null,
        string? worldspaceIdentity = null,
        bool? isPersistent = null,
        bool isDeleted = false)
    {
        SourceIdentity = Require(sourceIdentity, nameof(sourceIdentity));
        SourcePluginName = Require(
            sourcePluginName,
            nameof(sourcePluginName));
        Kind = kind;
        EditorId = Clean(editorId);
        DisplayName = Clean(displayName);
        LocalizationState = localizationState;
        IsPlayer = isPlayer;
        UniquenessState = uniquenessState;
        Sex = sex;
        IsEssential = isEssential;
        IsProtected = isProtected;
        RaceIdentity = Clean(raceIdentity);
        VoiceTypeIdentity = Clean(voiceTypeIdentity);
        TemplateActorIdentity = Clean(templateActorIdentity);
        ActorBaseIdentity = Clean(actorBaseIdentity);
        CellIdentity = Clean(cellIdentity);
        WorldspaceIdentity = Clean(worldspaceIdentity);
        IsPersistent = isPersistent;
        IsDeleted = isDeleted;
    }

    public string SourceIdentity { get; }

    public string SourcePluginName { get; }

    public NwrefActorRecordKind Kind { get; }

    public string? EditorId { get; }

    public string? DisplayName { get; }

    public NwrefLocalizationState LocalizationState { get; }

    public bool IsPlayer { get; }

    public NwrefActorUniquenessState UniquenessState { get; }

    public NwrefActorSex Sex { get; }

    public bool? IsEssential { get; }

    public bool? IsProtected { get; }

    public string? RaceIdentity { get; }

    public string? VoiceTypeIdentity { get; }

    public string? TemplateActorIdentity { get; }

    public string? ActorBaseIdentity { get; }

    public string? CellIdentity { get; }

    public string? WorldspaceIdentity { get; }

    public bool? IsPersistent { get; }

    public bool IsDeleted { get; }

    private static string Require(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        return value.Trim();
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
