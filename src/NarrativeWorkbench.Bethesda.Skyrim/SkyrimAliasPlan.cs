using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SourceAliasProjection
{
    public SourceAliasProjection(
        string sourceIdentifier,
        SourceAliasReference reference,
        string aliasName,
        string sourceRoleType,
        NarrativeBindingTargetKind targetKind,
        NarrativeBindingIntent bindingIntent,
        IEnumerable<NarrativeAliasPurpose> purposes,
        NarrativeIdentityReference? boundIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(aliasName);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRoleType);
        SourceIdentifier = sourceIdentifier.Trim();
        Reference = reference
            ?? throw new ArgumentNullException(nameof(reference));
        AliasName = aliasName.Trim();
        SourceRoleType = sourceRoleType.Trim();
        TargetKind = targetKind;
        BindingIntent = bindingIntent;
        Purposes = Array.AsReadOnly(
            purposes.Distinct().OrderBy(value => value).ToArray());
        BoundIdentity = boundIdentity;
    }

    public string SourceIdentifier { get; }

    public SourceAliasReference Reference { get; }

    public string AliasName { get; }

    public string SourceRoleType { get; }

    public NarrativeBindingTargetKind TargetKind { get; }

    public NarrativeBindingIntent BindingIntent { get; }

    public IReadOnlyList<NarrativeAliasPurpose> Purposes { get; }

    public NarrativeIdentityReference? BoundIdentity { get; }
}

public sealed record SkyrimAliasPlan
{
    public SkyrimAliasPlan(
        NarrativeBindingSlot bindingSlot,
        SourceAliasProjection? sourceProjection = null)
    {
        BindingSlot = bindingSlot
            ?? throw new ArgumentNullException(nameof(bindingSlot));
        SourceProjection = sourceProjection;
    }

    public NarrativeBindingSlot BindingSlot { get; }

    public SourceAliasProjection? SourceProjection { get; }

    public bool IsSourceBacked => SourceProjection is not null;

    public string ExportState => IsSourceBacked
        ? "Imported source alias; immutable in Narrative Workbench."
        : "Planned Quest Alias; no Skyrim Alias ID has been allocated.";
}

public static class SkyrimSourceAliasProjector
{
    public static IReadOnlyList<SourceAliasProjection> Project(
        SkyrimQuestTopology topology,
        AuthoringQuestId authoringQuestId)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(authoringQuestId);

