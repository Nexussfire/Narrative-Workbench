using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.ReferenceBuilder;

public sealed record SkyrimActorMetadataSource(
    string SourceIdentity,
    string SourcePluginName,
    NwrefActorRecordKind Kind,
    string? EditorId = null,
    string? DisplayName = null,
    NwrefLocalizationState LocalizationState = NwrefLocalizationState.Absent,
    bool IsPlayer = false,
    bool IsUnique = false,
    NwrefActorSex Sex = NwrefActorSex.Unknown,
    bool? IsEssential = null,
    bool? IsProtected = null,
    string? RaceIdentity = null,
    string? VoiceTypeIdentity = null,
    string? TemplateActorIdentity = null,
    string? ActorBaseIdentity = null,
    bool? IsPersistent = null,
    bool IsDeleted = false);

public static class SkyrimActorMetadataMapper
{
    public static NwrefActorRecord Map(SkyrimActorMetadataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var uniqueness = source.Kind == NwrefActorRecordKind.ActorBase
            ? source.IsUnique
                ? NwrefActorUniquenessState.UniqueConfirmed
                : NwrefActorUniquenessState.NotUnique
            : NwrefActorUniquenessState.Unknown;
        return new NwrefActorRecord(
            source.SourceIdentity,
            source.SourcePluginName,
            source.Kind,
            source.EditorId,
            source.DisplayName,
            source.LocalizationState,
            source.IsPlayer,
            uniqueness,
            source.Sex,
            source.IsEssential,
            source.IsProtected,
            source.RaceIdentity,
            source.VoiceTypeIdentity,
            source.TemplateActorIdentity,
            source.ActorBaseIdentity,
            isPersistent: source.IsPersistent,
            isDeleted: source.IsDeleted);
    }
}
