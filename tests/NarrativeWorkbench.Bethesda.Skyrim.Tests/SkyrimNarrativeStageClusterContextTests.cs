using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimNarrativeStageClusterContextTests
{
    [Fact]
    public void UniqueCurrentQuestEqualityProducesExactPlacement()
    {
        var context = Build("==", "20", isOr: false);

        var placement = context.NodePlacements["condition-node"];

        Assert.Equal(SkyrimNarrativeStagePlacementKind.Exact, placement.Kind);
        Assert.Equal(20, placement.StageNumber);
    }

    [Theory]
    [InlineData(">=")]
    [InlineData("!=")]
    public void RangeOperatorsRemainCrossStage(string comparison)
    {
        var placement = Build(comparison, "20", isOr: false)
            .NodePlacements["condition-node"];

        Assert.Equal(
            SkyrimNarrativeStagePlacementKind.CrossStage,
            placement.Kind);
        Assert.Null(placement.StageNumber);
    }

    [Fact]
    public void OrConnectedEqualityRemainsCrossStage()
    {
        var placement = Build("==", "20", isOr: true)
            .NodePlacements["condition-node"];

        Assert.Equal(
            SkyrimNarrativeStagePlacementKind.CrossStage,
            placement.Kind);
    }

    private static SkyrimNarrativeStageClusterContext Build(
        string comparison,
        string value,
        bool isOr)
    {
        var questIdentity = Identity("quest");
        var conditionIdentity = Identity("condition");
        var topology = new SkyrimQuestTopology(
            questIdentity.Identifier,
            [
                new SkyrimTopologyElement(
                    questIdentity,
                    SkyrimTopologyElementKind.Quest,
                    "Quest"),
                new SkyrimTopologyElement(
                    conditionIdentity,
                    SkyrimTopologyElementKind.Condition,
                    "GetStage",
                    new Dictionary<string, string>
                    {
                        ["Function"] = "GetStage",
                        ["ComparisonOperatorSymbol"] = comparison,
                        ["ComparisonValueRaw"] = value,
                        ["Parameter1Identity"] = questIdentity.Identifier,
                        ["IsOrCondition"] = isOr.ToString(),
                    }),
            ],
            [],
            new SkyrimQuestTopologyCompleteness(true, "fixture", []),
            []);
        var projection = new SkyrimNarrativeProjection(
            questIdentity.Identifier,
            [
                new SkyrimNarrativeNode(
                    "condition-node",
                    SkyrimNarrativeNodeKind.ConditionGate,
                    "GetStage",
                    [conditionIdentity],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [],
            [],
            true);
        return SkyrimNarrativeStageClusterContext.Build(projection, topology);
    }

    private static SkyrimTopologySourceIdentity Identity(string id) => new(
        $"Test.esp:{id}",
        "Test.esp",
        SkyrimTopologySourceScope.PresentInSelectedPlugin);
}
