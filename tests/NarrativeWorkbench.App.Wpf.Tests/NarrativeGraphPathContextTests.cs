using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class NarrativeGraphPathContextTests
{
    [Fact]
    public async Task StageSummaryNavigationSelectsNodeWithoutDirtyingDraft()
    {
        var quest = Source("quest");
        var stage = Element(
            Source("stage-10"),
            SkyrimTopologyElementKind.Stage,
            "Stage 10",
            new Dictionary<string, string> { ["StageNumber"] = "10" });
        var condition = Element(
            Source("condition"),
            SkyrimTopologyElementKind.Condition,
            "Stage condition",
            new Dictionary<string, string>
            {
                ["Function"] = "GetStage",
                ["Parameter1Identity"] = quest.Identifier,
                ["ComparisonOperatorSymbol"] = "==",
                ["ComparisonValueRaw"] = "10",
            });
        var topology = new SkyrimQuestTopology(
            quest.Identifier,
            [
                Element(quest, SkyrimTopologyElementKind.Quest, "Quest"),
                stage,
                condition,
            ],
            [],
            new SkyrimQuestTopologyCompleteness(true, "Generated", []),
            []);
        var projection = new SkyrimNarrativeProjection(
            quest.Identifier,
            [new SkyrimNarrativeNode(
                "gate",
                SkyrimNarrativeNodeKind.ConditionGate,
                "Stage gate",
                [condition.SourceIdentity],
                SkyrimNarrativeSourceState.Resolved)],
            [],
            [],
            true);
        var graph = new NarrativeGraphViewData(projection, topology);
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(node.Location.X, node.Location.Y)));
        var session = new AuthoringSession(document);
        graph.AttachAuthoringSession(session);
        graph.SelectedQuestStageFocus = Assert.Single(
            graph.QuestStageFocusOptions,
            option => option.StageNumber == 10);
        await graph.StageNarrativeSummaryLoadTask;
        var item = Assert.Single(graph.ActiveStageContent);

        var navigated = graph.NavigateToStageSummaryItem(item);

        Assert.True(navigated);
        Assert.Equal("gate", graph.SelectedNode?.ProjectionIdentifier);
        Assert.True(graph.Inspector.IsDetailsSelected);
        Assert.False(session.IsDirty);
    }

    [Fact]
    public void InspectorExposesConditionOwnershipAndTypedRelationships()
    {
        var quest = Source("quest");
        var branch = Source("branch");
        var topic = Source("topic");
        var info = Source("info");
        var condition = Source("info/condition/0");
        var topology = new SkyrimQuestTopology(
            quest.Identifier,
            [
                Element(quest, SkyrimTopologyElementKind.Quest, "Quest"),
                Element(branch, SkyrimTopologyElementKind.DialogueBranch, "Greeting"),
                Element(topic, SkyrimTopologyElementKind.DialogueTopic, "Greeting Topic"),
                Element(info, SkyrimTopologyElementKind.DialogueInfo, "Greeting INFO"),
                Element(condition, SkyrimTopologyElementKind.Condition, "Speaker condition"),
            ],
            [
                Relationship(branch, SkyrimTopologyRelationshipKind.LinksTo, topic),
                Relationship(topic, SkyrimTopologyRelationshipKind.Contains, info),
                Relationship(info, SkyrimTopologyRelationshipKind.GatedBy, condition),
            ],
            new SkyrimQuestTopologyCompleteness(true, "Generated", []),
            []);
        var projection = new SkyrimNarrativeProjection(
            quest.Identifier,
            [
                Node("dialogue-entry:topic", SkyrimNarrativeNodeKind.DialogueEntry, topic),
                new SkyrimNarrativeNode(
                    "condition-gate:info",
                    SkyrimNarrativeNodeKind.ConditionGate,
                    "Condition",
                    [info, condition],
                    SkyrimNarrativeSourceState.Resolved,
                    ["Speaker condition"]),
                Node("npc-response:info", SkyrimNarrativeNodeKind.NpcResponse, info),
            ],
            [
                new SkyrimNarrativeConnection(
                    "entry-gate",
                    "dialogue-entry:topic",
                    "condition-gate:info",
                    "Entry"),
                new SkyrimNarrativeConnection(
                    "gate-response",
                    "condition-gate:info",
                    "npc-response:info",
                    "Pass",
                    SkyrimNarrativeConnectionKind.Gate),
            ],
            [],
            true);
        var graph = new NarrativeGraphViewData(projection, topology);

        graph.SelectedNode = graph.FindNode("condition-gate:info");

        Assert.StartsWith("Applies to Path", graph.SelectedPathAppliesToLabel);
        Assert.Contains("1 condition", graph.SelectedPathOrderLabel);
        Assert.Contains(graph.SelectedIncomingPathRelationships, value =>
            value.StartsWith("Flow:", StringComparison.Ordinal));
        Assert.Contains(graph.SelectedOutgoingPathRelationships, value =>
            value.StartsWith("Gate:", StringComparison.Ordinal));
        Assert.Contains("Branch: Greeting", graph.SelectedPathHierarchy);
    }

    [Fact]
    public void GraphNodeAndConnectionPresentationUseAdapterContext()
    {
        var source = Source("info");
        var context = new SkyrimNarrativeNodePathContext(
            "npc-response:info",
            "Path B01.T02.R1",
            ["Branch: Greeting", "Topic: Greeting 2"],
            "Response 1 of 3",
            isLocalOrderSourceProven: true);
        var sourceNode = new NarrativeGraphNodeViewData(
            Node("source", SkyrimNarrativeNodeKind.NpcResponse, source),
            "Response",
            new System.Windows.Point(),
            false,
            context,
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.NpcResponse, false, true));
        var targetNode = new NarrativeGraphNodeViewData(
            Node("target", SkyrimNarrativeNodeKind.PlayerChoice, source),
            "Choice",
            new System.Windows.Point(),
            false,
            sourcePins: AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.PlayerChoice, true, false));
        var connection = new NarrativeGraphConnectionViewData(
            new SkyrimNarrativeConnection(
                "link",
                "source",
                "target",
                "Topic link",
                SkyrimNarrativeConnectionKind.ReturnOrLink),
            sourceNode,
            targetNode,
            new SkyrimNarrativeConnectionPinBinding(
                "link",
                "source",
                "target",
                SkyrimNarrativePinBindingStatus.Resolved,
                "continue",
                "presented-by",
                null));

        Assert.Equal(
            "Path B01.T02.R1 | Response 1 of 3",
            sourceNode.PathSummary);
        Assert.Equal(
            SkyrimNarrativeConnectionKind.ReturnOrLink,
            connection.ConnectionKind);
        Assert.NotNull(connection.StrokeDashArray);
        Assert.Contains("Topic link", connection.InspectorLabel);
    }

    private static SkyrimTopologyElement Element(
        SkyrimTopologySourceIdentity source,
        SkyrimTopologyElementKind kind,
        string label,
        IReadOnlyDictionary<string, string>? metadata = null) =>
        new(source, kind, label, metadata);

    private static SkyrimTopologyRelationship Relationship(
        SkyrimTopologySourceIdentity source,
        SkyrimTopologyRelationshipKind kind,
        SkyrimTopologySourceIdentity target) =>
        new(source.Identifier, kind, target.Identifier);

    private static SkyrimNarrativeNode Node(
        string identifier,
        SkyrimNarrativeNodeKind kind,
        SkyrimTopologySourceIdentity source) => new(
            identifier,
            kind,
            identifier,
            [source],
            SkyrimNarrativeSourceState.Resolved);

    private static SkyrimTopologySourceIdentity Source(string identifier) =>
        new(
            identifier,
            "Generated.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
}
