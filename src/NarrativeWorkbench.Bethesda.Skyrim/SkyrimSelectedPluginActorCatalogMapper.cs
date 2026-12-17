using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Aspects;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal sealed record SkyrimSelectedPluginActorCatalog(
    IReadOnlyList<NwrefActorRecord> ActorRecords,
    IReadOnlyList<NwrefIdentityRecord> Identities);

internal static class SkyrimSelectedPluginActorCatalogMapper
{
    public static SkyrimSelectedPluginActorCatalog Map(
        ISkyrimModGetter source,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var actors = new List<NwrefActorRecord>();
        var identities = new List<NwrefIdentityRecord>();

        foreach (var record in source.EnumerateMajorRecords())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (record.FormKey.ModKey != source.ModKey
                || record is not INpcGetter and not IPlacedNpcGetter)
            {
                continue;
            }

            var identity = MapIdentity(record);
            identities.Add(identity);
            actors.Add(MapActor(record, identity));
        }

        return new SkyrimSelectedPluginActorCatalog(
            Array.AsReadOnly(actors
                .OrderBy(value => value.SourceIdentity, StringComparer.Ordinal)
                .ToArray()),
            Array.AsReadOnly(identities
                .OrderBy(value => value.SourceIdentity, StringComparer.Ordinal)
                .ToArray()));
    }

    private static NwrefIdentityRecord MapIdentity(IMajorRecordGetter record)
    {
        string? displayName = null;
        var localization = NwrefLocalizationState.Absent;
        if (record is INpcGetter npc)
        {
            var localized = SkyrimLocalizationMapper.Map(npc.Name);
            displayName = localized.Text;
            localization = localized.State switch
            {
                SkyrimLocalizationState.Resolved =>
                    NwrefLocalizationState.Resolved,
                SkyrimLocalizationState.Unresolved =>
                    NwrefLocalizationState.Unresolved,
                _ => NwrefLocalizationState.Absent,
            };
        }

        return new NwrefIdentityRecord(
            record.FormKey.ToString(),
            record.FormKey.ModKey.FileName.String,
            record is INpcGetter ? "Npc" : "PlacedNpc",
            record.EditorID,
            displayName,
            localization,
            record.IsDeleted);
    }

    private static NwrefActorRecord MapActor(
        IMajorRecordGetter record,
        NwrefIdentityRecord identity)
    {
        if (record is INpcGetter npc)
        {
            var flags = npc.Configuration.Flags;
            return new NwrefActorRecord(
                identity.SourceIdentity,
                identity.SourcePluginName,
                NwrefActorRecordKind.ActorBase,
                identity.EditorId,
                identity.DisplayName,
                identity.LocalizationState,
                IsPlayerBase(npc.FormKey),
                flags.HasFlag(NpcConfiguration.Flag.Unique)
                    ? NwrefActorUniquenessState.UniqueConfirmed
                    : NwrefActorUniquenessState.NotUnique,
                flags.HasFlag(NpcConfiguration.Flag.Female)
                    ? NwrefActorSex.Female
                    : NwrefActorSex.Male,
                flags.HasFlag(NpcConfiguration.Flag.Essential),
                flags.HasFlag(NpcConfiguration.Flag.Protected),
                npc.Race.FormKey.ToString(),
                npc.Voice.FormKeyNullable?.ToString(),
                npc.Template.FormKeyNullable?.ToString(),
                isDeleted: identity.IsDeleted);
        }

        var placed = (IPlacedNpcGetter)record;
        return new NwrefActorRecord(
            identity.SourceIdentity,
            identity.SourcePluginName,
            NwrefActorRecordKind.PlacedReference,
            identity.EditorId,
            identity.DisplayName,
            identity.LocalizationState,
            IsPlayerReference(placed.FormKey),
            actorBaseIdentity: placed.Base.FormKeyNullable?.ToString(),
            isPersistent: placed.MajorFlags.HasFlag(
                PlacedNpc.MajorFlag.Persistent),
            isDeleted: identity.IsDeleted);
    }

    private static bool IsPlayerBase(FormKey formKey) =>
        formKey.ID == 0x7
        && formKey.ModKey.FileName.String.Equals(
            "Skyrim.esm",
            StringComparison.OrdinalIgnoreCase);

    private static bool IsPlayerReference(FormKey formKey) =>
        formKey.ID == 0x14
        && formKey.ModKey.FileName.String.Equals(
            "Skyrim.esm",
            StringComparison.OrdinalIgnoreCase);
}
