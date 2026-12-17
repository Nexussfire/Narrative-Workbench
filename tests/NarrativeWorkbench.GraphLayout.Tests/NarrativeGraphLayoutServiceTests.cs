using NarrativeWorkbench.GraphLayout;

namespace NarrativeWorkbench.GraphLayout.Tests;

public sealed class NarrativeGraphLayoutServiceTests
{
    [Fact]
    public void CompactLayoutAttachesConditionsBesideTheirGateTarget()
    {
        var request = Request(
            [Node("entry", "01"), Condition("condition", "02")],
            [Gate("condition", "entry")]);

        var positions = NarrativeGraphLayoutService.Create(
            request,
            NarrativeGraphLayoutMode.Compact);

        Assert.Equal(40d, positions["condition"].X - positions["entry"].X);
        Assert.True(positions["condition"].Y > positions["entry"].Y);
    }

    [Fact]
    public void CompactLayoutRanksCyclesAsSingleComponents()
    {
        var request = Request(
            [Node("a", "01"), Node("b", "02"), Node("c", "03")],
            [Flow("a", "b"), Flow("b", "a"), Flow("b", "c")]);

        var positions = NarrativeGraphLayoutService.Create(
            request,
            NarrativeGraphLayoutMode.Compact);

        Assert.Equal(positions["a"].X, positions["b"].X);
        Assert.True(positions["c"].X > positions["b"].X);
    }

    [Fact]
    public void ReturnEdgesKeepLoopMembersTogetherWithoutPushingTheTarget()
    {
        var request = Request(
            [Node("a", "01"), Node("b", "02"), Node("c", "03")],
            [
                Flow("a", "b"),
                new NarrativeGraphLayoutEdge("b", "a", NarrativeGraphLayoutEdgeKind.Return),
                Flow("b", "c"),
            ]);

        var positions = NarrativeGraphLayoutService.Create(
            request,
            NarrativeGraphLayoutMode.Compact);

        Assert.Equal(positions["a"].X, positions["b"].X);
        Assert.True(positions["c"].X > positions["b"].X);
    }

    [Fact]
    public void ProvenOrderKeysControlSiblingPlacement()
    {
        var request = Request(
            [Node("later-id", "01"), Node("earlier-id", "02")],
            []);

        var positions = NarrativeGraphLayoutService.Create(
            request,
            NarrativeGraphLayoutMode.Flow);

        Assert.True(positions["later-id"].Y < positions["earlier-id"].Y);
    }

    [Fact]
    public void CompactLayoutIsDeterministicAcrossRepeatedRuns()
    {
        var request = Request(
            [Node("a", "01"), Node("b", "02"), Node("c", "03")],
            [Flow("a", "b")]);

        var first = NarrativeGraphLayoutService.Create(
            request,
            NarrativeGraphLayoutMode.Compact);
        var second = NarrativeGraphLayoutService.Create(
            request,
            NarrativeGraphLayoutMode.Compact);

        Assert.Equal(first, second);
    }

    [Fact]
    public void DenseGraphsRecommendCompactLayout()
    {
        var request = Request(
            Enumerable.Range(0, 180)
                .Select(index => Node($"node-{index:D3}", index.ToString("D3"))),
            []);

        Assert.Equal(
            NarrativeGraphLayoutMode.Compact,
            NarrativeGraphLayoutService.Recommend(request));
    }

    [Fact]
    public void FlowLayoutLeavesPaddingAfterWideNode()
    {
        var request = Request(
            [
                new NarrativeGraphLayoutNode(
                    "wide",
                    NarrativeGraphLayoutNodeKind.Content,
                    "wide",
                    "01",
                    EstimatedWidth: 390,
                    EstimatedHeight: 100),
                Node("next", "02"),
            ],
            [Flow("wide", "next")]);

        var positions = NarrativeGraphLayoutService.Create(
            request,
            NarrativeGraphLayoutMode.Flow);

        Assert.True(positions["next"].X >= positions["wide"].X + 390 + 40);
    }

