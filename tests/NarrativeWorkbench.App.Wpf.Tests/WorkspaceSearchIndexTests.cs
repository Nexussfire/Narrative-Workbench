using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Core;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class WorkspaceSearchIndexTests
{
    [Fact]
    public void MatchesQuestStageTopologyDialogueAndSourceIdentity()
    {
        var quest = new Quest(
            "000123:Example.esp",
            "ExampleQuest",
            "A Useful Quest",
            [new QuestStage(20, "Meet the court wizard.")]);
        var otherQuest = new Quest(
            "000999:Example.esp",
            "OtherQuest",
            null,
            []);
        var root = Element(
            quest.SourceIdentifier,
            SkyrimTopologyElementKind.Quest,
            "ExampleQuest");
        var dialogue = Element(
            "000456:Example.esp",
            SkyrimTopologyElementKind.DialogueInfo,
            "Greeting INFO");
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [root, dialogue],
            [],
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                []),
            []);
        var node = new SkyrimNarrativeNode(
            "npc-response:000456:Example.esp",
            SkyrimNarrativeNodeKind.NpcResponse,
            "Welcome, traveler.",
            [dialogue.SourceIdentity],
            SkyrimNarrativeSourceState.Resolved);
        var projection = new SkyrimNarrativeProjection(
            quest.SourceIdentifier,
            [node],
            [],
            [],
            false);
        var result = new SkyrimQuestReadResult(
            [quest, otherQuest],
            new Dictionary<string, SkyrimQuestDetails>(),
            new Dictionary<string, SkyrimQuestTopology>
            {
                [quest.SourceIdentifier] = topology,
            },
            new Dictionary<string, SkyrimNarrativeProjection>
            {
                [quest.SourceIdentifier] = projection,
            },
            []);
        var index = new WorkspaceSearchIndex(result);

        Assert.Contains(
            index.Search("court wizard"),
            match => match.Quest == quest);
        Assert.Contains(
            index.Search("Greeting"),
            match => match.TopologyElementIdentifier
                == dialogue.SourceIdentifier);
        Assert.Contains(
            index.Search("Welcome traveler"),
            match => match.NarrativeNodeIdentifier
                == node.ProjectionIdentifier);
        Assert.Contains(
            index.Search("000456"),
            match => match.Quest == quest);
        Assert.True(index.QuestMatches(quest, "stage 20"));
        Assert.False(index.QuestMatches(otherQuest, "traveler"));
    }

    [Fact]
    public void GraphSearchHighlightsOnlyMatchingNodes()
    {
        var quest = Element(
            "quest",
            SkyrimTopologyElementKind.Quest,
            "Quest");
        var firstSource = Element(
            "info-1",
            SkyrimTopologyElementKind.DialogueInfo,
            "First");
        var secondSource = Element(
            "info-2",
            SkyrimTopologyElementKind.DialogueInfo,
            "Second");
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [quest, firstSource, secondSource],
            [],
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                []),
            []);
        var projection = new SkyrimNarrativeProjection(
            quest.SourceIdentifier,
            [
                new SkyrimNarrativeNode(
                    "first",
                    SkyrimNarrativeNodeKind.NpcResponse,
                    "A unique greeting",
                    [firstSource.SourceIdentity],
                    SkyrimNarrativeSourceState.Resolved),
                new SkyrimNarrativeNode(
                    "second",
                    SkyrimNarrativeNodeKind.Terminal,
                    "Goodbye",
                    [secondSource.SourceIdentity],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [],
            [],
            false);
        var graph = new NarrativeGraphViewData(projection, topology);

        graph.ApplySearch("unique greeting");

        Assert.True(graph.FindNode("first")?.IsSearchMatch);
        Assert.False(graph.FindNode("second")?.IsSearchMatch);

        graph.ApplySearch(null);

        Assert.All(graph.Nodes, node => Assert.False(node.IsSearchMatch));
    }

    [Fact]
    public void GraphSelectionExposesDialogueLabelAndNotifiesBinding()
    {
        const string dialogue =
            "You won't regret it. Here's the title to your steading. "
            + "Follow the road until you reach the old stone bridge.";
        var quest = Element(
            "quest",
            SkyrimTopologyElementKind.Quest,
            "Quest");
        var source = Element(
            "info-1",
            SkyrimTopologyElementKind.DialogueInfo,
            "Greeting");
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [quest, source],
            [],
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                []),
            []);
        var projection = new SkyrimNarrativeProjection(
            "quest",
            [
                new SkyrimNarrativeNode(
                    "response",
                    SkyrimNarrativeNodeKind.NpcResponse,
                    dialogue,
                    [source.SourceIdentity],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [],
            [],
            false);
        var graph = new NarrativeGraphViewData(projection, topology);
        var notifications = new List<string?>();
        graph.PropertyChanged += (_, args) =>
            notifications.Add(args.PropertyName);

        graph.SelectedNode = graph.FindNode("response");

        Assert.Equal(dialogue, graph.SelectedNodeDisplayLabel);
        Assert.Equal(dialogue, graph.SelectedNodeDialogueText);
        Assert.Equal(
            $"NPC Response: {dialogue}",
            graph.SelectedNodeTitle);
        Assert.Equal(
            $"NPC Response: {dialogue}",
            graph.FindNode("response")?.DisplayLabel);
        Assert.DoesNotContain(
            "...",
            graph.SelectedNodeTitle,
            StringComparison.Ordinal);
        Assert.Contains(
            "response defined by the selected plugin",
            graph.SelectedNodeSummary,
            StringComparison.Ordinal);
        Assert.Contains(
            nameof(NarrativeGraphViewData.SelectedNodeDisplayLabel),
            notifications);
    }

    [Fact]
    public void LongDialogueTitlesReceiveAdditionalVerticalLayoutSpace()
    {
        var quest = Element(
            "quest",
            SkyrimTopologyElementKind.Quest,
            "Quest");
        var firstSource = Element(
            "info-1",
            SkyrimTopologyElementKind.DialogueInfo,
            "First");
        var secondSource = Element(
            "info-2",
            SkyrimTopologyElementKind.DialogueInfo,
            "Second");
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [quest, firstSource, secondSource],
            [],
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                []),
            []);
        var longDialogue = string.Join(
            " ",
            Enumerable.Repeat(
                "This complete response must wrap without being truncated.",
                8));
        var projection = new SkyrimNarrativeProjection(
            quest.SourceIdentifier,
            [
                new SkyrimNarrativeNode(
                    "first",
                    SkyrimNarrativeNodeKind.NpcResponse,
                    longDialogue,
                    [firstSource.SourceIdentity],
                    SkyrimNarrativeSourceState.Resolved),
                new SkyrimNarrativeNode(
                    "second",
                    SkyrimNarrativeNodeKind.PlayerChoice,
                    "A second response",
                    [secondSource.SourceIdentity],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [],
            [],
            false);

        var graph = new NarrativeGraphViewData(projection, topology);

        var first = Assert.IsType<NarrativeGraphNodeViewData>(
            graph.FindNode("first"));
        var second = Assert.IsType<NarrativeGraphNodeViewData>(
            graph.FindNode("second"));
        Assert.True(second.Location.Y - first.Location.Y > 130);
    }

    private static SkyrimTopologyElement Element(
        string id,
        SkyrimTopologyElementKind kind,
        string label)
    {
        return new SkyrimTopologyElement(
            new SkyrimTopologySourceIdentity(
                id,
                "Example.esp",
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            kind,
            label);
    }
}