        return Array.AsReadOnly(topology.Elements
            .Where(element =>
                element.Kind == SkyrimTopologyElementKind.Alias)
            .Select(element => ProjectAlias(
                topology,
                element,
                authoringQuestId))
            .OrderBy(
                projection => projection.Reference.NumericAliasId)
            .ToArray());
    }

    public static IReadOnlyList<SkyrimAliasPlan> CreatePlans(
        SkyrimQuestTopology topology,
        AuthoringQuestId authoringQuestId) =>
        Array.AsReadOnly(Project(topology, authoringQuestId)
            .Select(source =>
            {
                var slot = new NarrativeBindingSlot(
                    AuthoringAliasId.FromSource(
                        authoringQuestId,
                        source.Reference.NumericAliasId),
                    authoringQuestId,
                    source.AliasName,
                    source.TargetKind,
                    source.BindingIntent,
                    source.Purposes,
                    NarrativeBindingOwnership.SourceBacked,
                    boundIdentity: source.BoundIdentity,
                    sourceAlias: source.Reference);
                return new SkyrimAliasPlan(slot, source);
            })
            .ToArray());

    private static SourceAliasProjection ProjectAlias(
        SkyrimQuestTopology topology,
        SkyrimTopologyElement element,
        AuthoringQuestId authoringQuestId)
    {
        var metadata = element.Metadata;
        var rawAliasId = metadata.GetValueOrDefault("AliasId")
            ?? throw new InvalidOperationException(
                $"Source alias '{element.SourceIdentifier}' has no AliasId.");
        if (!int.TryParse(
                rawAliasId,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out var aliasId)
            || aliasId < 0)
        {
            throw new InvalidOperationException(
                $"Source alias '{element.SourceIdentifier}' has invalid "
                + $"AliasId '{rawAliasId}'.");
        }

        var sourceQuestIdentity =
            metadata.GetValueOrDefault("OwningQuestIdentity")
            ?? topology.QuestSourceIdentifier;
        var roleType = metadata.GetValueOrDefault("AliasRoleType")
            ?? "Reference";
        var aliasName = metadata.GetValueOrDefault("AliasName");
        if (string.IsNullOrWhiteSpace(aliasName))
        {
            aliasName = $"Alias {aliasId}";
        }

        var boundIdentity = MapBoundIdentity(metadata, out var intent);
        var purposes = Purposes(topology, element).ToArray();
        var targetKind = roleType.Contains(
            "Location",
            StringComparison.OrdinalIgnoreCase)
                ? NarrativeBindingTargetKind.Location
                : purposes.Contains(NarrativeAliasPurpose.DialogueSpeaker)
                    || boundIdentity?.Kind is NarrativeIdentityKind.ActorIdentity
                        or NarrativeIdentityKind.Player
                    ? NarrativeBindingTargetKind.Actor
                    : NarrativeBindingTargetKind.Reference;
        return new SourceAliasProjection(
            element.SourceIdentifier,
            new SourceAliasReference(
                authoringQuestId,
                sourceQuestIdentity,
                aliasId,
                rawAliasId),
            aliasName,
            roleType,
            targetKind,
            intent,
            purposes.Length == 0
                ? [NarrativeAliasPurpose.GeneralReference]
                : purposes,
            boundIdentity);
    }

    private static NarrativeIdentityReference? MapBoundIdentity(
        IReadOnlyDictionary<string, string> metadata,
        out NarrativeBindingIntent intent)
    {
        if (metadata.TryGetValue("ForcedReferenceIdentity", out var forced)
            && !string.IsNullOrWhiteSpace(forced))
        {
            intent = NarrativeBindingIntent.ExistingPlacedReference;
            return Identity(
                forced,
                metadata.GetValueOrDefault("ForcedReferenceDisplay"),
                NarrativeIdentityKind.PlacedReference);
        }

        if (metadata.TryGetValue("FixedReferenceIdentity", out var fixedActor)
            && !string.IsNullOrWhiteSpace(fixedActor))
        {
            intent = NarrativeBindingIntent.ExistingActorIdentity;
            return Identity(
                fixedActor,
                metadata.GetValueOrDefault("FixedReferenceDisplay"),
                NarrativeIdentityKind.ActorIdentity);
        }

        intent = NarrativeBindingIntent.RuntimeAssigned;
        return null;
    }

    private static NarrativeIdentityReference Identity(
        string sourceIdentity,
        string? display,
        NarrativeIdentityKind kind)
    {
        var label = string.IsNullOrWhiteSpace(display)
            ? $"[Unresolved {sourceIdentity}]"
            : display;
        return new NarrativeIdentityReference(
            sourceIdentity,
            label,
            kind,
            !label.StartsWith("[Unresolved ", StringComparison.Ordinal));
    }

    private static IEnumerable<NarrativeAliasPurpose> Purposes(
        SkyrimQuestTopology topology,
        SkyrimTopologyElement alias)
    {
        foreach (var relationship in topology.GetIncoming(
            alias.SourceIdentifier).Where(relationship =>
                relationship.Kind
                    == SkyrimTopologyRelationshipKind.UsesAlias))
        {
            var owner = topology.FindElement(relationship.SourceIdentifier);
            yield return owner?.Kind switch
            {
                SkyrimTopologyElementKind.DialogueBranch
                    or SkyrimTopologyElementKind.DialogueTopic
                    or SkyrimTopologyElementKind.DialogueInfo =>
                    NarrativeAliasPurpose.DialogueSpeaker,
                SkyrimTopologyElementKind.Condition =>
                    NarrativeAliasPurpose.ConditionSubject,
                SkyrimTopologyElementKind.Scene =>
                    NarrativeAliasPurpose.SceneParticipant,
                _ => NarrativeAliasPurpose.GeneralReference,
            };
        }
    }
}