    [Fact]
    public void FlowLayoutLeavesPaddingAfterTallSibling()
    {
        var request = Request(
            [
                new NarrativeGraphLayoutNode(
                    "tall",
                    NarrativeGraphLayoutNodeKind.Content,
                    "tall",
                    "01",
                    EstimatedWidth: 220,
                    EstimatedHeight: 280),
                Node("next", "02"),
            ],
            []);

        var positions = NarrativeGraphLayoutService.Create(
            request,
            NarrativeGraphLayoutMode.Flow);

        Assert.True(positions["next"].Y >= positions["tall"].Y + 280 + 40);
    }

    [Fact]
    public void GeneratedPositionsAlignToEditorGrid()
    {
        var request = Request(
            [Node("a", "01"), Node("b", "02"), Condition("condition", "03")],
            [Flow("a", "b"), Gate("condition", "b")]);

        var positions = NarrativeGraphLayoutService.Create(
            request,
            NarrativeGraphLayoutMode.Compact);

        Assert.All(positions.Values, point =>
        {
            Assert.Equal(0, point.X % 20);
            Assert.Equal(0, point.Y % 20);
        });
    }

    [Fact]
    public void DetailedLayoutSeparatesConversationGroupsAndReturnsBounds()
    {
        var request = Request(
            [
                new NarrativeGraphLayoutNode(
                    "a", NarrativeGraphLayoutNodeKind.Content, "a", "01",
                    GroupKey: "conversation:a", GroupOrderKey: "01",
                    Role: NarrativeGraphLayoutNodeRole.Prompt),
                new NarrativeGraphLayoutNode(
                    "b", NarrativeGraphLayoutNodeKind.Content, "b", "02",
                    GroupKey: "conversation:b", GroupOrderKey: "02",
                    Role: NarrativeGraphLayoutNodeRole.Response),
            ],
            [new NarrativeGraphLayoutEdge(
                "a", "b", NarrativeGraphLayoutEdgeKind.Continuation)]);

        var result = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Flow);

