using System.Collections.ObjectModel;
using System.Globalization;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum SkyrimNarrativeStagePlacementKind
{
    Exact,
    CrossStage,
    Unassigned,
}

public sealed record SkyrimNarrativeStagePlacement(
    SkyrimNarrativeStagePlacementKind Kind,
    int? StageNumber,
    string Evidence);

/// <summary>
/// Conservative, transient layout evidence.  It recognizes only one exact
/// current-quest GetStage equality as stage ownership; ranges, OR groups,
/// external quests, and conflicting exact stages remain cross-stage.
/// </summary>
public sealed class SkyrimNarrativeStageClusterContext
{
    public SkyrimNarrativeStageClusterContext(
        IReadOnlyDictionary<string, SkyrimNarrativeStagePlacement> nodePlacements)
    {
        NodePlacements = new ReadOnlyDictionary<string,
            SkyrimNarrativeStagePlacement>(
            new Dictionary<string, SkyrimNarrativeStagePlacement>(
                nodePlacements,
                StringComparer.Ordinal));
    }

    public IReadOnlyDictionary<string, SkyrimNarrativeStagePlacement>
        NodePlacements { get; }

    public static SkyrimNarrativeStageClusterContext Build(
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology topology)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(topology);
        var placements = new Dictionary<string,
            SkyrimNarrativeStagePlacement>(StringComparer.Ordinal);
        foreach (var node in projection.Nodes)
        {
            var conditions = topology.Elements.Where(element =>
                    element.Kind == SkyrimTopologyElementKind.Condition
                    && node.SourceIdentities.Any(identity =>
                        identity.Identifier == element.SourceIdentifier))
                .ToArray();
            placements[node.ProjectionIdentifier] = Evaluate(
                conditions,
                topology.QuestSourceIdentifier);
        }
        return new SkyrimNarrativeStageClusterContext(placements);
    }

    private static SkyrimNarrativeStagePlacement Evaluate(
        IReadOnlyList<SkyrimTopologyElement> conditions,
        string questIdentity)
    {
        var stageConditions = conditions.Where(condition =>
                condition.Metadata.GetValueOrDefault("Function") == "GetStage")
            .ToArray();
        if (stageConditions.Length == 0)
        {
            return new SkyrimNarrativeStagePlacement(
                SkyrimNarrativeStagePlacementKind.Unassigned,
                null,
                "No exact current-quest stage gate is attached to this node.");
        }

        var exact = new HashSet<int>();
        var uncertainReasons = new List<string>();
        foreach (var condition in stageConditions)
        {
            var parameterQuest = condition.Metadata
                .GetValueOrDefault("Parameter1Identity");
            if (!string.IsNullOrWhiteSpace(parameterQuest)
                && !string.Equals(parameterQuest, questIdentity,
                    StringComparison.Ordinal))
            {
                uncertainReasons.Add("external quest stage reference");
                continue;
            }
            if (condition.Metadata.GetValueOrDefault("IsOrCondition")
                == bool.TrueString)
            {
                uncertainReasons.Add("OR-connected stage gate");
                continue;
            }
            var symbol = condition.Metadata
                .GetValueOrDefault("ComparisonOperatorSymbol")
                ?? condition.Metadata.GetValueOrDefault("ComparisonOperator");
            if (symbol is not null and not "==" and not "EqualTo")
            {
                uncertainReasons.Add($"stage range/operator {symbol}");
                continue;
            }
            var raw = condition.Metadata
                .GetValueOrDefault("ComparisonValueRaw");
            if (!int.TryParse(raw, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var stage))
            {
                uncertainReasons.Add("unresolved stage value");
                continue;
            }
            exact.Add(stage);
        }

        if (uncertainReasons.Count == 0 && exact.Count == 1)
        {
            var stage = exact.Single();
            return new SkyrimNarrativeStagePlacement(
                SkyrimNarrativeStagePlacementKind.Exact,
                stage,
                $"Proven current-quest GetStage == {stage} gate.");
        }
        return new SkyrimNarrativeStagePlacement(
            SkyrimNarrativeStagePlacementKind.CrossStage,
            null,
            exact.Count > 1
                ? $"Conflicting exact stages: {string.Join(", ", exact.Order())}."
                : uncertainReasons.Count > 0
                    ? string.Join("; ", uncertainReasons.Distinct(
                        StringComparer.Ordinal))
                    : "Stage evidence does not establish one exact stage.");
    }
}
