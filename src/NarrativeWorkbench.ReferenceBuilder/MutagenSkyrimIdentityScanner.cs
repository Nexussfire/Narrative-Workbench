using System.IO;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Aspects;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.ReferenceBuilder;

public sealed class MutagenSkyrimIdentityScanner : IReferenceIdentityScanner
{
    public Task<ReferenceIdentityScanResult> ScanAsync(
        string sourcePluginPath,
        IProgress<ReferenceBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePluginPath);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(
            () => Scan(sourcePluginPath, progress, cancellationToken),
            cancellationToken);
    }

    private static ReferenceIdentityScanResult Scan(
        string sourcePluginPath,
        IProgress<ReferenceBuildProgress>? progress,
        CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(sourcePluginPath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException(
                "The selected Skyrim plugin does not exist.",
                fullPath);
        }

        var filename = Path.GetFileName(fullPath);
        if (!ModKey.TryFromNameAndExtension(filename, out var modKey))
        {
            throw new ArgumentException(
                "The source must be a valid .esm, .esp, or .esl plugin.",
                nameof(sourcePluginPath));
        }

        progress?.Report(new ReferenceBuildProgress(
            "Opening selected plugin",
            0,
            0));

        var modPath = new ModPath(modKey, fullPath);
        using var mod = SkyrimMod.Create(SkyrimRelease.SkyrimSE)
            .FromPath(modPath)
            .Construct();

        var identities = new List<NwrefIdentityRecord>();
        var actors = new List<NwrefActorRecord>();
        var omittedForeignRecords = 0;
        var scanned = 0;
        var actorBaseCount = 0;
        var placedReferenceCount = 0;
        foreach (var record in mod.EnumerateMajorRecords())
        {
            cancellationToken.ThrowIfCancellationRequested();
            scanned++;
            var recordType = record.Registration.ClassType.Name;
            if (record.FormKey.ModKey != modKey)
            {
                omittedForeignRecords++;
                continue;
            }

            var identity = MapRecord(record, recordType);
            identities.Add(identity);
            if (MapActor(record, identity) is { } actor)
            {
                actors.Add(actor);
                if (actor.Kind == NwrefActorRecordKind.ActorBase)
                {
                    actorBaseCount++;
                }
                else if (actor.Kind
                    == NwrefActorRecordKind.PlacedReference)
                {
                    placedReferenceCount++;
                }
            }
            if (scanned % 100 == 0)
            {
                progress?.Report(new ReferenceBuildProgress(
                    "Scanning identities",
                    scanned,
                    identities.Count,
                    recordType,
                    actorBaseCount,
                    placedReferenceCount));
            }
        }

        progress?.Report(new ReferenceBuildProgress(
            "Scanning identities",
            scanned,
            identities.Count,
            ActorBaseCount: actorBaseCount,
            PlacedReferenceCount: placedReferenceCount));

        var omissions = omittedForeignRecords == 0
            ? Array.Empty<string>()
            :
            [
                $"Omitted {omittedForeignRecords} enumerated record(s) whose "
                + $"FormKey origin was not '{modKey.FileName}'.",
            ];
        return new ReferenceIdentityScanResult(
            modKey.FileName.String,
            identities
                .OrderBy(identity => identity.SourceIdentity, StringComparer.Ordinal)
                .ToArray(),
            actors
                .OrderBy(actor => actor.SourceIdentity, StringComparer.Ordinal)
                .ToArray(),
            mod.MasterReferences
                .Select(reference => reference.Master.FileName.String)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            omissions);
    }

    private static NwrefIdentityRecord MapRecord(
        IMajorRecordGetter record,
        string recordType)
    {
        var hasDisplayName = false;
        string? displayName = null;
        if (record is ITranslatedNamedGetter translated)
        {
            hasDisplayName = translated.Name is not null;
            if (translated.Name is not null)
            {
                try
                {
                    displayName = translated.Name.String;
                }
                catch (Exception exception)
                    when (exception is IOException
                        or InvalidDataException
                        or KeyNotFoundException)
                {
                    displayName = null;
                }
            }
        }
        else if (record is INamedGetter named)
        {
            hasDisplayName = named.Name is not null;
            displayName = named.Name;
        }

        return SkyrimIdentityMapper.Map(new SkyrimIdentitySource(
            record.FormKey.ToString(),
            record.FormKey.ModKey.FileName.String,
            recordType,
            record.EditorID,
            hasDisplayName,
            displayName,
            record.IsDeleted));
    }

    private static NwrefActorRecord? MapActor(
        IMajorRecordGetter record,
        NwrefIdentityRecord identity)
    {
        if (record is INpcGetter npc)
        {
            var flags = npc.Configuration.Flags;
            return SkyrimActorMetadataMapper.Map(
                new SkyrimActorMetadataSource(
                    identity.SourceIdentity,
                    identity.SourcePluginName,
                    NwrefActorRecordKind.ActorBase,
                    identity.EditorId,
                    identity.DisplayName,
                    identity.LocalizationState,
                    IsPlayerBase(npc.FormKey),
                    flags.HasFlag(NpcConfiguration.Flag.Unique),
                    flags.HasFlag(NpcConfiguration.Flag.Female)
                        ? NwrefActorSex.Female
                        : NwrefActorSex.Male,
                    flags.HasFlag(NpcConfiguration.Flag.Essential),
                    flags.HasFlag(NpcConfiguration.Flag.Protected),
                    npc.Race.FormKey.ToString(),
                    npc.Voice.FormKeyNullable?.ToString(),
                    npc.Template.FormKeyNullable?.ToString(),
                    IsDeleted: identity.IsDeleted));
        }

        if (record is IPlacedNpcGetter placed)
        {
            return SkyrimActorMetadataMapper.Map(
                new SkyrimActorMetadataSource(
                    identity.SourceIdentity,
                    identity.SourcePluginName,
                    NwrefActorRecordKind.PlacedReference,
                    identity.EditorId,
                    identity.DisplayName,
                    identity.LocalizationState,
                    IsPlayerReference(placed.FormKey),
                    ActorBaseIdentity:
                        placed.Base.FormKeyNullable?.ToString(),
                    IsPersistent: placed.MajorFlags.HasFlag(
                        PlacedNpc.MajorFlag.Persistent),
                    IsDeleted: identity.IsDeleted));
        }

        return null;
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
