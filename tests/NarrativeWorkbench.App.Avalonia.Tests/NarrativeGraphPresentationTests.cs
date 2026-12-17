using NarrativeWorkbench.App.Avalonia;
using NarrativeWorkbench.GraphLayout;
using NodifyM.Avalonia.Controls;
using System.Reflection;

namespace NarrativeWorkbench.App.Avalonia.Tests;

public sealed class NarrativeGraphPresentationTests
{
    [Fact]
    public void PersistentAuthoringConnectionIsDelegatedInsteadOfStoredAsFixtureState()
    {
        var viewModel = CreateGraphViewModel(50);
        viewModel.SetEditMode(true);
        var requested = (Source: string.Empty, Target: string.Empty);
        viewModel.PersistentConnectionRequested = (source, target) =>
        {
            requested = (source, target);
            return true;
        };
        var before = viewModel.ConnectionCount;
        var sourceConnector = new NarrativeGraphConnectorViewModel { NodeId = "source" };
        var targetConnector = new NarrativeGraphConnectorViewModel { NodeId = "target" };

        viewModel.Connect(sourceConnector, targetConnector);

        Assert.Equal(("source", "target"), requested);
        Assert.Equal(before, viewModel.ConnectionCount);
        Assert.Contains("Draft connection", viewModel.Status);
    }