        Assert.Equal(2, result.Groups.Count);
        Assert.NotEqual(result.Groups["conversation:a"].Location.X,
            result.Groups["conversation:b"].Location.X);
        Assert.True(result.Groups["conversation:a"].Width > 0);
        Assert.True(result.Groups["conversation:a"].Height > 0);
    }

    [Fact]
    public void DetailedLayoutArrangesMembersLocallyBeforeMacroSections()
    {
        var request = Request(
            [
                new NarrativeGraphLayoutNode(
                    "a1", NarrativeGraphLayoutNodeKind.Content, "a1", "01",
                    EstimatedWidth: 220, EstimatedHeight: 100,
                    GroupKey: "conversation:a", GroupOrderKey: "01",
                    Role: NarrativeGraphLayoutNodeRole.Prompt),
                new NarrativeGraphLayoutNode(
                    "a2", NarrativeGraphLayoutNodeKind.Content, "a2", "02",
                    EstimatedWidth: 220, EstimatedHeight: 100,
                    GroupKey: "conversation:a", GroupOrderKey: "02",
                    Role: NarrativeGraphLayoutNodeRole.Response),
                new NarrativeGraphLayoutNode(
                    "a3", NarrativeGraphLayoutNodeKind.Content, "a3", "03",
                    EstimatedWidth: 220, EstimatedHeight: 100,
                    GroupKey: "conversation:a", GroupOrderKey: "03",
                    Role: NarrativeGraphLayoutNodeRole.Response),
                new NarrativeGraphLayoutNode(
                    "b1", NarrativeGraphLayoutNodeKind.Content, "b1", "04",
                    EstimatedWidth: 220, EstimatedHeight: 100,
                    GroupKey: "conversation:b", GroupOrderKey: "04",
                    Role: NarrativeGraphLayoutNodeRole.Terminal),
            ],
            [
                new NarrativeGraphLayoutEdge(
                    "a1", "a2", NarrativeGraphLayoutEdgeKind.Continuation,
                    IsProven: true),
                new NarrativeGraphLayoutEdge(
                    "a2", "a3", NarrativeGraphLayoutEdgeKind.Continuation,
                    IsProven: true),
                new NarrativeGraphLayoutEdge(
                    "a3", "b1", NarrativeGraphLayoutEdgeKind.CrossRegion,
                    IsProven: true),
            ]);

        var result = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Flow);
        var firstRegion = result.Groups["conversation:a"];
        var secondRegion = result.Groups["conversation:b"];

        Assert.True(result.Positions["a2"].X > result.Positions["a1"].X);
        Assert.True(result.Positions["a3"].X > result.Positions["a2"].X);
        Assert.True(secondRegion.Location.X > firstRegion.Location.X);
        Assert.True(firstRegion.Width > firstRegion.Height);
        Assert.True(result.Positions["a1"].X > firstRegion.Location.X);
        Assert.True(result.Positions["a1"].Y > firstRegion.Location.Y);
    }

    [Fact]
    public void DetailedCompactLayoutKeepsRegionLoopsAndConvergenceTogether()
    {
        var request = Request(
            [
                new NarrativeGraphLayoutNode(
                    "prompt", NarrativeGraphLayoutNodeKind.Content, "prompt", "01",
                    GroupKey: "conversation:loop", GroupOrderKey: "01",
                    Role: NarrativeGraphLayoutNodeRole.Prompt),
                new NarrativeGraphLayoutNode(
                    "choice", NarrativeGraphLayoutNodeKind.Content, "choice", "02",
                    GroupKey: "conversation:loop", GroupOrderKey: "02",
                    Role: NarrativeGraphLayoutNodeRole.Choice),
                new NarrativeGraphLayoutNode(
                    "response", NarrativeGraphLayoutNodeKind.Content, "response", "03",
                    GroupKey: "conversation:loop", GroupOrderKey: "03",
                    Role: NarrativeGraphLayoutNodeRole.Response),
            ],
            [
                new NarrativeGraphLayoutEdge(
                    "prompt", "choice", NarrativeGraphLayoutEdgeKind.Choice),
                new NarrativeGraphLayoutEdge(
                    "choice", "prompt", NarrativeGraphLayoutEdgeKind.Return),
                new NarrativeGraphLayoutEdge(
                    "choice", "response", NarrativeGraphLayoutEdgeKind.Choice),
            ]);

        var result = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Compact);

        Assert.Equal(result.Positions["prompt"].X,
            result.Positions["choice"].X);
        Assert.True(result.Positions["response"].X
            > result.Positions["choice"].X);
        Assert.Contains("conversation:loop", result.Groups.Keys);
    }

    [Fact]
    public void FlowRegionLayoutKeepsConditionGateNearItsTarget()
    {
        var request = Request(
            [
                new NarrativeGraphLayoutNode(
                    "condition", NarrativeGraphLayoutNodeKind.Condition,
                    "condition", "01", GroupKey: "conversation:gate",
                    GroupOrderKey: "01", Role: NarrativeGraphLayoutNodeRole.Condition),
                new NarrativeGraphLayoutNode(
                    "response", NarrativeGraphLayoutNodeKind.Content,
                    "response", "02", GroupKey: "conversation:gate",
                    GroupOrderKey: "02", Role: NarrativeGraphLayoutNodeRole.Response),
            ],
            [new NarrativeGraphLayoutEdge(
                "condition", "response", NarrativeGraphLayoutEdgeKind.Gate)]);

        var result = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Flow);

        Assert.Equal(40d,
            result.Positions["condition"].X - result.Positions["response"].X);
        Assert.True(result.Positions["condition"].Y
            > result.Positions["response"].Y);
    }

    [Fact]
    public void GroupBoundsCanFollowExistingManualPositions()
    {
        var request = Request(
            [
                new NarrativeGraphLayoutNode(
                    "a", NarrativeGraphLayoutNodeKind.Content, "a", "01",
                    EstimatedWidth: 220, EstimatedHeight: 100,
                    GroupKey: "conversation:a"),
            ],
            []);
        var positions = new Dictionary<string, NarrativeGraphLayoutPoint>
        {
            ["a"] = new(640, 480),
        };

        var bounds = NarrativeGraphLayoutService.CalculateGroupBounds(
            request,
            positions);

        Assert.Equal(612, bounds["conversation:a"].Location.X);
        Assert.Equal(414, bounds["conversation:a"].Location.Y);
    }

    [Fact]
    public void ExchangeLayoutKeepsOrderedResponsesInACompactReplyColumn()
    {
        var nodes = new[]
        {
            new NarrativeGraphLayoutNode(
                "entry", NarrativeGraphLayoutNodeKind.Content, "entry", "01",
                EstimatedWidth: 220, EstimatedHeight: 100,
                GroupKey: "conversation:a",
                Role: NarrativeGraphLayoutNodeRole.Prompt),
            new NarrativeGraphLayoutNode(
                "response-1", NarrativeGraphLayoutNodeKind.Content,
                "response-1", "02", EstimatedWidth: 220,
                EstimatedHeight: 100, GroupKey: "conversation:a",
                Role: NarrativeGraphLayoutNodeRole.Response),
            new NarrativeGraphLayoutNode(
                "response-2", NarrativeGraphLayoutNodeKind.Content,
                "response-2", "03", EstimatedWidth: 220,
                EstimatedHeight: 100, GroupKey: "conversation:a",
                Role: NarrativeGraphLayoutNodeRole.Response),
        };
        var request = new NarrativeGraphLayoutRequest(
            nodes,
            [
                Flow("entry", "response-1"),
                new NarrativeGraphLayoutEdge(
                    "response-1", "response-2",
                    NarrativeGraphLayoutEdgeKind.Continuation),
            ],
            [new NarrativeGraphLayoutExchange(
                "exchange:entry",
                "entry",
                ["entry", "response-1", "response-2"],
                "conversation:a",
                "01")]);

        var result = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Flow);

        Assert.True(result.Positions["response-1"].X
            > result.Positions["entry"].X);
        Assert.Equal(result.Positions["response-1"].X,
            result.Positions["response-2"].X);
        Assert.True(result.Positions["response-2"].Y
            > result.Positions["response-1"].Y);
        Assert.Contains("exchange:entry", result.Exchanges.Keys);
        Assert.True(result.Groups["conversation:a"].Width
            >= result.Exchanges["exchange:entry"].Width);
    }

    [Fact]
    public void ExchangeResponseOrderUsesNumericSourceOrderLabels()
    {
        var request = new NarrativeGraphLayoutRequest(
            [
                new NarrativeGraphLayoutNode(
                    "entry", NarrativeGraphLayoutNodeKind.Content, "entry",
                    "Turn 1", GroupKey: "conversation:a",
                    GroupOrderKey: "Turn 1",
                    Role: NarrativeGraphLayoutNodeRole.Prompt),
                new NarrativeGraphLayoutNode(
                    "response-10", NarrativeGraphLayoutNodeKind.Content,
                    "response-10", "Response 10",
                    GroupKey: "conversation:a",
                    GroupOrderKey: "Response 10",
                    Role: NarrativeGraphLayoutNodeRole.Response),
                new NarrativeGraphLayoutNode(
                    "response-2", NarrativeGraphLayoutNodeKind.Content,
                    "response-2", "Response 2",
                    GroupKey: "conversation:a",
                    GroupOrderKey: "Response 2",
                    Role: NarrativeGraphLayoutNodeRole.Response),
            ],
            [
                Flow("entry", "response-10"),
                Flow("entry", "response-2"),
            ],
            [new NarrativeGraphLayoutExchange(
                "exchange:entry",
                "entry",
                ["entry", "response-10", "response-2"],
                "conversation:a")]);

        var result = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Flow);

        Assert.True(result.Positions["response-2"].Y
            < result.Positions["response-10"].Y);
    }

    [Fact]
    public void CollapsedChoiceUsesMenuAsLayoutProxyWithoutInflatingBounds()
    {
        var request = new NarrativeGraphLayoutRequest(
            [
                new NarrativeGraphLayoutNode(
                    "menu", NarrativeGraphLayoutNodeKind.Content, "menu", "01",
                    GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.ChoiceSet),
                new NarrativeGraphLayoutNode(
                    "choice", NarrativeGraphLayoutNodeKind.Content, "choice", "02",
                    EstimatedWidth: 390, EstimatedHeight: 900,
                    GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.Choice,
                    LayoutProxyIdentifier: "menu"),
                new NarrativeGraphLayoutNode(
                    "entry", NarrativeGraphLayoutNodeKind.Content, "entry", "03",
                    GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.Prompt),
            ],
            [new NarrativeGraphLayoutEdge(
                "choice", "entry", NarrativeGraphLayoutEdgeKind.Choice,
                Order: 0,
                IsProven: false)],
            [new NarrativeGraphLayoutExchange(
                "exchange:entry", "entry", ["entry"],
                "conversation:a", "03")]);

        var result = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Flow);

        Assert.Equal(result.Positions["menu"], result.Positions["choice"]);
        Assert.True(result.Positions["entry"].X
            > result.Positions["menu"].X);
        Assert.True(result.Groups["conversation:a"].Height < 900);
    }

    [Fact]
    public void ChoiceProxyRoutesFanTargetExchangesOutInChoiceOrder()
    {
        var request = new NarrativeGraphLayoutRequest(
            [
                new NarrativeGraphLayoutNode(
                    "menu", NarrativeGraphLayoutNodeKind.Content, "menu", "01",
                    GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.ChoiceSet),
                new NarrativeGraphLayoutNode(
                    "choice-a", NarrativeGraphLayoutNodeKind.Content,
                    "choice-a", "02", GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.Choice,
                    LayoutProxyIdentifier: "menu"),
                new NarrativeGraphLayoutNode(
                    "choice-b", NarrativeGraphLayoutNodeKind.Content,
                    "choice-b", "03", GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.Choice,
                    LayoutProxyIdentifier: "menu"),
                new NarrativeGraphLayoutNode(
                    "entry-a", NarrativeGraphLayoutNodeKind.Content,
                    "entry-a", "04", GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.Prompt),
                new NarrativeGraphLayoutNode(
                    "entry-b", NarrativeGraphLayoutNodeKind.Content,
                    "entry-b", "05", GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.Prompt),
            ],
            [
                new NarrativeGraphLayoutEdge(
                    "choice-a", "entry-a",
                    NarrativeGraphLayoutEdgeKind.Choice, Order: 0),
                new NarrativeGraphLayoutEdge(
                    "choice-b", "entry-b",
                    NarrativeGraphLayoutEdgeKind.Choice, Order: 1),
            ],
            [
                new NarrativeGraphLayoutExchange(
                    "exchange:a", "entry-a", ["entry-a"],
                    "conversation:a", "00000000"),
                new NarrativeGraphLayoutExchange(
                    "exchange:b", "entry-b", ["entry-b"],
                    "conversation:a", "00000001"),
            ]);

        var result = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Flow);

        Assert.Equal(result.Positions["entry-a"].X,
            result.Positions["entry-b"].X);
        Assert.True(result.Positions["entry-a"].Y
            < result.Positions["entry-b"].Y);
        Assert.True(result.Positions["entry-a"].X
            > result.Positions["menu"].X);
    }

    [Theory]
    [InlineData(NarrativeGraphLayoutMode.Flow)]
    [InlineData(NarrativeGraphLayoutMode.Compact)]
    public void EntryCandidatesFanVerticallyWithoutChainingCandidates(
        NarrativeGraphLayoutMode mode)
    {
        var request = new NarrativeGraphLayoutRequest(
            [
                new NarrativeGraphLayoutNode(
                    "entry", NarrativeGraphLayoutNodeKind.Content, "entry", "00",
                    Role: NarrativeGraphLayoutNodeRole.Prompt),
                new NarrativeGraphLayoutNode(
                    "response-a", NarrativeGraphLayoutNodeKind.Content,
                    "response-a", "01",
                    Role: NarrativeGraphLayoutNodeRole.Response),
                new NarrativeGraphLayoutNode(
                    "response-b", NarrativeGraphLayoutNodeKind.Content,
                    "response-b", "02",
                    Role: NarrativeGraphLayoutNodeRole.Response),
            ],
            [
                new NarrativeGraphLayoutEdge(
                    "entry", "response-a",
                    NarrativeGraphLayoutEdgeKind.EntryCandidate, Order: 0),
                new NarrativeGraphLayoutEdge(
                    "entry", "response-b",
                    NarrativeGraphLayoutEdgeKind.EntryCandidate, Order: 1),
            ],
            [
                new NarrativeGraphLayoutExchange(
                    "info:a", "response-a", ["response-a"]),
                new NarrativeGraphLayoutExchange(
                    "info:b", "response-b", ["response-b"]),
            ]);

        var result = NarrativeGraphLayoutService.CreateDetailed(request, mode);

        Assert.Equal(result.Positions["response-a"].X,
            result.Positions["response-b"].X);
        Assert.True(result.Positions["response-a"].X
            > result.Positions["entry"].X);
        Assert.True(result.Positions["response-a"].Y
            < result.Positions["response-b"].Y);
    }

    [Fact]
    public void ExpandedChoiceAdvancesAfterItsOwningInfoMenu()
    {
        var request = new NarrativeGraphLayoutRequest(
            [
                new NarrativeGraphLayoutNode(
                    "response", NarrativeGraphLayoutNodeKind.Content,
                    "response", "00", Role: NarrativeGraphLayoutNodeRole.Response),
                new NarrativeGraphLayoutNode(
                    "menu", NarrativeGraphLayoutNodeKind.Content,
                    "menu", "01", Role: NarrativeGraphLayoutNodeRole.ChoiceSet),
                new NarrativeGraphLayoutNode(
                    "choice", NarrativeGraphLayoutNodeKind.Content,
                    "choice", "02", Role: NarrativeGraphLayoutNodeRole.Choice),
                new NarrativeGraphLayoutNode(
                    "target", NarrativeGraphLayoutNodeKind.Content,
                    "target", "03", Role: NarrativeGraphLayoutNodeRole.Prompt),
            ],
            [
                new NarrativeGraphLayoutEdge(
                    "response", "menu",
                    NarrativeGraphLayoutEdgeKind.MenuTransition),
                new NarrativeGraphLayoutEdge(
                    "menu", "choice",
                    NarrativeGraphLayoutEdgeKind.MenuChoice, Order: 0),
                new NarrativeGraphLayoutEdge(
                    "choice", "target",
                    NarrativeGraphLayoutEdgeKind.Choice, Order: 0),
            ],
            [new NarrativeGraphLayoutExchange(
                "info:response", "response", ["response", "menu"])]);

        var positions = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Flow).Positions;

        Assert.True(positions["menu"].X > positions["response"].X);
        Assert.True(positions["choice"].X > positions["menu"].X);
        Assert.True(positions["target"].X > positions["choice"].X);
    }

    [Fact]
    public void PresentationBoundsFollowManualPositionsWithoutMovingNodes()
    {
        var request = new NarrativeGraphLayoutRequest(
            [
                new NarrativeGraphLayoutNode(
                    "entry", NarrativeGraphLayoutNodeKind.Content, "entry", "01",
                    EstimatedWidth: 220, EstimatedHeight: 100,
                    GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.Prompt),
                new NarrativeGraphLayoutNode(
                    "response", NarrativeGraphLayoutNodeKind.Content,
                    "response", "02", EstimatedWidth: 220,
                    EstimatedHeight: 100, GroupKey: "conversation:a",
                    Role: NarrativeGraphLayoutNodeRole.Response),
            ],
            [Flow("entry", "response")],
            [new NarrativeGraphLayoutExchange(
                "exchange:entry", "entry", ["entry", "response"],
                "conversation:a")]);
        var positions = new Dictionary<string, NarrativeGraphLayoutPoint>
        {
            ["entry"] = new(640, 480),
            ["response"] = new(940, 480),
        };

        var result = NarrativeGraphLayoutService.CalculatePresentationBounds(
            request,
            positions);

        Assert.Equal(positions, result.Positions);
        Assert.True(result.Exchanges["exchange:entry"].Location.X < 640);
        Assert.True(result.Groups["conversation:a"].Location.X
            < result.Exchanges["exchange:entry"].Location.X);
    }

    [Fact]
    public void DenseClusterPackingWrapsLargeFanoutWithoutDuplicatingNodes()
    {
        var nodes = new[]
            {
                new NarrativeGraphLayoutNode(
                    "entry", NarrativeGraphLayoutNodeKind.Content,
                    EstimatedWidth: 220, EstimatedHeight: 100),
            }
            .Concat(Enumerable.Range(0, 60).Select(index =>
                new NarrativeGraphLayoutNode(
                    $"response:{index:D2}",
                    NarrativeGraphLayoutNodeKind.Content,
                    EstimatedWidth: 220,
                    EstimatedHeight: 120)))
            .ToArray();
        var memberIds = nodes.Select(node => node.Identifier).ToArray();
        var request = new NarrativeGraphLayoutRequest(
            nodes,
            Enumerable.Range(0, 60).Select(index =>
                new NarrativeGraphLayoutEdge(
                    "entry",
                    $"response:{index:D2}",
                    NarrativeGraphLayoutEdgeKind.EntryCandidate,
                    index)),
            exchanges: null,
            clusters:
            [
                new NarrativeGraphLayoutCluster(
                    "stage:10",
                    NarrativeGraphLayoutClusterKind.Section,
                    memberIds,
                    "Quest Stage 10"),
                new NarrativeGraphLayoutCluster(
                    "stage:10/conversation:a",
                    NarrativeGraphLayoutClusterKind.Conversation,
                    memberIds,
                    "Conversation A",
                    "stage:10"),
            ],
            enableDenseClusterPacking: true);

        var result = NarrativeGraphLayoutService.CreateDetailed(
            request,
            NarrativeGraphLayoutMode.Compact);

        Assert.Equal(nodes.Length, result.Positions.Count);
        Assert.Equal(nodes.Length, result.Positions.Keys.Distinct().Count());
        Assert.Contains(result.Clusters.Values, value =>
            value.Kind == NarrativeGraphLayoutClusterKind.FlowBand);
        Assert.True(result.Clusters["stage:10/conversation:a"].Height
            < 5000);
    }

    [Fact]
    public void ClusterBoundsFollowManualPositionsWithoutMovingNodes()
    {
        var request = new NarrativeGraphLayoutRequest(
            [Node("a", "01"), Node("b", "02")],
            [Flow("a", "b")],
            clusters:
            [
                new NarrativeGraphLayoutCluster(
                    "stage:unassigned",
                    NarrativeGraphLayoutClusterKind.Section,
                    ["a", "b"],
                    "Stage unassigned"),
            ]);
        var positions = new Dictionary<string, NarrativeGraphLayoutPoint>
        {
            ["a"] = new(500, 700),
            ["b"] = new(900, 700),
        };

        var result = NarrativeGraphLayoutService.CalculatePresentationBounds(
            request,
            positions);

        Assert.Equal(positions, result.Positions);
        Assert.True(result.Clusters["stage:unassigned"].Location.X < 500);
    }

    private static NarrativeGraphLayoutRequest Request(
        IEnumerable<NarrativeGraphLayoutNode> nodes,
        IEnumerable<NarrativeGraphLayoutEdge> edges) => new(nodes, edges);

    private static NarrativeGraphLayoutNode Node(string id, string orderKey) =>
        new(id, NarrativeGraphLayoutNodeKind.Content, id, orderKey);

    private static NarrativeGraphLayoutNode Condition(string id, string orderKey) =>
        new(id, NarrativeGraphLayoutNodeKind.Condition, id, orderKey);

    private static NarrativeGraphLayoutEdge Flow(string source, string target) =>
        new(source, target, NarrativeGraphLayoutEdgeKind.Flow);

    private static NarrativeGraphLayoutEdge Gate(string source, string target) =>
        new(source, target, NarrativeGraphLayoutEdgeKind.Gate);
}
