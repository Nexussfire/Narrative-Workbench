using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.GraphLayout;

namespace NarrativeWorkbench.App.Wpf;

internal sealed record NarrativeGraphClusterPresentation(
    IReadOnlyList<NarrativeGraphLayoutCluster> Clusters,
    IReadOnlyDictionary<string, SkyrimNarrativeStagePlacement> Placements)
{
    public static NarrativeGraphClusterPresentation Build(
        IEnumerable<string> nodeIdentifiers,
        SkyrimNarrativeConversationContext conversationContext,
        NarrativeGraphExchangePresentation exchanges,
        SkyrimNarrativeStageClusterContext? stageContext)
    {
        var nodeIds = nodeIdentifiers.Distinct(StringComparer.Ordinal).ToArray();
        var placements = nodeIds.ToDictionary(
            id => id,
            id => stageContext?.NodePlacements.GetValueOrDefault(id)
                ?? new SkyrimNarrativeStagePlacement(
                    SkyrimNarrativeStagePlacementKind.Unassigned,
                    null,
                    "No exact stage evidence is available."),
            StringComparer.Ordinal);

        // Conditions prove placement for their existing INFO exchange only.
        // This does not infer stage membership through arbitrary graph paths.
        foreach (var exchange in exchanges.Exchanges)
        {
            var members = exchange.MemberNodeIdentifiers
                .Where(placements.ContainsKey)
                .ToArray();
            var evidence = members.Select(id => placements[id]).ToArray();
            var exactStages = evidence
                .Where(value => value.Kind
                    == SkyrimNarrativeStagePlacementKind.Exact)
                .Select(value => value.StageNumber!.Value)
                .Distinct()
                .ToArray();
            var hasCrossStage = evidence.Any(value => value.Kind
                == SkyrimNarrativeStagePlacementKind.CrossStage);
            SkyrimNarrativeStagePlacement? inherited = null;
            if (!hasCrossStage && exactStages.Length == 1)
            {
                inherited = new SkyrimNarrativeStagePlacement(
                    SkyrimNarrativeStagePlacementKind.Exact,
                    exactStages[0],
                    $"Inherited from a proven condition gate in {exchange.ExchangeKey}.");
            }
            else if (hasCrossStage || exactStages.Length > 1)
            {
                inherited = new SkyrimNarrativeStagePlacement(
                    SkyrimNarrativeStagePlacementKind.CrossStage,
                    null,
                    "The INFO exchange contains range, ambiguous, or conflicting stage evidence.");
            }
            if (inherited is null)
            {
                continue;
            }
            foreach (var member in members)
            {
                if (placements[member].Kind
                    == SkyrimNarrativeStagePlacementKind.Unassigned)
                {
                    placements[member] = inherited;
                }
            }
        }

        var regionLabels = conversationContext.Regions.ToDictionary(
            region => region.RegionKey,
            region => region.DisplayLabel,
            StringComparer.Ordinal);
        string SectionKey(SkyrimNarrativeStagePlacement placement) =>
            placement.Kind switch
            {
                SkyrimNarrativeStagePlacementKind.Exact =>
                    $"stage:{placement.StageNumber!.Value:D8}",
                SkyrimNarrativeStagePlacementKind.CrossStage => "stage:cross",
                _ => "stage:unassigned",
            };
        string SectionLabel(SkyrimNarrativeStagePlacement placement) =>
            placement.Kind switch
            {
                SkyrimNarrativeStagePlacementKind.Exact =>
                    $"Quest Stage {placement.StageNumber}",
                SkyrimNarrativeStagePlacementKind.CrossStage =>
                    "Cross-stage / stage-constrained",
                _ => "Stage unassigned",
            };

        var clusters = new List<NarrativeGraphLayoutCluster>();
        foreach (var sectionGroup in nodeIds.GroupBy(
                     id => SectionKey(placements[id]),
                     StringComparer.Ordinal)
                 .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var firstPlacement = placements[sectionGroup.First()];
            var sectionKey = sectionGroup.Key;
            var sectionMembers = sectionGroup.ToArray();
            clusters.Add(new NarrativeGraphLayoutCluster(
                sectionKey,
                NarrativeGraphLayoutClusterKind.Section,
                sectionMembers,
                SectionLabel(firstPlacement),
                orderKey: sectionKey));

            foreach (var conversation in sectionMembers.GroupBy(id =>
                         conversationContext.NodeContexts
                             .GetValueOrDefault(id)?.RegionKey
                         ?? "conversation:unplaced",
                         StringComparer.Ordinal)
                     .OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                var conversationKey = conversation.Key;
                var label = regionLabels.GetValueOrDefault(conversationKey)
                    ?? "Unplaced conversation content";
                clusters.Add(new NarrativeGraphLayoutCluster(
                    $"{sectionKey}/{conversationKey}",
                    NarrativeGraphLayoutClusterKind.Conversation,
                    conversation,
                    label,
                    sectionKey,
                    conversationKey));
            }
        }

        return new NarrativeGraphClusterPresentation(clusters, placements);
    }
}
