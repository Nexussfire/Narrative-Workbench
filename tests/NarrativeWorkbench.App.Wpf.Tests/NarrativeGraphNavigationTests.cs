using System.Windows;
using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class NarrativeGraphNavigationTests
{
    [Fact]
    public void ColdViewResolvesSourcePinsWithoutAuthoringSession()
    {
        var graph = CreateGraph();
        var connection = graph.Connections.Single(value =>
            value.Identifier == "entry-response");

        Assert.True(graph.IsViewMode);
        Assert.All(graph.Nodes, node => Assert.Null(node.AuthoringNode));
        Assert.NotEmpty(graph.FindNode("entry")!.OutputPins);
        Assert.NotEmpty(graph.FindNode("response")!.InputPins);
        Assert.Equal("start", connection.SourceEndpoint.PinId);
        Assert.Equal("flow-in", connection.TargetEndpoint.PinId);
        Assert.Equal(
            NarrativeGraphEndpointResolutionStatus.Resolved,
            connection.SourceEndpoint.ResolutionStatus);
        Assert.Equal(
            NarrativeGraphEndpointResolutionStatus.Resolved,
            connection.TargetEndpoint.ResolutionStatus);
        Assert.True(connection.SourceEndpoint.Pin!.IsConnected);
        Assert.True(connection.TargetEndpoint.Pin!.IsConnected);
    }

    [Fact]
    public void ModeTransitionsPreserveSemanticPinIdentity()
    {
        var graph = CreateGraph();
        var sourcePin = graph.FindNode("entry")!.OutputPins.Single(pin =>
            pin.PinId == "start");
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(node.Location.X, node.Location.Y)));

        graph.AttachAuthoringSession(new AuthoringSession(document));
        Assert.Same(sourcePin, graph.FindNode("entry")!.OutputPins.Single(pin =>
            pin.PinId == "start"));

        graph.EnterEditMode();
        Assert.Same(sourcePin, graph.FindNode("entry")!.OutputPins.Single(pin =>
            pin.PinId == "start"));
        graph.EnterViewMode();
        Assert.Same(sourcePin, graph.FindNode("entry")!.OutputPins.Single(pin =>
            pin.PinId == "start"));
    }

    [Fact]
    public void SourceMenuRowsOwnExistingChoiceSemanticPinsOnColdView()
    {
        var identity = Source("menu-source");
        var topology = MinimalTopology(identity);
        var projection = new SkyrimNarrativeProjection(
            identity.Identifier,
            [
                Node("presenter", SkyrimNarrativeNodeKind.NpcResponse, identity),
                Node("menu", SkyrimNarrativeNodeKind.DialogueMenu, identity),
                Node("choice", SkyrimNarrativeNodeKind.PlayerChoice, identity),
            ],
            [
                new SkyrimNarrativeConnection(
                    "present-menu", "presenter", "menu"),
                new SkyrimNarrativeConnection(
                    "choice-return", "choice", "menu",
                    kind: SkyrimNarrativeConnectionKind.MenuReturn),
            ],
            [],
            true,
            [
                new SkyrimDialogueMenuProjection(
                    "menu",
                    "presenter",
                    [new SkyrimDialogueMenuChoiceProjection(
                        "choice", 0, "Ask a question", "Prompt")],
                    SkyrimDialogueMenuOrderStatus.Proven,
                    "Source order is proven."),
            ]);

        var graph = new NarrativeGraphViewData(projection, topology);
        var row = Assert.Single(graph.FindNode("menu")!.MenuChoices);
        var pin = Assert.Single(row.OutputPins);
        var connection = graph.Connections.Single(value =>
            value.Identifier == "choice-return");

        Assert.Equal("selected-path", pin.PinId);
        Assert.Same(pin, connection.SourceEndpoint.Pin);
        Assert.True(connection.SourceEndpoint.UsesPinAnchor);
        Assert.Null(row.Node.AuthoringNode);

        graph.SelectedNode = graph.FindNode("menu");
        Assert.True(graph.IsSelectedDialogueMenuNode);
        Assert.Same(row, Assert.Single(graph.SelectedDialogueMenuChoiceRows));
        graph.SelectSingleNode(row.Node);
        Assert.True(graph.IsSelectedPlayerChoiceNode);

        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(node.Location.X, node.Location.Y)));
        graph.AttachAuthoringSession(new AuthoringSession(document));
        graph.EnterEditMode();
        graph.SelectSingleNode(row.Node);
        Assert.NotNull(row.Node.AuthoringNode);
        Assert.True(graph.CanEditSelectedNode);
        graph.SelectedLayoutMode = NarrativeGraphLayoutMode.Compact;

        var exception = Record.Exception(() => graph.ApplySelectedLayout());

        Assert.Null(exception);
    }

    [Fact]
    public void SourceChoiceRouteUsesExchangeLayoutWithoutContainerItems()
    {
        var identity = Source("exchange-source");
        var topology = MinimalTopology(identity);
        var nodes = new[]
        {
            Node("menu", SkyrimNarrativeNodeKind.DialogueMenu, identity),
            Node("choice", SkyrimNarrativeNodeKind.PlayerChoice, identity),
            Node("entry", SkyrimNarrativeNodeKind.DialogueEntry, identity),
            Node("response", SkyrimNarrativeNodeKind.NpcResponse, identity),
        };
        var connections = new[]
        {
            new SkyrimNarrativeConnection(
                "choice-entry", "choice", "entry",
                kind: SkyrimNarrativeConnectionKind.ReturnOrLink),
            new SkyrimNarrativeConnection(
                "entry-response", "entry", "response"),
        };
        var context = new SkyrimNarrativeConversationContext(
            [new SkyrimNarrativeRegionDescriptor(
                "region:test",
                "Conversation",
                SkyrimNarrativeRegionEvidenceKind.DialogueView,
                SkyrimNarrativeEvidenceStatus.Proven,
                nodes.Select(node => node.ProjectionIdentifier))],
            [
                new SkyrimNarrativeTurnNodeContext(
                    "menu", SkyrimNarrativeTurnNodeRole.ChoiceSet,
                    "region:test"),
                new SkyrimNarrativeTurnNodeContext(
                    "choice", SkyrimNarrativeTurnNodeRole.Choice,
                    "region:test", "Choice 1",
                    SkyrimNarrativeEvidenceStatus.Unproven),
                new SkyrimNarrativeTurnNodeContext(
                    "entry", SkyrimNarrativeTurnNodeRole.Prompt,
                    "region:test"),
                new SkyrimNarrativeTurnNodeContext(
                    "response", SkyrimNarrativeTurnNodeRole.Response,
                    "region:test", "Response 1",
                    SkyrimNarrativeEvidenceStatus.Proven),
            ],
            [
                new SkyrimNarrativeTurnConnectionContext(
                    "choice-entry",
                    SkyrimNarrativeTurnRelationshipKind.ChoiceRoute,
                    SkyrimNarrativeEvidenceStatus.Unproven,
                    0),
                new SkyrimNarrativeTurnConnectionContext(
                    "entry-response",
                    SkyrimNarrativeTurnRelationshipKind.Entry,
                    SkyrimNarrativeEvidenceStatus.Proven),
            ],
            []);
        var projection = new SkyrimNarrativeProjection(
            identity.Identifier,
            nodes,
            connections,
            [],
            true,
            [new SkyrimDialogueMenuProjection(
                "menu",
                "response",
                [new SkyrimDialogueMenuChoiceProjection(
                    "choice", 0, "Ask a question", "Prompt")],
                SkyrimDialogueMenuOrderStatus.Unproven,
                "Explicit route; choice order is unproven.")],
            context);

        var exchange = Assert.Single(
            NarrativeGraphExchangeAssembler.Build(projection, context)
                .Exchanges);
        var graph = new NarrativeGraphViewData(projection, topology);

        Assert.Equal("NpcResponse label", exchange.HeaderText);
        Assert.Contains("response", exchange.MemberNodeIdentifiers);
        Assert.Equal(graph.FindNode("menu")!.Location,
            graph.FindNode("choice")!.Location);
        Assert.All(graph.Nodes, node => Assert.False(
            string.IsNullOrWhiteSpace(node.RegionKey)));
    }

    [Fact]
    public void ChoicePreviewUsesTransientProjectionOnColdSourceView()
    {
        var identity = Source("preview-menu-source");
        var topology = MinimalTopology(identity);
        var projection = new SkyrimNarrativeProjection(
            identity.Identifier,
            [
                Node("presenter", SkyrimNarrativeNodeKind.NpcResponse, identity),
                Node("menu", SkyrimNarrativeNodeKind.DialogueMenu, identity),
                Node("choice", SkyrimNarrativeNodeKind.PlayerChoice, identity),
            ],
            [
                new SkyrimNarrativeConnection(
                    "present-menu", "presenter", "menu"),
                new SkyrimNarrativeConnection(
                    "choice-return", "choice", "menu",
                    kind: SkyrimNarrativeConnectionKind.MenuReturn),
            ],
            [],
            true,
            [
                new SkyrimDialogueMenuProjection(
                    "menu",
                    "presenter",
                    [new SkyrimDialogueMenuChoiceProjection(
                        "choice", 0, "Ask a question", "Prompt")],
                    SkyrimDialogueMenuOrderStatus.Proven,
                    "Source order is proven."),
            ]);

        var graph = new NarrativeGraphViewData(projection, topology);

        graph.BeginChoicePreview();
        var result = graph.PreviewChoice("choice");

        Assert.Equal(DialogueChoicePreviewTraversalStatus.Completed,
            result?.Status);
        Assert.True(Assert.Single(graph.FindNode("menu")!.MenuChoices).IsVisited);
        Assert.Contains("Path returns", graph.ChoicePreviewStatus,
            StringComparison.Ordinal);
    }

    [Fact]
    public void MultiNodeMovePreservesPairwiseSpacing()
    {
        var graph = CreateGraph();
        var entry = graph.FindNode("entry")!;
        var response = graph.FindNode("response")!;
        var originalSpacing = response.Location - entry.Location;
        var delta = new Vector(45, 30);

        graph.BeginNodeMove();
        entry.Location += delta;
        response.Location += delta;
        graph.CommitNodeMove();

        Assert.Equal(originalSpacing, response.Location - entry.Location);
        Assert.True(graph.CanUndo);
        Assert.True(graph.Undo());
    }

    [Fact]
    public void ClassifiesCategoriesAndEndpoints()
    {
        var graph = CreateGraph();

        Assert.True(graph.CanFitGraph);
        Assert.True(graph.CanFocusEntryPoints);
        Assert.True(graph.CanFocusTerminalNodes);
        Assert.Equal(1, graph.EntryCount);
        Assert.Equal(1, graph.TerminalCount);
        Assert.Equal(string.Empty,
            graph.FindNode("entry")?.EndpointMarker);
        Assert.Equal("END", graph.FindNode("terminal")?.EndpointMarker);
        Assert.Equal(
            NarrativeGraphCategory.Condition,
            graph.FindNode("condition")?.Category);
        Assert.False(graph.HasScriptCategory);
        Assert.Contains("Left to Right", graph.FlowSummary);
    }

    [Fact]
    public void DialogueEntryAndInfoRowsExposeOnlyProvenPresentationEvidence()
    {
        var source = Source("dialogue-source");
        var entryDefinition = new SkyrimNarrativeNode(
            "entry-metadata",
            SkyrimNarrativeNodeKind.DialogueEntry,
            "Dialogue Entry",
            [source],
            SkyrimNarrativeSourceState.Resolved,
            entryRoles: SkyrimDialogueEntryRole.BranchRoot,
            metadata: new Dictionary<string, string>
            {
                ["TopicEditorId"] = "MQ203EsbernBlockingTopic",
                ["TopicCategory"] = "TopLevel",
                ["TopicSubtype"] = "Custom",
                ["TopicPriority"] = "50",
                ["TopicFlags"] = "DoOnce",
            });
        var entry = new NarrativeGraphNodeViewData(
            entryDefinition,
            entryDefinition.DisplayLabel,
            new Point(0, 0),
            false);
        var responseDefinition = new SkyrimNarrativeNode(
            "response-lines",
            SkyrimNarrativeNodeKind.NpcResponse,
            "Combined legacy text",
            [source],
            SkyrimNarrativeSourceState.Resolved,
            metadata: new Dictionary<string, string>
            {
                ["ContinuationStatus"] = "Unknown",
            },
            responseLines:
            [
                new SkyrimNarrativeResponseLine(
                    1, 8, "Second", SkyrimLocalizationState.Resolved),
                new SkyrimNarrativeResponseLine(
                    0, 3, "First", SkyrimLocalizationState.Resolved),
            ]);
        var response = new NarrativeGraphNodeViewData(
            responseDefinition,
            responseDefinition.DisplayLabel,
            new Point(0, 0),
            false);

        Assert.Equal("START", entry.EndpointMarker);
        Assert.Equal("MQ203EsbernBlockingTopic",
            entry.DialogueEntrySourceLabel);
        Assert.Equal("Type: TopLevel", entry.DialogueEntryTypeLabel);
        Assert.Equal("Subtype: Custom", entry.DialogueEntrySubtypeLabel);
        Assert.Equal("Priority: 50", entry.DialogueEntryPriorityLabel);
        Assert.Equal("Flags: DoOnce", entry.DialogueEntryFlagsLabel);
        Assert.Equal(["First", "Second"],
            response.ResponseLines.Select(line => line.Text));
        Assert.Equal("Continuation unresolved",
            response.ContinuationStatusLabel);
    }

    [Fact]
    public void LegendCategoryTogglesAndShowAllClearsFocus()
    {
        var graph = CreateGraph();

        graph.ToggleLegendFocus(NarrativeGraphCategory.Condition);

        Assert.True(graph.IsConditionFocusActive);
        Assert.True(graph.HasLegendFocus);
        Assert.Equal(1, graph.FindNode("condition")?.PresentationOpacity);
        Assert.True(graph.FindNode("entry")?.PresentationOpacity < 1);

        graph.ToggleLegendFocus(NarrativeGraphCategory.Condition);

        Assert.False(graph.HasLegendFocus);
        Assert.All(graph.Nodes, node =>
            Assert.Equal(1, node.PresentationOpacity));

        graph.ToggleLegendFocus(NarrativeGraphCategory.Dialogue);
        graph.ClearLegendFocus();
        Assert.Null(graph.ActiveLegendCategory);
    }

    [Fact]
    public void SelectionKeepsDirectNeighborsAndConnectionsEmphasized()
    {
        var graph = CreateGraph();
        graph.ToggleLegendFocus(NarrativeGraphCategory.Condition);

        graph.SelectedNode = graph.FindNode("entry");

        Assert.Equal(1, graph.FindNode("entry")?.PresentationOpacity);
        Assert.Equal(1, graph.FindNode("response")?.PresentationOpacity);
        Assert.Equal(1, graph.FindNode("condition")?.PresentationOpacity);
        Assert.True(graph.FindNode("terminal")?.PresentationOpacity < 1);

        var direct = Assert.Single(
            graph.Connections,
            connection =>
                connection.Source.ProjectionIdentifier == "entry");
        Assert.True(direct.IsSelectedNeighborConnection);
        Assert.Equal(3.5, direct.StrokeThickness);

        var indirect = Assert.Single(
            graph.Connections,
            connection =>
                connection.Target.ProjectionIdentifier == "terminal");
        Assert.False(indirect.IsSelectedNeighborConnection);
        Assert.True(indirect.PresentationOpacity < direct.PresentationOpacity);
    }

    [Fact]
    public void MultipleSelectionKeepsEverySelectedNodeAndConnectionEmphasized()
    {
        var graph = CreateGraph();
        graph.ToggleLegendFocus(NarrativeGraphCategory.Condition);
        var entry = graph.FindNode("entry")!;
        var terminal = graph.FindNode("terminal")!;

        graph.SelectedNodes.Add(entry);
        graph.SelectedNodes.Add(terminal);
        graph.SelectedNode = terminal;

        Assert.Equal(2, graph.SelectedNodes.Count);
        Assert.Equal(1, entry.PresentationOpacity);
        Assert.Equal(1, terminal.PresentationOpacity);
        Assert.All(
            graph.Connections,
            connection => Assert.True(
                connection.IsSelectedNeighborConnection));
    }

    [Fact]
    public void NavigationStateRemainsOnCachedGraphInstance()
    {
        var graph = CreateGraph();
        var selected = graph.FindNode("response");

        graph.ViewportLocation = new Point(320, 180);
        graph.ViewportZoom = 0.75;
        graph.IsMinimapVisible = true;
        graph.ToggleLegendFocus(NarrativeGraphCategory.Dialogue);
        graph.SelectedNode = selected;

        Assert.Equal(new Point(320, 180), graph.ViewportLocation);
        Assert.Equal(0.75, graph.ViewportZoom);
        Assert.True(graph.IsMinimapVisible);
        Assert.True(graph.IsDialogueFocusActive);
        Assert.Same(selected, graph.SelectedNode);
        Assert.True(graph.CanCenterSelectedNode);
    }

    [Fact]
    public void EditModeShowsPinsAndMovesOnlyAuthoringDocument()
    {
        var graph = CreateGraph();
        var originalProjectionNode = graph.Projection.FindNode("response");
        var originalLabel = originalProjectionNode?.DisplayLabel;
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(
                    node.Location.X,
                    node.Location.Y)));
        var session = new AuthoringSession(document);
        graph.AttachAuthoringSession(session);
        var originalPosition = graph.FindNode("response")!.Location;

        Assert.True(graph.IsViewMode);
        Assert.All(graph.Nodes, node => Assert.False(node.ArePinsVisible));

        graph.EnterEditMode();
        var response = graph.FindNode("response")!;
        var moved = new Point(
            response.Location.X + 25,
            response.Location.Y + 15);
        response.Location = moved;

        Assert.True(graph.IsEditMode);
        Assert.True(response.ArePinsVisible);
        Assert.NotEmpty(response.InputPins);
        Assert.NotEmpty(response.OutputPins);
        Assert.True(graph.IsAuthoringDocumentDirty);
        Assert.Equal(
            new AuthoringPoint(moved.X, moved.Y),
            session.Document.FindNode("response")?.Position);
        Assert.Equal(originalLabel, originalProjectionNode?.DisplayLabel);
        Assert.Equal(
            AuthoringChangeState.Modified,
            session.Document.FindNode("response")?.ChangeState);
        Assert.True(graph.CanUndo);
        Assert.Equal("Undo Edit", graph.UndoActionLabel);
        Assert.True(graph.Undo());
        Assert.Equal(originalPosition, response.Location);
        Assert.True(graph.CanRedo);
        Assert.True(graph.Redo());
        Assert.Equal(moved, response.Location);

        session.DiscardChanges();
        graph.EnterViewMode();
        Assert.False(response.ArePinsVisible);
        Assert.False(graph.IsAuthoringDocumentDirty);
    }

    [Fact]
    public void EditModeConnectionsTrackSemanticPinAnchors()
    {
        var graph = CreateGraph();
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(node.Location.X, node.Location.Y)));
        graph.AttachAuthoringSession(new AuthoringSession(document));
        var connection = graph.Connections.Single(value =>
            value.Identifier == "entry-response");
        Assert.True(connection.SourceEndpoint.UsesPinAnchor);
        Assert.True(connection.TargetEndpoint.UsesPinAnchor);
        Assert.False(connection.HasValidEndpoints);
        graph.EnterEditMode();

        var sourcePin = graph.FindNode("entry")!.OutputPins.Single(value =>
            value.Definition.Semantic == AuthoringPinSemantic.Start);
        var targetPin = graph.FindNode("response")!.InputPins.Single(value =>
            value.Definition.Semantic == AuthoringPinSemantic.Flow);
        sourcePin.Anchor = new Point(120, 45);
        sourcePin.HasValidAnchor = true;
        targetPin.Anchor = new Point(260, 80);
        targetPin.HasValidAnchor = true;

        Assert.True(connection.SourceEndpoint.UsesPinAnchor);
        Assert.True(connection.TargetEndpoint.UsesPinAnchor);
        Assert.Equal("start", connection.SourceEndpoint.PinId);
        Assert.Equal("flow-in", connection.TargetEndpoint.PinId);
        Assert.Equal(sourcePin.Anchor, connection.SourceEndpoint.Anchor);
        Assert.Equal(targetPin.Anchor, connection.TargetEndpoint.Anchor);
        Assert.True(connection.HasValidEndpoints);
    }

    [Fact]
    public void AuthoredConnectionUsesExactPersistedPinIds()
    {
        var sourceNode = new NarrativeAuthoringNode(
            "source", null, AuthoringNodeKind.NpcResponse, "Response",
            new AuthoringPoint(0, 0), false, AuthoringChangeState.New, [],
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.NpcResponse, false, false));
        var targetNode = new NarrativeAuthoringNode(
            "target", null, AuthoringNodeKind.PlayerChoice, "Choice",
            new AuthoringPoint(200, 0), false, AuthoringChangeState.New, [],
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.PlayerChoice, false, false));
        var source = new NarrativeGraphNodeViewData(sourceNode);
        var target = new NarrativeGraphNodeViewData(targetNode);
        source.BindAuthoringState(sourceNode, true);
        target.BindAuthoringState(targetNode, true);
        var authored = new NarrativeAuthoringConnection(
            "connection", null, "source", "continue", "target",
            "presented-by", null, false, AuthoringChangeState.New, []);

        var connection = new NarrativeGraphConnectionViewData(
            authored, source, target);

        Assert.Equal("continue", connection.SourceEndpoint.PinId);
        Assert.Equal("presented-by", connection.TargetEndpoint.PinId);
    }

    [Fact]
    public void ImportedContinuationResolvesExactCompatibleSemanticPin()
    {
        var node = new NarrativeAuthoringNode(
            "entry", null, AuthoringNodeKind.DialogueEntry, "Entry",
            new AuthoringPoint(0, 0), false, AuthoringChangeState.Unchanged, [],
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.DialogueEntry,
                true,
                false,
                entryRoles: DialogueEntryRole.ContinuationEntry));
        var view = new NarrativeGraphNodeViewData(node);
        view.BindAuthoringState(node, false);

        var endpoint = new NarrativeGraphConnectionEndpointViewData(
            view,
            AuthoringPinDirection.Input,
            null,
            [AuthoringPinSemantic.ContinueIntoTopic]);

        Assert.Equal(NarrativeGraphEndpointResolutionStatus.Resolved,
            endpoint.ResolutionStatus);
        Assert.Equal("continue-into-topic", endpoint.PinId);
        Assert.Same(view.InputPins.Single(pin =>
            pin.PinId == "continue-into-topic"), endpoint.Pin);
    }

    [Fact]
    public void ImportedContinuationDoesNotFallBackToConditionsPin()
    {
        var node = new NarrativeAuthoringNode(
            "entry", null, AuthoringNodeKind.DialogueEntry, "Entry",
            new AuthoringPoint(0, 0), false, AuthoringChangeState.Unchanged, [],
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.DialogueEntry,
                true,
                false,
                entryRoles: DialogueEntryRole.BranchRoot));
        var view = new NarrativeGraphNodeViewData(node);
        view.BindAuthoringState(node, false);

        var endpoint = new NarrativeGraphConnectionEndpointViewData(
            view,
            AuthoringPinDirection.Input,
            null,
            [AuthoringPinSemantic.ContinueIntoTopic]);

        Assert.Equal(NarrativeGraphEndpointResolutionStatus.Unresolved,
            endpoint.ResolutionStatus);
        Assert.Null(endpoint.Pin);
        Assert.Null(endpoint.PinId);
        Assert.False(endpoint.HasValidAnchor);
        Assert.Contains("ContinueIntoTopic", endpoint.ResolutionDiagnostic);
        Assert.Contains("conditions:Conditions", endpoint.ResolutionDiagnostic);
    }

    [Fact]
    public void ImportedContinuationWithMultipleExactSemanticPinsIsAmbiguous()
    {
        AuthoringPinDefinition[] pins =
        [
            new("continue-a", "Continue A", AuthoringPinDirection.Input,
                AuthoringPinSemantic.ContinueIntoTopic),
            new("continue-b", "Continue B", AuthoringPinDirection.Input,
                AuthoringPinSemantic.ContinueIntoTopic),
        ];
        var node = new NarrativeAuthoringNode(
            "entry", null, AuthoringNodeKind.DialogueEntry, "Entry",
            new AuthoringPoint(0, 0), false, AuthoringChangeState.Unchanged, [],
            pins);
        var view = new NarrativeGraphNodeViewData(node);
        view.BindAuthoringState(node, false);

        var endpoint = new NarrativeGraphConnectionEndpointViewData(
            view,
            AuthoringPinDirection.Input,
            null,
            [AuthoringPinSemantic.ContinueIntoTopic]);

        Assert.Equal(NarrativeGraphEndpointResolutionStatus.Ambiguous,
            endpoint.ResolutionStatus);
        Assert.Null(endpoint.Pin);
        Assert.Contains("ambiguous", endpoint.ResolutionDiagnostic,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EnhancedConnectionsDisableDuringDenseOverview()
    {
        var graph = CreateDenseGraph(
            NarrativeGraphViewData.DenseGraphNodeThreshold);
        graph.UseEnhancedConnections = true;

        graph.ViewportZoom = NarrativeGraphViewData.SemanticZoomThreshold;
        Assert.False(graph.UseEnhancedConnectionRendering);

        graph.ViewportZoom = 1;
        Assert.True(graph.UseEnhancedConnectionRendering);
        graph.UseEnhancedConnections = false;
        Assert.False(graph.UseEnhancedConnectionRendering);
    }

    [Fact]
    public void CompatibleFlowAndGatePinsShareVisualFamilies()
    {
        var entryPins = AuthoringPinRegistry.Default.GetPins(
            AuthoringNodeKind.DialogueEntry, false, false);
        var responsePins = AuthoringPinRegistry.Default.GetPins(
            AuthoringNodeKind.NpcResponse, false, false);
        var conditionPins = AuthoringPinRegistry.Default.GetPins(
            AuthoringNodeKind.Condition, false, false);
        var entryNode = new NarrativeAuthoringNode(
            "entry", null, AuthoringNodeKind.DialogueEntry, "Entry",
            new AuthoringPoint(0, 0), false, AuthoringChangeState.New, [], entryPins);
        var responseNode = new NarrativeAuthoringNode(
            "response", null, AuthoringNodeKind.NpcResponse, "Response",
            new AuthoringPoint(0, 0), false, AuthoringChangeState.New, [], responsePins);
        var conditionNode = new NarrativeAuthoringNode(
            "condition", null, AuthoringNodeKind.Condition, "Condition",
            new AuthoringPoint(0, 0), false, AuthoringChangeState.New, [], conditionPins);
        var entry = new NarrativeGraphNodeViewData(entryNode);
        var response = new NarrativeGraphNodeViewData(responseNode);
        var condition = new NarrativeGraphNodeViewData(conditionNode);
        entry.BindAuthoringState(entryNode, true);
        response.BindAuthoringState(responseNode, true);
        condition.BindAuthoringState(conditionNode, true);

        Assert.Equal(
            entry.OutputPins.Single(value => value.PinId == "start").CompatibilityFamily,
            response.InputPins.Single(value => value.PinId == "flow-in").CompatibilityFamily);
        Assert.Equal(
            condition.OutputPins.Single(value => value.PinId == "applies-to").CompatibilityFamily,
            response.InputPins.Single(value => value.PinId == "conditions").CompatibilityFamily);
    }

    [Fact]
    public void ViewModeNodeMovesHaveIndependentLayoutUndoAndRedo()
    {
        var graph = CreateGraph();
        var entry = graph.FindNode("entry")!;
        var response = graph.FindNode("response")!;
        var originalEntry = entry.Location;
        var originalResponse = response.Location;
        var movedEntry = new Point(
            originalEntry.X + 40,
            originalEntry.Y + 20);
        var movedResponse = new Point(
            originalResponse.X + 40,
            originalResponse.Y + 20);

        graph.BeginNodeMove();
        entry.Location = movedEntry;
        response.Location = movedResponse;
        graph.CommitNodeMove();

        Assert.True(graph.IsViewMode);
        Assert.True(graph.CanUndo);
        Assert.False(graph.CanRedo);
        Assert.Equal("Undo Layout", graph.UndoActionLabel);
        Assert.True(graph.Undo());
        Assert.Equal(originalEntry, entry.Location);
        Assert.Equal(originalResponse, response.Location);
        Assert.False(graph.CanUndo);
        Assert.True(graph.CanRedo);

        Assert.True(graph.Redo());
        Assert.Equal(movedEntry, entry.Location);
        Assert.Equal(movedResponse, response.Location);
    }

    [Fact]
    public void ViewHistoryDoesNotConsumeEditHistoryAcrossModeChanges()
    {
        var graph = CreateGraph();
        var response = graph.FindNode("response")!;
        graph.BeginNodeMove();
        response.Location = new Point(
            response.Location.X + 10,
            response.Location.Y);
        graph.CommitNodeMove();
        Assert.True(graph.CanUndo);

        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(
                    node.Location.X,
                    node.Location.Y)));
        var session = new AuthoringSession(document);
        graph.AttachAuthoringSession(session);
        graph.EnterEditMode();

        Assert.False(graph.CanUndo);
        response.Location = new Point(
            response.Location.X + 15,
            response.Location.Y);
        Assert.True(graph.CanUndo);

        graph.EnterViewMode();
        Assert.False(graph.CanUndo);
        graph.EnterEditMode();
        Assert.True(graph.CanUndo);
    }

    [Fact]
    public void AttachingSavedDraftPositionsProtectsThemFromSilentRelayout()
    {
        var graph = CreateGraph();
        var positions = graph.Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            node => new AuthoringPoint(
                node.Location.X,
                node.Location.Y),
            StringComparer.Ordinal);
        var response = positions["response"];
        positions["response"] = new AuthoringPoint(
            response.X + 75,
            response.Y + 30);
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            positions);

        graph.AttachAuthoringSession(new AuthoringSession(document));

        Assert.True(graph.HasManualLayoutChanges);
        Assert.Equal(
            new Point(response.X + 75, response.Y + 30),
            graph.FindNode("response")?.Location);
    }

    [Fact]
    public void RepeatedModeTogglesReuseAuthoringElements()
    {
        var graph = CreateGraph();
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(
                    node.Location.X,
                    node.Location.Y)));
        var session = new AuthoringSession(document);
        graph.AttachAuthoringSession(session);
        var nodeReferences = session.Document.Nodes.ToArray();

        graph.EnterEditMode();
        graph.EnterViewMode();
        graph.EnterEditMode();

        Assert.Equal(nodeReferences.Length, session.Document.Nodes.Count);
        Assert.Equal(nodeReferences, session.Document.Nodes);
        Assert.True(graph.IsEditMode);
    }

    [Fact]
    public void SelectingNewNodeInEditModeUsesDraftDataWithoutSourceCrash()
    {
        var graph = CreateGraph();
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(
                    node.Location.X,
                    node.Location.Y)));
        graph.AttachAuthoringSession(new AuthoringSession(document));
        graph.EnterEditMode();
        graph.SelectPlacementTool(AuthoringNodeKind.NpcResponse);

        var created = graph.PlaceNode(new Point(500, 200));
        graph.SelectedNode = created;
        graph.SelectedDraftDialogueText = "A complete authored response.";

        Assert.NotNull(created);
        Assert.Null(created.Node);
        Assert.Equal("NEW", created.AuthoringMarker);
        Assert.Equal(
            "A complete authored response.",
            graph.SelectedNodeDialogueText);
        Assert.Equal(
            "New NPC Response",
            graph.SelectedNodeTitle);
    }

    [Fact]
    public void ConditionDefinitionWriteBackIsIdempotentAndUndoableOnce()
    {
        var graph = CreateGraph();
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(
                    node.Location.X,
                    node.Location.Y)));
        graph.AttachAuthoringSession(new AuthoringSession(document));
        graph.EnterEditMode();
        graph.SelectPlacementTool(AuthoringNodeKind.Condition);
        var conditionNode = graph.PlaceNode(new Point(500, 200));
        graph.SelectedNode = conditionNode;
        var originalDefinition = graph.SelectedConditionDefinition;
        var replacement = SkyrimConditionLibrary.Default.Definitions.Single(
            definition => definition.Id.Value == "skyrim.quest.stage-done");
        var simulatedBindingWriteBacks = 0;
        graph.PropertyChanged += (_, eventArgs) =>
        {
            if (eventArgs.PropertyName
                    != nameof(graph.SelectedConditionDefinition)
                || simulatedBindingWriteBacks++ >= 4
                || graph.SelectedConditionDefinition is not { } selected)
            {
                return;
            }

            graph.SelectedConditionDefinition = selected;
        };

        graph.SelectedConditionDefinition = replacement;

        Assert.Equal(replacement.Id, graph.SelectedConditionDefinition?.Id);
        Assert.Equal(
            replacement.Category,
            graph.SelectedConditionCategory?.Category);
        Assert.True(graph.Undo());
        Assert.Equal(
            originalDefinition?.Id,
            graph.SelectedConditionDefinition?.Id);
    }

    [Fact]
    public void ExistingResponseIsDirectlyEditableAndKeepsSourceIdentity()
    {
        var graph = CreateGraph();
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(
                    node.Location.X,
                    node.Location.Y)));
        graph.AttachAuthoringSession(new AuthoringSession(document));
        graph.EnterEditMode();
        graph.SelectedNode = graph.FindNode("response");

        Assert.True(graph.CanEditSelectedNode);
        Assert.Equal("Imported / Draft-editable",
            graph.SelectedAuthoringStatus);
        graph.SelectedDraftDialogueText = "Revised imported response.";

        var revised = graph.SelectedNode?.AuthoringNode;
        Assert.Equal("Revised imported response.", revised?.DialogueText);
        Assert.Equal("NpcResponse label", revised?.OriginalDialogueText);
        Assert.Equal("response-source",
            revised?.SourceLinks.Single().Identity);
        Assert.Equal(AuthoringChangeState.Modified, revised?.ChangeState);
        Assert.True(graph.RevertSelectedNode());
        Assert.Equal("NpcResponse label",
            graph.SelectedNode?.AuthoringNode?.DialogueText);
        Assert.True(graph.CanEditSelectedNode);
    }

    [Fact]
    public void DenseGraphSelectionUpdatesOnlyIncidentConnections()
    {
        var graph = CreateDenseGraph(420);
        var propertyChanges = 0;
        foreach (var node in graph.Nodes)
        {
            node.PropertyChanged += (_, _) => propertyChanges++;
        }
        foreach (var connection in graph.Connections)
        {
            connection.PropertyChanged += (_, _) => propertyChanges++;
        }

        graph.SelectedNode = graph.FindNode("node-210");

        Assert.True(graph.UsesDenseGraphRendering);
        Assert.All(
            graph.Nodes,
            node => Assert.Equal(1, node.PresentationOpacity));
        Assert.Equal(
            2,
            graph.Connections.Count(connection =>
                connection.IsSelectedNeighborConnection));
        Assert.InRange(propertyChanges, 1, 10);

        propertyChanges = 0;
        graph.SelectedNode = graph.FindNode("node-211");

        Assert.Equal(
            2,
            graph.Connections.Count(connection =>
                connection.IsSelectedNeighborConnection));
        Assert.InRange(propertyChanges, 1, 10);

        graph.ToggleLegendFocus(NarrativeGraphCategory.Condition);
        Assert.Contains(
            graph.Nodes,
            node => node.PresentationOpacity < 1);
    }

    [Fact]
    public void DenseGraphsChooseCompactInitialLayout()
    {
        var graph = CreateDenseGraph(420);
        var width = graph.Nodes.Max(node => node.Location.X)
            - graph.Nodes.Min(node => node.Location.X) + 220;
        var height = graph.Nodes.Max(node => node.Location.Y)
            - graph.Nodes.Min(node => node.Location.Y) + 130;

        Assert.Equal(
            NarrativeGraphLayoutMode.Compact,
            graph.SelectedLayoutMode);
        Assert.InRange(
            Math.Max(width / height, height / width),
            1,
            3.9);
    }

    [Fact]
    public void SemanticZoomOnlyActivatesForDenseGraphsAtOverviewScale()
    {
        var dense = CreateDenseGraph(420);
        dense.ViewportZoom = 0.36;
        Assert.False(dense.UsesSemanticZoomOverview);
        Assert.Equal(
            NarrativeGraphConnectionZoomTier.Detailed,
            dense.ConnectionZoomTier);

        dense.ViewportZoom = 0.35;
        Assert.True(dense.UsesSemanticZoomOverview);
        Assert.False(dense.UsesExtremeSemanticZoomOverview);
        Assert.Equal(
            NarrativeGraphConnectionZoomTier.Overview,
            dense.ConnectionZoomTier);

        dense.ViewportZoom = 0.16;
        Assert.True(dense.UsesExtremeSemanticZoomOverview);
        Assert.Equal(
            NarrativeGraphConnectionZoomTier.Extreme,
            dense.ConnectionZoomTier);

        var ordinary = CreateGraph();
        ordinary.ViewportZoom = 0.1;
        Assert.False(ordinary.UsesSemanticZoomOverview);
        Assert.False(ordinary.UsesExtremeSemanticZoomOverview);
    }

    [Fact]
    public void CompactLayoutAttachesConditionBelowGatedNode()
    {
        var quest = Source("condition-layout-quest");
        var topology = MinimalTopology(quest);
        var projection = new SkyrimNarrativeProjection(
            quest.Identifier,
            [
                Node("response", SkyrimNarrativeNodeKind.NpcResponse, quest),
                Node("gate", SkyrimNarrativeNodeKind.ConditionGate, quest),
            ],
            [
                new SkyrimNarrativeConnection(
                    "gate-response",
                    "gate",
                    "response",
                    kind: SkyrimNarrativeConnectionKind.Gate),
            ],
            [],
            true);
        var graph = new NarrativeGraphViewData(projection, topology)
        {
            SelectedLayoutMode = NarrativeGraphLayoutMode.Compact,
        };
        graph.ApplySelectedLayout();

        var response = graph.FindNode("response")!;
        var gate = graph.FindNode("gate")!;
        Assert.Equal(response.Location.X + 40, gate.Location.X);
        Assert.True(gate.Location.Y > response.Location.Y);
    }

    [Fact]
    public void CompactLayoutKeepsFlowCycleInOneRank()
    {
        var quest = Source("cycle-layout-quest");
        var topology = MinimalTopology(quest);
        var projection = new SkyrimNarrativeProjection(
            quest.Identifier,
            [
                Node("first", SkyrimNarrativeNodeKind.NpcResponse, quest),
                Node("second", SkyrimNarrativeNodeKind.PlayerChoice, quest),
            ],
            [
                new SkyrimNarrativeConnection("forward", "first", "second"),
                new SkyrimNarrativeConnection("return", "second", "first"),
            ],
            [],
            true);
        var graph = new NarrativeGraphViewData(projection, topology)
        {
            SelectedLayoutMode = NarrativeGraphLayoutMode.Compact,
        };
        graph.ApplySelectedLayout();

        Assert.Equal(
            graph.FindNode("first")!.Location.X,
            graph.FindNode("second")!.Location.X);
    }

    [Fact]
    public void RelayoutIsOneUndoableViewAction()
    {
        var graph = CreateGraph();
        var original = graph.Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            node => node.Location,
            StringComparer.Ordinal);
        graph.SelectedLayoutMode = NarrativeGraphLayoutMode.Compact;

        Assert.True(graph.ApplySelectedLayout());
        Assert.True(graph.CanUndo);
        Assert.True(graph.Undo());
        Assert.All(graph.Nodes, node => Assert.Equal(
            original[node.ProjectionIdentifier],
            node.Location));
    }

    [Fact]
    public void RelayoutIsOneUndoableEditAction()
    {
        var graph = CreateGraph();
        var original = graph.Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            node => node.Location,
            StringComparer.Ordinal);
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Generated.esp",
            null,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(
                    node.Location.X,
                    node.Location.Y)));
        graph.AttachAuthoringSession(new AuthoringSession(document));
        graph.EnterEditMode();
        graph.SelectedLayoutMode = NarrativeGraphLayoutMode.Compact;

        Assert.True(graph.ApplySelectedLayout());
        Assert.True(graph.IsAuthoringDocumentDirty);
        Assert.True(graph.Undo());
        Assert.False(graph.CanUndo);
        Assert.All(graph.Nodes, node => Assert.Equal(
            original[node.ProjectionIdentifier],
            node.Location));
    }

    [Fact]
    public void QuestStageSelectorFocusesReferencedStageContext()
    {
        var graph = CreateQuestStageGraph();

        Assert.True(graph.HasQuestStageCategory);
        Assert.Equal(
            ["Quest Stage: All", "Quest Stage: 50", "Quest Stage: 100"],
            graph.QuestStageFocusOptions.Select(option =>
                option.DisplayLabel));
        Assert.Equal(
            "Quest Stage: 50",
            graph.QuestStageFocusOptions.Single(option =>
                option.StageNumber == 50).ToString());

        graph.SelectedQuestStageFocus =
            graph.QuestStageFocusOptions.Single(option =>
                option.StageNumber == 50);

        Assert.True(graph.IsQuestStageFocusActive);
        Assert.True(graph.HasLegendFocus);
        Assert.Equal("QUEST STAGE 50", graph.ActiveQuestStageFilterLabel);
        Assert.Equal(1, graph.FindNode("gate-50")?.PresentationOpacity);
        Assert.Equal(1, graph.FindNode("response-50")?.PresentationOpacity);
        Assert.True(
            graph.FindNode("gate-100")?.PresentationOpacity < 1);

        graph.ClearLegendFocus();

        Assert.False(graph.IsQuestStageFocusActive);
        Assert.Equal(
            QuestStageFocusOption.AllStages,
            graph.SelectedQuestStageFocus);
        Assert.All(
            graph.Nodes,
            node => Assert.Equal(1, node.PresentationOpacity));
    }

    private static NarrativeGraphViewData CreateGraph()
    {
        var quest = Source("quest");
        var entry = Source("entry-source");
        var response = Source("response-source");
        var condition = Source("condition-source");
        var terminal = Source("terminal-source");
        var topology = new SkyrimQuestTopology(
            quest.Identifier,
            [
                new SkyrimTopologyElement(
                    quest,
                    SkyrimTopologyElementKind.Quest,
                    "Test Quest"),
                new SkyrimTopologyElement(
                    entry,
                    SkyrimTopologyElementKind.DialogueBranch,
                    "Entry"),
                new SkyrimTopologyElement(
                    response,
                    SkyrimTopologyElementKind.DialogueInfo,
                    "Response"),
                new SkyrimTopologyElement(
                    condition,
                    SkyrimTopologyElementKind.Condition,
                    "Condition"),
                new SkyrimTopologyElement(
                    terminal,
                    SkyrimTopologyElementKind.DialogueTopic,
                    "End"),
            ],
            [],
            new SkyrimQuestTopologyCompleteness(
                true,
                "Generated test topology",
                []),
            []);
        var projection = new SkyrimNarrativeProjection(
            quest.Identifier,
            [
                Node(
                    "entry",
                    SkyrimNarrativeNodeKind.DialogueEntry,
                    entry),
                Node(
                    "response",
                    SkyrimNarrativeNodeKind.NpcResponse,
                    response),
                Node(
                    "condition",
                    SkyrimNarrativeNodeKind.ConditionGate,
                    condition),
                Node(
                    "terminal",
                    SkyrimNarrativeNodeKind.Terminal,
                    terminal),
            ],
            [
                new SkyrimNarrativeConnection(
                    "entry-response",
                    "entry",
                    "response"),
                new SkyrimNarrativeConnection(
                    "response-terminal",
                    "response",
                    "terminal"),
            ],
            [],
            true);

        return new NarrativeGraphViewData(projection, topology);
    }

    private static NarrativeGraphViewData CreateDenseGraph(int nodeCount)
    {
        var quest = Source("dense-quest");
        var topology = new SkyrimQuestTopology(
            quest.Identifier,
            [
                new SkyrimTopologyElement(
                    quest,
                    SkyrimTopologyElementKind.Quest,
                    "Dense Test Quest"),
            ],
            [],
            new SkyrimQuestTopologyCompleteness(
                true,
                "Generated dense topology",
                []),
            []);
        var nodes = Enumerable.Range(0, nodeCount)
            .Select(index => Node(
                $"node-{index}",
                index % 5 == 0
                    ? SkyrimNarrativeNodeKind.ConditionGate
                    : SkyrimNarrativeNodeKind.NpcResponse,
                quest))
            .ToArray();
        var connections = Enumerable.Range(0, nodeCount - 1)
            .Select(index => new SkyrimNarrativeConnection(
                $"connection-{index}",
                $"node-{index}",
                $"node-{index + 1}"))
            .ToArray();
        var projection = new SkyrimNarrativeProjection(
            quest.Identifier,
            nodes,
            connections,
            [],
            true);

        return new NarrativeGraphViewData(projection, topology);
    }

    private static NarrativeGraphViewData CreateQuestStageGraph()
    {
        var quest = Source("stage-quest");
        var stage50 = Source("stage-quest/stage/50/0");
        var stage100 = Source("stage-quest/stage/100/1");
        var condition50 = Source("condition-50");
        var condition100 = Source("condition-100");
        var topology = new SkyrimQuestTopology(
            quest.Identifier,
            [
                new SkyrimTopologyElement(
                    quest,
                    SkyrimTopologyElementKind.Quest,
                    "Stage Test Quest"),
                new SkyrimTopologyElement(
                    stage50,
                    SkyrimTopologyElementKind.Stage,
                    "Stage 50",
                    new Dictionary<string, string>
                    {
                        ["StageNumber"] = "50",
                    }),
                new SkyrimTopologyElement(
                    stage100,
                    SkyrimTopologyElementKind.Stage,
                    "Stage 100",
                    new Dictionary<string, string>
                    {
                        ["StageNumber"] = "100",
                    }),
                new SkyrimTopologyElement(
                    condition50,
                    SkyrimTopologyElementKind.Condition,
                    "GetStage >= 50",
                    new Dictionary<string, string>
                    {
                        ["Function"] = "GetStage",
                        ["ComparisonValueRaw"] = "50.000",
                    }),
                new SkyrimTopologyElement(
                    condition100,
                    SkyrimTopologyElementKind.Condition,
                    "GetStageDone 100",
                    new Dictionary<string, string>
                    {
                        ["Function"] = "GetStageDone",
                        ["Parameter2Raw"] = "100",
                    }),
            ],
            [],
            new SkyrimQuestTopologyCompleteness(
                true,
                "Generated stage topology",
                []),
            []);
        var response50 = Node(
            "response-50",
            SkyrimNarrativeNodeKind.NpcResponse,
            quest);
        var gate50 = new SkyrimNarrativeNode(
            "gate-50",
            SkyrimNarrativeNodeKind.ConditionGate,
            "Stage 50 condition",
            [condition50],
            SkyrimNarrativeSourceState.Resolved);
        var response100 = Node(
            "response-100",
            SkyrimNarrativeNodeKind.NpcResponse,
            quest);
        var gate100 = new SkyrimNarrativeNode(
            "gate-100",
            SkyrimNarrativeNodeKind.ConditionGate,
            "Stage 100 condition",
            [condition100],
            SkyrimNarrativeSourceState.Resolved);
        var projection = new SkyrimNarrativeProjection(
            quest.Identifier,
            [response50, gate50, response100, gate100],
            [
                new SkyrimNarrativeConnection(
                    "stage-50-flow",
                    "gate-50",
                    "response-50"),
                new SkyrimNarrativeConnection(
                    "stage-100-flow",
                    "gate-100",
                    "response-100"),
            ],
            [],
            true);

        return new NarrativeGraphViewData(projection, topology);
    }

    private static SkyrimQuestTopology MinimalTopology(
        SkyrimTopologySourceIdentity quest) =>
        new(
            quest.Identifier,
            [
                new SkyrimTopologyElement(
                    quest,
                    SkyrimTopologyElementKind.Quest,
                    "Layout Test Quest"),
            ],
            [],
            new SkyrimQuestTopologyCompleteness(
                true,
                "Generated layout topology",
                []),
            []);

    [Fact]
    public void LargeChoiceMenuUsesBoundedViewportAndStableRouteBuckets()
    {
        var identity = Source("large-menu-quest");
        var choices = Enumerable.Range(0, 543)
            .Select(index => new SkyrimDialogueMenuChoiceProjection(
                $"choice:{index:D3}",
                index,
                $"Choice {index + 1}",
                "Prompt"))
            .ToArray();
        var projection = new SkyrimNarrativeProjection(
            identity.Identifier,
            [
                Node("presenter", SkyrimNarrativeNodeKind.NpcResponse, identity),
                Node("menu", SkyrimNarrativeNodeKind.DialogueMenu, identity),
                .. choices.Select(choice => Node(
                    choice.ChoiceNodeIdentifier,
                    SkyrimNarrativeNodeKind.PlayerChoice,
                    identity)),
            ],
            new[]
            {
                new SkyrimNarrativeConnection(
                    "present-menu",
                    "presenter",
                    "menu"),
            }.Concat(choices.Select((choice, index) =>
                new SkyrimNarrativeConnection(
                    $"return:{index:D3}",
                    choice.ChoiceNodeIdentifier,
                    "menu",
                    kind: SkyrimNarrativeConnectionKind.MenuReturn))),
            [],
            true,
            [
                new SkyrimDialogueMenuProjection(
                    "menu",
                    "presenter",
                    choices,
                    SkyrimDialogueMenuOrderStatus.Proven,
                    "Source order"),
            ]);

        var graph = new NarrativeGraphViewData(
            projection,
            MinimalTopology(identity));
        var menu = graph.FindNode("menu")!;

        Assert.True(menu.UsesVirtualChoiceStack);
        Assert.Equal(543, menu.MenuChoiceCount);
        Assert.Equal(12, menu.ChoiceRouteBuckets.Count);
        Assert.Equal(1, menu.ChoiceRouteBuckets[0].FirstChoiceNumber);
        Assert.Equal(543, menu.ChoiceRouteBuckets[^1].LastChoiceNumber);
        Assert.Equal(
            92 + NarrativeGraphNodeViewData.VirtualChoiceViewportHeight,
            menu.MinimapHeight);
        Assert.Equal(12, menu.MenuChoices.Select(row => row.Anchor)
            .Distinct().Count());
        Assert.All(menu.MenuChoices, row => Assert.True(row.HasValidAnchor));

        graph.UpdateViewport(
            new Rect(menu.Location, new Size(900, 900)),
            NarrativeGraphConnectionZoomTier.Detailed);

        Assert.DoesNotContain(
            graph.RealizedNodes,
            node => node.IsEmbeddedChoice && !node.IsGraphVisible);
        Assert.True(graph.SimplifiedConnections.Count(connection =>
            connection.LogicalConnectionIdentifiers.Any(identifier =>
                identifier.StartsWith("return:", StringComparison.Ordinal)))
            <= 12);
        Assert.Equal(544, graph.Connections.Count);

        graph.UpdateViewport(
            new Rect(menu.Location, new Size(900, 900)),
            NarrativeGraphConnectionZoomTier.Overview);

        var routeVisuals = graph.SimplifiedConnections.Where(connection =>
                connection.LogicalConnectionIdentifiers.Any(identifier =>
                    identifier.StartsWith("return:", StringComparison.Ordinal)))
            .ToArray();
        Assert.True(routeVisuals.Length <= 12);
        Assert.All(routeVisuals, route => Assert.InRange(
            route.Source.Y,
            menu.Location.Y,
            menu.Location.Y + 72));
        Assert.Equal(
            543,
            routeVisuals.SelectMany(route =>
                    route.LogicalConnectionIdentifiers)
                .Count(identifier => identifier.StartsWith(
                    "return:",
                    StringComparison.Ordinal)));
    }

    [Fact]
    public void ViewportRealizationPreservesLogicalGraphAndPinsFocusedTarget()
    {
        var identity = Source("realization-quest");
        var nodes = Enumerable.Range(0, 100)
            .Select(index => Node(
                $"node:{index:D3}",
                SkyrimNarrativeNodeKind.NpcResponse,
                identity))
            .ToArray();
        var projection = new SkyrimNarrativeProjection(
            identity.Identifier,
            nodes,
            Enumerable.Range(0, 99).Select(index =>
                new SkyrimNarrativeConnection(
                    $"flow:{index:D3}",
                    $"node:{index:D3}",
                    $"node:{index + 1:D3}")),
            [],
            true);
        var graph = new NarrativeGraphViewData(
            projection,
            MinimalTopology(identity));
        for (var index = 0; index < graph.Nodes.Count; index++)
        {
            graph.Nodes[index].Location = new Point(index * 1000, 0);
        }

        graph.UpdateViewport(
            new Rect(0, 0, 800, 600),
            NarrativeGraphConnectionZoomTier.Detailed);

        Assert.Equal(100, graph.Nodes.Count);
        Assert.Equal(99, graph.Connections.Count);
        Assert.True(graph.RealizedNodes.Count < graph.Nodes.Count);
        Assert.DoesNotContain(graph.Nodes[^1], graph.RealizedNodes);

        graph.EnsureNodeRealized(graph.Nodes[^1]);

        Assert.Contains(graph.Nodes[^1], graph.RealizedNodes);
    }

    [Fact]
    public void ViewportRealizationUsesSimplifiedCrossingEdgesAndOmitsRemoteEdges()
    {
        var identity = Source("realization-edges-quest");
        var projection = new SkyrimNarrativeProjection(
            identity.Identifier,
            [
                Node("near", SkyrimNarrativeNodeKind.NpcResponse, identity),
                Node("remote-target", SkyrimNarrativeNodeKind.NpcResponse, identity),
                Node("remote-source", SkyrimNarrativeNodeKind.NpcResponse, identity),
                Node("remote-end", SkyrimNarrativeNodeKind.NpcResponse, identity),
            ],
            [
                new SkyrimNarrativeConnection("crossing", "near", "remote-target"),
                new SkyrimNarrativeConnection("offscreen", "remote-source", "remote-end"),
            ],
            [],
            true);
        var graph = new NarrativeGraphViewData(
            projection,
            MinimalTopology(identity));
        graph.FindNode("near")!.Location = new Point(0, 0);
        graph.FindNode("remote-target")!.Location = new Point(4000, 0);
        graph.FindNode("remote-source")!.Location = new Point(4000, 5000);
        graph.FindNode("remote-end")!.Location = new Point(5000, 5000);

        graph.UpdateViewport(
            new Rect(0, 0, 800, 600),
            NarrativeGraphConnectionZoomTier.Detailed);

        Assert.Empty(graph.RealizedConnections);
        Assert.Contains(
            graph.SimplifiedConnections,
            connection => connection.LogicalConnectionIdentifiers.Contains(
                "crossing"));
        Assert.DoesNotContain(
            graph.SimplifiedConnections,
            connection => connection.LogicalConnectionIdentifiers.Contains(
                "offscreen"));
        Assert.Equal(2, graph.Connections.Count);

        graph.UpdateViewport(
            new Rect(0, 0, 800, 600),
            NarrativeGraphConnectionZoomTier.Overview);

        Assert.True(graph.FindNode("near")!.IsOverviewPresentation);
    }

    [Fact]
    public void ExtremeZoomRetainsFlowSkeletonAndRestoresSelectedSecondaryEdges()
    {
        var identity = Source("extreme-edges-quest");
        var projection = new SkyrimNarrativeProjection(
            identity.Identifier,
            [
                Node("entry", SkyrimNarrativeNodeKind.DialogueEntry, identity),
                Node("response", SkyrimNarrativeNodeKind.NpcResponse, identity),
                Node("condition", SkyrimNarrativeNodeKind.ConditionGate, identity),
                Node("scene", SkyrimNarrativeNodeKind.SceneTransition, identity),
                Node("unresolved", SkyrimNarrativeNodeKind.Unresolved, identity),
                Node("terminal", SkyrimNarrativeNodeKind.Terminal, identity),
            ],
            [
                new SkyrimNarrativeConnection("flow", "entry", "response"),
                new SkyrimNarrativeConnection(
                    "gate", "condition", "response",
                    kind: SkyrimNarrativeConnectionKind.Gate),
                new SkyrimNarrativeConnection(
                    "scene-edge", "response", "scene",
                    kind: SkyrimNarrativeConnectionKind.Scene),
                new SkyrimNarrativeConnection(
                    "unresolved-edge", "response", "unresolved",
                    kind: SkyrimNarrativeConnectionKind.Unresolved),
                new SkyrimNarrativeConnection(
                    "return", "response", "entry",
                    kind: SkyrimNarrativeConnectionKind.ReturnOrLink),
                new SkyrimNarrativeConnection("ending", "response", "terminal"),
            ],
            [],
            true);
        var graph = new NarrativeGraphViewData(
            projection,
            MinimalTopology(identity));
        for (var index = 0; index < graph.Nodes.Count; index++)
        {
            graph.Nodes[index].Location = new Point((index % 3) * 320,
                (index / 3) * 180);
        }

        graph.UpdateViewport(
            new Rect(-100, -100, 1200, 800),
            NarrativeGraphConnectionZoomTier.Extreme);

        var skeletonIds = graph.SimplifiedConnections
            .SelectMany(connection => connection.LogicalConnectionIdentifiers)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("flow", skeletonIds);
        Assert.Contains("ending", skeletonIds);
        Assert.DoesNotContain("gate", skeletonIds);
        Assert.DoesNotContain("scene-edge", skeletonIds);
        Assert.DoesNotContain("unresolved-edge", skeletonIds);
        Assert.DoesNotContain("return", skeletonIds);

        graph.SelectedNode = graph.FindNode("response");

        var selectedIds = graph.SimplifiedConnections
            .SelectMany(connection => connection.LogicalConnectionIdentifiers)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("gate", selectedIds);
        Assert.Contains("scene-edge", selectedIds);
        Assert.Contains("unresolved-edge", selectedIds);
        Assert.Contains("return", selectedIds);
    }

    private static SkyrimNarrativeNode Node(
        string identifier,
        SkyrimNarrativeNodeKind kind,
        SkyrimTopologySourceIdentity source) =>
        new(
            identifier,
            kind,
            $"{kind} label",
            [source],
            SkyrimNarrativeSourceState.Resolved);

    private static SkyrimTopologySourceIdentity Source(string identifier) =>
        new(
            identifier,
            "Generated.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
}
