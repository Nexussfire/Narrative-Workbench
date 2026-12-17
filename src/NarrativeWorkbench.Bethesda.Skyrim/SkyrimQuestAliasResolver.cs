using System.Globalization;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimQuestAliasResolution
{
    internal SkyrimQuestAliasResolution(
        int aliasId,
        string roleLabel,
        string owningQuest,
        string? roleType,
        string rawAliasReference,
        string? sourceIdentifier,
        string? fixedReference,
        string? fixedReferenceIdentity,
        string? forcedReference,
        string? forcedReferenceIdentity,
        bool isDefined)
    {
        AliasId = aliasId;
        RoleLabel = roleLabel;
        OwningQuest = owningQuest;
        RoleType = roleType;
        RawAliasReference = rawAliasReference;
        SourceIdentifier = sourceIdentifier;
        FixedReference = fixedReference;
        FixedReferenceIdentity = fixedReferenceIdentity;
        ForcedReference = forcedReference;
        ForcedReferenceIdentity = forcedReferenceIdentity;
        IsDefined = isDefined;
    }

    public int AliasId { get; }

    public string RoleLabel { get; }

    public string OwningQuest { get; }

    public string? RoleType { get; }

    public string RawAliasReference { get; }

    public string? SourceIdentifier { get; }

    public string? FixedReference { get; }

    public string? FixedReferenceIdentity { get; }

    public string? ForcedReference { get; }

    public string? ForcedReferenceIdentity { get; }

    public bool IsDefined { get; }

    public string EngineLabel => RoleLabel;

    public IReadOnlyList<NarrativeExplanationDetail> CreateDetails()
    {
        var details = new List<NarrativeExplanationDetail>
        {
            new("Alias", RoleLabel),
            new(
                "Alias ID",
                AliasId.ToString(CultureInfo.InvariantCulture)),
            new("Owning quest", OwningQuest),
        };
        if (!string.IsNullOrWhiteSpace(RoleType))
        {
            details.Add(new NarrativeExplanationDetail(
                "Alias role/type",
                RoleType));
        }
        if (!string.IsNullOrWhiteSpace(FixedReference))
        {
            details.Add(new NarrativeExplanationDetail(
                "Fixed reference",
                FixedReference));
        }
        if (!string.IsNullOrWhiteSpace(ForcedReference))
        {
            details.Add(new NarrativeExplanationDetail(
                "Forced reference",
                ForcedReference));
        }

        return details.AsReadOnly();
    }

    public IReadOnlyList<string> CreateRawContext()
    {
        var context = new List<string>
        {
            $"Raw alias reference: {RawAliasReference}",
        };
        if (!string.IsNullOrWhiteSpace(SourceIdentifier))
        {
            context.Add($"Alias source: {SourceIdentifier}");
        }
        if (!string.IsNullOrWhiteSpace(FixedReferenceIdentity))
        {
            context.Add(
                $"Fixed reference identity: {FixedReferenceIdentity}");
        }
        if (!string.IsNullOrWhiteSpace(ForcedReferenceIdentity))
        {
            context.Add(
                $"Forced reference identity: {ForcedReferenceIdentity}");
        }

        return context.AsReadOnly();
    }
}

public static class SkyrimQuestAliasResolver
{
    public static bool TryResolve(
        SkyrimQuestTopology topology,
        string rawAliasReference,
        out SkyrimQuestAliasResolution? resolution)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentException.ThrowIfNullOrWhiteSpace(rawAliasReference);

        if (!int.TryParse(
            rawAliasReference,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var aliasId))
        {
            resolution = null;
            return false;
        }

        var quest = topology.FindElement(topology.QuestSourceIdentifier);
        var owningQuest = quest?.DisplayLabel
            ?? topology.QuestSourceIdentifier;
        var alias = topology.Elements.FirstOrDefault(element =>
            element.Kind == SkyrimTopologyElementKind.Alias
            && element.Metadata.TryGetValue("AliasId", out var value)
            && int.TryParse(
                value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var candidate)
            && candidate == aliasId);

        if (alias is null)
        {
            resolution = new SkyrimQuestAliasResolution(
                aliasId,
                $"Alias {aliasId}",
                owningQuest,
                null,
                rawAliasReference,
                null,
                null,
                null,
                null,
                null,
                false);
            return true;
        }

        var roleLabel = alias.Metadata.GetValueOrDefault("AliasName");
        if (string.IsNullOrWhiteSpace(roleLabel))
        {
            roleLabel = $"Alias {aliasId}";
        }

        resolution = new SkyrimQuestAliasResolution(
            aliasId,
            roleLabel,
            alias.Metadata.GetValueOrDefault("OwningQuest")
                ?? owningQuest,
            RoleType(alias.Metadata.GetValueOrDefault("AliasRoleType")),
            rawAliasReference,
            alias.SourceIdentifier,
            alias.Metadata.GetValueOrDefault("FixedReferenceDisplay"),
            alias.Metadata.GetValueOrDefault("FixedReferenceIdentity"),
            alias.Metadata.GetValueOrDefault("ForcedReferenceDisplay"),
            alias.Metadata.GetValueOrDefault("ForcedReferenceIdentity"),
            true);
        return true;
    }

    public static SkyrimQuestAliasResolution FromElement(
        SkyrimQuestTopology topology,
        SkyrimTopologyElement alias)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(alias);
        if (alias.Kind != SkyrimTopologyElementKind.Alias
            || !alias.Metadata.TryGetValue("AliasId", out var aliasId)
            || !TryResolve(topology, aliasId, out var resolution)
            || resolution is null)
        {
            throw new ArgumentException(
                "The topology element is not a mapped quest alias.",
                nameof(alias));
        }

        return resolution;
    }

    private static string? RoleType(string? value) =>
        value switch
        {
            nameof(Mutagen.Bethesda.Skyrim.QuestAlias.TypeEnum.Reference) =>
                "Reference role",
            nameof(Mutagen.Bethesda.Skyrim.QuestAlias.TypeEnum.Location) =>
                "Location role",
            null or "" => null,
            _ => value,
        };
}
