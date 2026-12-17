using NarrativeWorkbench.Core;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimNpcQuestReference
{
    public SkyrimNpcQuestReference(
        string questSourceIdentifier,
        string? questEditorId,
        string? questDisplayName,
        IEnumerable<string> evidence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questSourceIdentifier);
        ArgumentNullException.ThrowIfNull(evidence);

        QuestSourceIdentifier = questSourceIdentifier;
        QuestEditorId = questEditorId;
        QuestDisplayName = questDisplayName;
        Evidence = Array.AsReadOnly(
            evidence.Distinct(StringComparer.Ordinal).ToArray());
    }

    public string QuestSourceIdentifier { get; }

    public string? QuestEditorId { get; }

    public string? QuestDisplayName { get; }

    public IReadOnlyList<string> Evidence { get; }

    public string DisplayLabel =>
        QuestEditorId ?? QuestDisplayName ?? QuestSourceIdentifier;
}

public sealed record SkyrimNpcQuestAssociation
{
    public SkyrimNpcQuestAssociation(
        string sourceIdentity,
        string displayName,
        string technicalLabel,
        IEnumerable<SkyrimNpcQuestReference> quests)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(technicalLabel);
        ArgumentNullException.ThrowIfNull(quests);

        SourceIdentity = sourceIdentity;
        DisplayName = displayName;
        TechnicalLabel = technicalLabel;
        Quests = Array.AsReadOnly(
            quests.OrderBy(
                    quest => quest.DisplayLabel,
                    StringComparer.OrdinalIgnoreCase)
                .ToArray());
    }

    public string SourceIdentity { get; }

    public string DisplayName { get; }

    public string TechnicalLabel { get; }

    public IReadOnlyList<SkyrimNpcQuestReference> Quests { get; }

    public string QuestDisplay => string.Join(
        ", ",
        Quests.Select(quest => quest.DisplayLabel));

    public string EvidenceDisplay => string.Join(
        ", ",
        Quests.SelectMany(quest => quest.Evidence)
            .Distinct(StringComparer.Ordinal));

    public bool IsIdentityResolved =>
        !DisplayName.StartsWith("[Unresolved ", StringComparison.Ordinal);
}

internal static class SkyrimNpcQuestAssociationEvaluator
{
    public static IReadOnlyList<SkyrimNpcQuestAssociation> Evaluate(
        IEnumerable<Quest> quests,
        IReadOnlyDictionary<string, SkyrimQuestTopology> topologies,
        IEnumerable<NwrefIdentityRecord>? selectedPluginIdentities = null)
    {
        ArgumentNullException.ThrowIfNull(quests);
        ArgumentNullException.ThrowIfNull(topologies);

        var localIdentities = (selectedPluginIdentities ?? [])
            .GroupBy(identity => identity.SourceIdentity,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => new ResolvedReferenceIdentity(group.First()),
                StringComparer.OrdinalIgnoreCase);
        var accumulated = new Dictionary<
            string,
            AccumulatedNpc>(StringComparer.OrdinalIgnoreCase);
        foreach (var quest in quests)
        {
            if (!topologies.TryGetValue(
                    quest.SourceIdentifier,
                    out var topology))
            {
                continue;
            }

            foreach (var info in topology.Elements.Where(element =>
                         element.Kind
                             == SkyrimTopologyElementKind.DialogueInfo))
            {
                AddFromMetadata(
                    accumulated,
                    quest,
                    info.Metadata,
                    "Speaker",
                    "Dialogue speaker",
                    localIdentities);
            }

            foreach (var condition in topology.Elements.Where(element =>
                         element.Kind == SkyrimTopologyElementKind.Condition
                         && element.Metadata.GetValueOrDefault("Function")
                             == "GetIsID"))
            {
                AddFromMetadata(
                    accumulated,
                    quest,
                    condition.Metadata,
                    "Parameter1",
                    "GetIsID actor condition",
                    localIdentities);
            }

            foreach (var alias in topology.Elements.Where(element =>
                         element.Kind == SkyrimTopologyElementKind.Alias))
            {
                AddFromMetadata(
                    accumulated,
                    quest,
                    alias.Metadata,
                    "FixedReference",
                    "Fixed actor alias",
                    localIdentities,
                    requireActorRecord: true);
                AddFromMetadata(
                    accumulated,
                    quest,
                    alias.Metadata,
                    "ForcedReference",
                    "Forced reference alias",
                    localIdentities,
                    requireActorRecord: true);
            }
        }

        return Array.AsReadOnly(
            accumulated.Values
                .Select(value => value.Build())
                .OrderBy(
                    association => association.DisplayName,
                    StringComparer.OrdinalIgnoreCase)
                .ThenBy(
                    association => association.SourceIdentity,
                    StringComparer.Ordinal)
                .ToArray());
    }