    [Fact]
    public void ClampedEditorRetainsNodifyEditorStyleKey()
    {
        var styleKeyProperty = typeof(ClampedNodifyEditor).GetProperty(
            "StyleKeyOverride",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var editor = new ClampedNodifyEditor();

        Assert.NotNull(styleKeyProperty);
        Assert.Equal(typeof(NodifyEditor), styleKeyProperty.GetValue(editor));
    }

    [Theory]
    [InlineData(0.20, NarrativeGraphDetailLevel.Overview)]
    [InlineData(0.34, NarrativeGraphDetailLevel.Overview)]
    [InlineData(0.35, NarrativeGraphDetailLevel.Compact)]
    [InlineData(0.74, NarrativeGraphDetailLevel.Compact)]
    [InlineData(0.75, NarrativeGraphDetailLevel.Detailed)]
    [InlineData(1.00, NarrativeGraphDetailLevel.Detailed)]
    public void ZoomSelectsDeterministicDetailLevel(
        double zoom,
        NarrativeGraphDetailLevel expected)
    {
        var viewModel = CreateGraphViewModel(50);

        viewModel.Zoom = zoom;

        Assert.Equal(expected, viewModel.DetailLevel);
        Assert.All(viewModel.Nodes.OfType<NarrativeGraphNodeViewModel>(), node =>
        {
            Assert.Equal(expected == NarrativeGraphDetailLevel.Overview, node.ShowOverview);
            Assert.Equal(expected == NarrativeGraphDetailLevel.Compact, node.ShowCompact);
            Assert.Equal(expected == NarrativeGraphDetailLevel.Detailed, node.ShowDetailed);
        });
    }

    [Fact]
    public void OverviewHidesLabelsAndConnectorInteraction()
    {
        var viewModel = CreateGraphViewModel(50);
        viewModel.ToggleModeCommand.Execute(null);

        viewModel.Zoom = 0.25;

        Assert.All(viewModel.Nodes.OfType<NarrativeGraphNodeViewModel>(), node =>
        {
            Assert.Equal(0d, node.ConnectorOpacity);
            Assert.False(node.InputConnector.CanConnect);
            Assert.False(node.OutputConnector.CanConnect);
        });
        Assert.All(viewModel.Connections, connection =>
            Assert.Empty(connection.Text));
    }

    [Fact]
    public void DetailedEditModeRestoresConnectorsAndConnectionLabels()
    {
        var viewModel = CreateGraphViewModel(50);
        viewModel.ToggleModeCommand.Execute(null);

        viewModel.Zoom = 1d;

        Assert.All(viewModel.Nodes.OfType<NarrativeGraphNodeViewModel>(), node =>
        {
            Assert.Equal(1d, node.ConnectorOpacity);
            Assert.True(node.InputConnector.CanConnect);
            Assert.True(node.OutputConnector.CanConnect);
        });
        Assert.All(viewModel.Connections, connection =>
            Assert.NotEmpty(connection.Text));
    }

    [Theory]
    [InlineData(0.01, 0.10)]
    [InlineData(1.25, 1.25)]
    [InlineData(4.00, 1.50)]
    public void StandardZoomIsClampedToPracticalRange(double requested, double expected)
    {
        var viewModel = CreateGraphViewModel(50);

        viewModel.Zoom = requested;

        Assert.Equal(expected, viewModel.Zoom, 3);
    }

    [Fact]
    public void AccessibilityZoomRaisesCeilingAndDisablingItClampsCurrentZoom()
    {
        var viewModel = CreateGraphViewModel(50);
        viewModel.IsAccessibilityZoomEnabled = true;
        viewModel.Zoom = 2.5;

        Assert.Equal(2.5, viewModel.Zoom, 3);
        Assert.Equal(3.0, viewModel.MaximumZoom, 3);

        viewModel.IsAccessibilityZoomEnabled = false;

        Assert.Equal(1.5, viewModel.Zoom, 3);
        Assert.Equal(1.5, viewModel.MaximumZoom, 3);
    }

    [Fact]
    public void MultiSelectionRemainsExplicitInInspectorProjection()
    {
        var viewModel = CreateGraphViewModel(50);
        var nodes = viewModel.Nodes.OfType<NarrativeGraphNodeViewModel>().Take(3).ToArray();

        foreach (var node in nodes)
        {
            viewModel.SelectedNodes.Add(node);
        }

        Assert.Equal(3, viewModel.SelectedCount);
        Assert.Equal("3 nodes selected", viewModel.SelectedNodeTitle);
        Assert.Equal("Multi-selection", viewModel.SelectedNodeKind);
        Assert.All(nodes, node => Assert.Contains(node.Id, viewModel.SelectedNodeIdentity));
    }

    [Fact]
    public void InspectorProjectionPreservesPathIdentityAndSourceState()
    {
        var viewModel = CreateGraphViewModel(50);
        viewModel.LoadDefinition(new NarrativeGraphDefinition(
            "Inspector fixture",
            [
                new NarrativeGraphNodeDefinition(
                    "node:test",
                    "Test response",
                    "Condition evidence",
                    NarrativeGraphNodeKind.NpcResponse,
                    10,
                    20,
                    PathLabel: "Greeting 2 / Response 1",
                    SourceIdentity: "000123:Example.esp",
                    SourceState: "Unresolved"),
            ],
            []));

        viewModel.SelectedNodes.Add(viewModel.Nodes.Single());

        Assert.Equal("Greeting 2 / Response 1", viewModel.SelectedNodePathLabel);
        Assert.Equal("000123:Example.esp", viewModel.SelectedNodeIdentity);
        Assert.Equal("Unresolved", viewModel.SelectedNodeSourceState);
        Assert.True(viewModel.HasSelection);
    }

    [Fact]
    public void ViewModeAndMinimapStatesRemainExplicit()
    {
        var viewModel = CreateGraphViewModel(50);

        Assert.True(viewModel.IsViewMode);
        Assert.True(viewModel.IsMinimapVisible);

        viewModel.SetEditMode(true);
        viewModel.IsMinimapVisible = false;

        Assert.False(viewModel.IsViewMode);
        Assert.False(viewModel.IsMinimapVisible);
    }

    [Fact]
    public void EntryTerminalAndStageNavigationAreDerivedFromGraphDefinitions()
    {
        var viewModel = CreateNavigationGraph();

        Assert.Single(viewModel.EntryNodes);
        Assert.Single(viewModel.TerminalNodes);
        Assert.True(viewModel.CanFocusEntryPoints);
        Assert.True(viewModel.CanFocusTerminalNodes);
        Assert.True(viewModel.HasQuestStageCategory);
        Assert.Contains(viewModel.QuestStageFocusOptions, option =>
            option.StageNumber == 10
            && option.DisplayLabel == "Quest Stage: 10");
    }

    [Fact]
    public void CategoryFocusDimsOtherNodesAndShowAllRestoresThem()
    {
        var viewModel = CreateNavigationGraph();

        viewModel.ToggleCategoryFocus(NarrativeGraphFocusCategory.Condition);

        Assert.True(viewModel.IsConditionFocusActive);
        Assert.True(viewModel.HasLegendFocus);
        Assert.Equal(
            1d,
            viewModel.Nodes.OfType<NarrativeGraphNodeViewModel>()
                .Single(node => node.NodeKind == NarrativeGraphNodeKind.Condition)
                .PresentationOpacity);
        Assert.All(
            viewModel.Nodes.OfType<NarrativeGraphNodeViewModel>()
                .Where(node => node.NodeKind != NarrativeGraphNodeKind.Condition),
            node => Assert.Equal(0.38d, node.PresentationOpacity));

        viewModel.ClearFocus();

        Assert.False(viewModel.HasLegendFocus);
        Assert.All(viewModel.Nodes.OfType<NarrativeGraphNodeViewModel>(), node =>
            Assert.Equal(1d, node.PresentationOpacity));
    }

    [Fact]
    public void StageFocusKeepsTheStageAndItsConnectedContextVisible()
    {
        var viewModel = CreateNavigationGraph();
        viewModel.SelectedQuestStageFocus = viewModel.QuestStageFocusOptions
            .Single(option => option.StageNumber == 10);

        var nodes = viewModel.Nodes.OfType<NarrativeGraphNodeViewModel>()
            .ToDictionary(node => node.Id, StringComparer.Ordinal);
        Assert.True(viewModel.IsQuestStageFocusActive);
        Assert.Equal(1d, nodes["stage"].PresentationOpacity);
        Assert.Equal(1d, nodes["response"].PresentationOpacity);
        Assert.Equal(0.38d, nodes["scene"].PresentationOpacity);
    }

    [Fact]
    public void LayoutModesProduceStableDeterministicPositions()
    {
        var first = CreateNavigationGraph();
        first.SelectedLayoutMode = NarrativeGraphLayoutMode.Flow;
        Assert.True(first.ApplySelectedLayout());
        var flow = Positions(first);

        first.ApplySelectedLayout();
        Assert.Equal(flow, Positions(first));

        first.SelectedLayoutMode = NarrativeGraphLayoutMode.Compact;
        first.ApplySelectedLayout();
        var compact = Positions(first);

        var second = CreateNavigationGraph();
        second.SelectedLayoutMode = NarrativeGraphLayoutMode.Compact;
        second.ApplySelectedLayout();
        Assert.Equal(compact, Positions(second));
        Assert.NotEqual(flow, compact);
    }

    [Fact]
    public void DenseGraphsRecommendCompactLayout()
    {
        var viewModel = CreateGraphViewModel(550);

        Assert.Equal(NarrativeGraphLayoutMode.Compact, viewModel.SelectedLayoutMode);
    }

    private static NarrativeGraphViewModel CreateNavigationGraph()
    {
        var viewModel = new NarrativeGraphViewModel();
        viewModel.LoadDefinition(new NarrativeGraphDefinition(
            "Navigation fixture",
            [
                Node("entry", NarrativeGraphNodeKind.DialogueEntry, isEntry: true),
                Node("response", NarrativeGraphNodeKind.NpcResponse),
                Node("condition", NarrativeGraphNodeKind.Condition),
                Node("stage", NarrativeGraphNodeKind.QuestStage, stageNumber: 10),
                Node("scene", NarrativeGraphNodeKind.Scene),
                Node("script", NarrativeGraphNodeKind.Script),
                Node("terminal", NarrativeGraphNodeKind.Terminal, isTerminal: true),
                Node("unresolved", NarrativeGraphNodeKind.Unresolved),
            ],
            [
                Link("entry", "response", NarrativeGraphConnectionKind.Flow, 1),
                Link("response", "terminal", NarrativeGraphConnectionKind.Flow, 2),
                Link("condition", "response", NarrativeGraphConnectionKind.Gate, 3),
                Link("stage", "response", NarrativeGraphConnectionKind.TopicLink, 4),
            ]));
        return viewModel;

        static NarrativeGraphNodeDefinition Node(
            string id,
            NarrativeGraphNodeKind kind,
            bool isEntry = false,
            bool isTerminal = false,
            int? stageNumber = null) =>
            new(
                id,
                id,
                $"{id} detail",
                kind,
                700,
                700,
                IsEntry: isEntry,
                IsTerminal: isTerminal,
                QuestStageNumber: stageNumber);

        static NarrativeGraphConnectionDefinition Link(
            string source,
            string target,
            NarrativeGraphConnectionKind kind,
            int index) =>
            new($"link-{index}", source, target, kind);
    }

    private static (string Id, double X, double Y)[] Positions(
        NarrativeGraphViewModel viewModel) =>
        viewModel.Nodes.OfType<NarrativeGraphNodeViewModel>()
            .OrderBy(node => node.Id, StringComparer.Ordinal)
            .Select(node => (node.Id, node.Location.X, node.Location.Y))
            .ToArray();

    private static NarrativeGraphViewModel CreateGraphViewModel(int nodeCount)
    {
        var viewModel = new NarrativeGraphViewModel();
        viewModel.LoadDefinition(NarrativeGraphFixtureFactory.Create(nodeCount));
        return viewModel;
    }
}