    private static void AddFromMetadata(
        IDictionary<string, AccumulatedNpc> accumulated,
        Quest quest,
        IReadOnlyDictionary<string, string> metadata,
        string prefix,
        string evidence,
        IReadOnlyDictionary<string, ResolvedReferenceIdentity> localIdentities,
        bool requireActorRecord = false)
    {
        if (!metadata.TryGetValue($"{prefix}Identity", out var identity)
            || string.IsNullOrWhiteSpace(identity))
        {
            return;
        }

        if (requireActorRecord
            && metadata.TryGetValue($"{prefix}RecordType", out var recordType)
            && !IsActorRecordType(recordType))
        {
            return;
        }

        var display = metadata.GetValueOrDefault($"{prefix}Display");
        var technical = metadata.GetValueOrDefault($"{prefix}Technical");
        if ((string.IsNullOrWhiteSpace(display)
                || display.StartsWith("[Unresolved ", StringComparison.Ordinal)
                || string.Equals(display, identity,
                    StringComparison.OrdinalIgnoreCase))
            && localIdentities.TryGetValue(identity, out var localIdentity))
        {
            display = localIdentity.HumanReadableLabel;
            technical = localIdentity.TechnicalLabel;
        }

        display = string.IsNullOrWhiteSpace(display)
            || string.Equals(display, identity, StringComparison.OrdinalIgnoreCase)
                ? $"[Unresolved {identity}]"
                : display;
        technical = string.IsNullOrWhiteSpace(technical)
            ? identity
            : technical;
        if (!accumulated.TryGetValue(identity, out var npc))
        {
            npc = new AccumulatedNpc(identity, display, technical);
            accumulated.Add(identity, npc);
        }

        npc.AddQuest(quest, evidence);
    }

    private static bool IsActorRecordType(string recordType) =>
        recordType.Equals("Npc", StringComparison.OrdinalIgnoreCase)
        || recordType.Equals("PlacedNpc", StringComparison.OrdinalIgnoreCase)
        || recordType.Equals("NPC_", StringComparison.OrdinalIgnoreCase)
        || recordType.Equals("ACHR", StringComparison.OrdinalIgnoreCase);

    private sealed class AccumulatedNpc(
        string identity,
        string display,
        string technical)
    {
        private readonly Dictionary<string, AccumulatedQuest> _quests =
            new(StringComparer.Ordinal);

        public void AddQuest(Quest quest, string evidence)
        {
            if (!_quests.TryGetValue(quest.SourceIdentifier, out var found))
            {
                found = new AccumulatedQuest(quest);
                _quests.Add(quest.SourceIdentifier, found);
            }

            found.Evidence.Add(evidence);
        }

        public SkyrimNpcQuestAssociation Build()
        {
            return new SkyrimNpcQuestAssociation(
                identity,
                display,
                technical,
                _quests.Values.Select(quest => quest.Build()));
        }
    }

    private sealed class AccumulatedQuest(Quest quest)
    {
        public HashSet<string> Evidence { get; } =
            new(StringComparer.Ordinal);

        public SkyrimNpcQuestReference Build()
        {
            return new SkyrimNpcQuestReference(
                quest.SourceIdentifier,
                quest.EditorId,
                quest.DisplayName,
                Evidence);
        }
    }
}
