using System.IO;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class DraftNarrativeGraphViewDataTests
{
    [Fact]
    public void DraftGraphExposesSynchronizedViewAndEditModeState()
    {
        var session = Session();
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);

        Assert.True(viewData.IsEditMode);
        Assert.False(viewData.IsViewMode);
        Assert.Same(session, viewData.AuthoringSession);

        session.EnterViewMode();

        Assert.False(viewData.IsEditMode);
        Assert.True(viewData.IsViewMode);
        Assert.Equal(GraphInteractionMode.View, viewData.InteractionMode);
    }

    [Fact]
    public void DraftGraphToolbarStateReflectsAuthoringCategoriesAndFocus()
    {
        var session = Session();
        session.CreateNode(AuthoringNodeKind.DialogueEntry,
            new AuthoringPoint(0, 0));
        session.CreateNode(AuthoringNodeKind.Condition,
            new AuthoringPoint(300, 0));
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);

        Assert.True(viewData.HasDialogueCategory);
        Assert.True(viewData.HasConditionCategory);
        Assert.True(viewData.CanFocusEntryPoints);
        Assert.False(viewData.HasLegendFocus);

        viewData.ToggleLegendFocus(NarrativeGraphCategory.Condition);

        Assert.True(viewData.IsConditionFocusActive);
        Assert.True(viewData.HasLegendFocus);
        Assert.False(viewData.IsDialogueFocusActive);

        viewData.ClearLegendFocus();
        Assert.False(viewData.HasLegendFocus);
    }

    [Fact]
    public void DraftDenseGraphPublishesConnectionZoomTierChanges()
    {
        var session = Session();
        for (var index = 0; index < 40; index++)
        {
            session.CreateNode(
                AuthoringNodeKind.NpcResponse,
                new AuthoringPoint(index * 20, 0));
        }
        var viewData = new DraftNarrativeGraphViewData(
            session.Document,
            session);
        var changes = new List<string?>();
        viewData.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewData.ViewportZoom = 0.28;

        Assert.Equal(
            NarrativeGraphConnectionZoomTier.Overview,
            viewData.ConnectionZoomTier);
        Assert.Contains(nameof(viewData.UsesSemanticZoomOverview), changes);
        Assert.Contains(nameof(viewData.ConnectionZoomTier), changes);

        changes.Clear();
        viewData.ViewportZoom = 0.16;

        Assert.Equal(
            NarrativeGraphConnectionZoomTier.Extreme,
            viewData.ConnectionZoomTier);
        Assert.Contains(nameof(viewData.UsesExtremeSemanticZoomOverview), changes);
        Assert.Contains(nameof(viewData.ConnectionZoomTier), changes);
    }

    [Fact]
    public void DraftNewQuestWithoutDialogueExposesValidEmptyGraph()
    {
        var questId = AuthoringQuestId.Create();
        var document = new NarrativeAuthoringDocument(
            "draft", "test.adapter", "Test.esp", null, null, null,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, [], [],
            authoringQuestId: questId,
            origin: AuthoringQuestOrigin.NewQuest,
            pluginBenchProjectId: "project",
            pluginBenchManifestPath: Path.Combine(Path.GetTempPath(), "project.json"),
            pluginBenchBaselineRelativePath: "Source/Test.esp",
            authoringKey: "DraftQuest");

        var viewData = new DraftNarrativeGraphViewData(document);

        Assert.True(viewData.IsEmpty);
        Assert.Empty(viewData.Nodes);
        Assert.Empty(viewData.Connections);
        Assert.Contains("valid", viewData.EmptyMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DraftConversationMembershipRemainsNodeMetadataWithoutContainers()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Conversation region",
            new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional,
            DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry,
            new AuthoringPoint(240, 180));
        var response = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(520, 180));
        session.CreateConnection(
            conversation.Node.AuthoringNodeId,
            "start",
            response.AuthoringNodeId,
            "flow-in");

        var viewData = new DraftNarrativeGraphViewData(
            session.Document,
            session);

        var regionKey = Assert.Single(viewData.Nodes.Select(node =>
            node.RegionKey).Distinct());
        Assert.False(string.IsNullOrWhiteSpace(regionKey));
        var context = AuthoringConversationContextPresentation.Build(
            viewData.Projection,
            session.Document);
        Assert.Equal("Conversation region",
            Assert.Single(context.Regions).DisplayLabel);
        Assert.Single(viewData.Connections);
    }

    [Fact]
    public void NodeSelectionImmediatelyDrivesInspectorSelection()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Conversation region",
            new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional,
            DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry,
            new AuthoringPoint(240, 180));
        var response = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(520, 180));
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var node = viewData.Nodes.Single(value =>
            value.ProjectionIdentifier == response.AuthoringNodeId);

        viewData.SelectedNodes.Add(node);

        Assert.Same(node, viewData.SelectedNode);
        Assert.Same(node, viewData.SelectedGraphItem);
    }

    [Fact]
    public void ClearingNodeSelectionClearsInspectorSelection()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Conversation region",
            new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional,
            DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry,
            new AuthoringPoint(240, 180));
        var response = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(520, 180));
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var node = viewData.Nodes.Single(value =>
            value.ProjectionIdentifier == response.AuthoringNodeId);
        viewData.SelectedNodes.Add(node);

        viewData.SelectedNodes.Clear();

        Assert.Null(viewData.SelectedNode);
        Assert.Null(viewData.SelectedGraphItem);
    }

    [Fact]
    public void PlacingFirstNodeCreatesAuthoritativeConversationAndSupportsUndoRedo()
    {
        var document = CreateDocument();
        var session = new AuthoringSession(document);
        session.EnterEditMode();
        var viewData = new DraftNarrativeGraphViewData(document, session);
        viewData.SelectPlacementTool(AuthoringNodeKind.DialogueEntry);

        var placed = viewData.PlaceNode(new System.Windows.Point(40, 50));

        Assert.NotNull(placed);
        var conversation = Assert.Single(session.Document.NarrativeFlow.Conversations);
        var node = Assert.Single(session.Document.Nodes);
        Assert.Contains(node.AuthoringNodeId, conversation.OrderedNodeIds);
        Assert.True(viewData.Undo());
        Assert.Empty(session.Document.Nodes);
        Assert.True(viewData.Redo());
        Assert.Equal(node.AuthoringNodeId, Assert.Single(session.Document.Nodes).AuthoringNodeId);
        Assert.Equal(conversation.ConversationId,
            Assert.Single(session.Document.NarrativeFlow.Conversations).ConversationId);
    }

    [Fact]
    public void MenuBuildsCompoundRowsAndChoiceStacksToggleRawNodes()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Menu", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId, new AuthoringPoint(300, 0));
        var choice = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);

        var menuNode = Assert.Single(viewData.Nodes,
            node => node.IsDialogueMenu);
        var row = Assert.Single(menuNode.MenuChoices);

        Assert.Equal(choice.AuthoringNodeId,
            row.Node.ProjectionIdentifier);
        Assert.False(row.Node.IsGraphVisible);
        viewData.ShowChoiceStacks = false;
        Assert.True(row.Node.IsGraphVisible);
    }

    [Fact]
    public void ChoiceRouteLeavesEachNpcResponseAsItsOwnInfoBundle()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Exchange",
            new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional,
            DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry,
            new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId,
            new AuthoringPoint(300, 0));
        var choice = session.CreateDialogueMenuChoice(
            menu.MenuId,
            new AuthoringPoint(600, 0));
        var target = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(900, 0));
        var response = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(1200, 0));
        session.UpdateNode(
            choice.AuthoringNodeId,
            "Ask where Alduin's Wall is.",
            choice.AuthorNote,
            choice.TitleOverride,
            choice.TerminalKind,
            choice.Condition);
        session.CreateConnection(
            choice.AuthoringNodeId,
            "selected-path",
            target.AuthoringNodeId,
            "flow-in");
        session.CreateConnection(
            target.AuthoringNodeId,
            "continue",
            response.AuthoringNodeId,
            "flow-in");

        var projection = new AuthoringNarrativeProjectionService().Project(
            session.Document);
        var context = AuthoringConversationContextPresentation.Build(
            projection,
            session.Document);
        var exchange = NarrativeGraphExchangeAssembler.Build(
            projection,
            session.Document,
            context).Exchanges.Single(value =>
            value.AnchorNodeIdentifier == target.AuthoringNodeId);

        Assert.Equal(
            projection.Nodes.Single(node => node.NodeId
                == target.AuthoringNodeId).DisplayLabel,
            exchange.HeaderText);
        Assert.Contains(target.AuthoringNodeId,
            exchange.MemberNodeIdentifiers);
        Assert.DoesNotContain(response.AuthoringNodeId,
            exchange.MemberNodeIdentifiers);
        Assert.DoesNotContain(choice.AuthoringNodeId,
            exchange.MemberNodeIdentifiers);
    }

    [Fact]
    public void ConvergingChoicesShareOneExchangeWithoutDuplicatingNodes()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Convergence",
            new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional,
            DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry,
            new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId,
            new AuthoringPoint(300, 0));
        var first = session.CreateDialogueMenuChoice(
            menu.MenuId,
            new AuthoringPoint(600, 0));
        var second = session.CreateDialogueMenuChoice(
            menu.MenuId,
            new AuthoringPoint(600, 120));
        var target = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(900, 0));
        session.CreateConnection(first.AuthoringNodeId, "selected-path",
            target.AuthoringNodeId, "flow-in");
        session.CreateConnection(second.AuthoringNodeId, "selected-path",
            target.AuthoringNodeId, "flow-in");

        var projection = new AuthoringNarrativeProjectionService().Project(
            session.Document);
        var context = AuthoringConversationContextPresentation.Build(
            projection,
            session.Document);
        var exchanges = NarrativeGraphExchangeAssembler.Build(
            projection,
            session.Document,
            context).Exchanges.Where(value =>
            value.AnchorNodeIdentifier == target.AuthoringNodeId).ToArray();

        Assert.Single(exchanges);
        Assert.Equal(
            projection.Nodes.Single(node => node.NodeId
                == target.AuthoringNodeId).DisplayLabel,
            exchanges[0].HeaderText);
        Assert.Equal(1, exchanges[0].MemberNodeIdentifiers.Count(value =>
            value == target.AuthoringNodeId));
    }

    [Fact]
    public void ExchangeHydrationPreservesPositionsAndApplyLayoutIsOneUndoBatch()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Layout",
            new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional,
            DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry,
            new AuthoringPoint(840, 620));
        var response = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(120, 80));
        session.CreateConnection(
            conversation.Node.AuthoringNodeId,
            "start",
            response.AuthoringNodeId,
            "flow-in");
        var beforePositions = session.Document.Nodes.ToDictionary(
            node => node.AuthoringNodeId,
            node => node.Position,
            StringComparer.Ordinal);
        var beforeIds = beforePositions.Keys.Order(StringComparer.Ordinal)
            .ToArray();

        var viewData = new DraftNarrativeGraphViewData(
            session.Document,
            session);

        Assert.All(viewData.Nodes, node => Assert.Equal(
            beforePositions[node.ProjectionIdentifier],
            new AuthoringPoint(node.Location.X, node.Location.Y)));
        Assert.True(viewData.ApplySelectedLayout());
        Assert.True(viewData.Undo());
        Assert.Equal(beforeIds, session.Document.Nodes
            .Select(node => node.AuthoringNodeId)
            .Order(StringComparer.Ordinal));
        Assert.All(session.Document.Nodes, node => Assert.Equal(
            beforePositions[node.AuthoringNodeId],
            node.Position));
    }

    [Fact]
    public void PlayerChoiceInspectorEditsLifecycleAndOrderThroughSession()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Inspector", new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId, new AuthoringPoint(300, 0));
        var first = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        var second = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 120));
        var viewData = new DraftNarrativeGraphViewData(session.Document, session)
        {
            SelectedNode = null,
        };
        viewData.SelectedNode = viewData.Nodes.Single(node =>
            node.ProjectionIdentifier == first.AuthoringNodeId);

        Assert.True(viewData.IsSelectedPlayerChoiceNode);
        Assert.False(viewData.IsSelectedNpcResponseNode);
        Assert.True(viewData.CanMoveSelectedChoiceDown);
        viewData.SelectedDraftDialogueText = "Ask about the missing captain.";
        viewData.SelectedChoiceReofferPolicy = NarrativeFlowDisplayText.Find(
            viewData.ChoiceReofferPolicies,
            DialogueChoiceReofferPolicy.HideAfterSelection);
        viewData.SelectedChoiceAvailabilityMatch = NarrativeFlowDisplayText.Find(
            viewData.ChoiceAvailabilityMatches,
            AvailabilityMatchKind.AnyOf);
        viewData.SelectedChoiceAuthorNote = "One-time investigative option.";
        Assert.True(viewData.MoveSelectedChoiceDown());

        var restoredMenu = Assert.Single(session.Document.NarrativeFlow.DialogueMenus);
        var restored = restoredMenu.Choices[1];
        Assert.Equal(first.AuthoringNodeId, restored.ChoiceNodeId);
        Assert.Equal(second.AuthoringNodeId, restoredMenu.Choices[0].ChoiceNodeId);
        Assert.Equal(DialogueChoiceReofferPolicy.HideAfterSelection,
            restored.ReofferPolicy);
        Assert.Equal(AvailabilityMatchKind.AnyOf, restored.AvailabilityMatch);
        Assert.Equal("One-time investigative option.", restored.AuthorNote);
        Assert.Equal("Ask about the missing captain.",
            session.Document.FindNode(first.AuthoringNodeId)?.DialogueText);
    }

    [Fact]
    public void ChoiceRowPreviewSelectsUnderlyingLifecycleWithoutPersistingIt()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Preview", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId, new AuthoringPoint(300, 0));
        var choice = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        session.CreateConnection(choice.AuthoringNodeId, "selected-path",
            menu.MenuNodeId, "return-to-menu");
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var before = serializer.Serialize(session.Document);

        viewData.BeginChoicePreview(menu.MenuId);
        var result = viewData.PreviewChoice(choice.AuthoringNodeId);

        Assert.Equal(DialogueChoicePreviewTraversalStatus.Completed,
            result?.Status);
        Assert.True(Assert.Single(viewData.Nodes.Single(node =>
            node.IsDialogueMenu).MenuChoices).IsVisited);
        Assert.Equal(before, serializer.Serialize(session.Document));
    }

    [Fact]
    public void CompoundChoiceConnectionUsesStableSelectedPathPin()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Menu", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId, new AuthoringPoint(300, 0));
        var choice = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        session.CreateConnection(choice.AuthoringNodeId, "selected-path",
            menu.MenuNodeId, "return-to-menu");
        session.EnterViewMode();
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var row = Assert.Single(viewData.Nodes.Single(node =>
            node.IsDialogueMenu).MenuChoices);
        var endpoint = Assert.Single(viewData.Connections).SourceEndpoint;
        var pin = Assert.Single(row.OutputPins);
        var rowAnchor = new System.Windows.Point(425, 175);

        row.Anchor = rowAnchor;

        Assert.Equal(rowAnchor, endpoint.Anchor);
        Assert.Same(pin, endpoint.Pin);
        Assert.True(endpoint.UsesPinAnchor);
        Assert.Equal(AuthoringPinSemantic.SelectedPath,
            endpoint.Pin!.Definition.Semantic);
    }

    [Fact]
    public void CompoundChoiceExposesOnlyItsRowPinUntilRawChoicesAreShown()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Menu", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId, new AuthoringPoint(300, 0));
        var choice = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        session.CreateConnection(choice.AuthoringNodeId, "selected-path",
            menu.MenuNodeId, "return-to-menu");
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var row = Assert.Single(viewData.Nodes.Single(node =>
            node.IsDialogueMenu).MenuChoices);
        var pin = Assert.Single(row.OutputPins);
        var rowAnchor = new System.Windows.Point(460, 190);

        row.Anchor = rowAnchor;
        var interactiveProvider = new object();
        pin.SetInteractiveAnchor(
            interactiveProvider,
            new System.Windows.Point(900, 500));

        Assert.Empty(row.Node.OutputPins);
        Assert.Equal(new System.Windows.Point(900, 500),
            Assert.Single(viewData.Connections).SourceEndpoint.Anchor);
        Assert.Same(pin, Assert.Single(viewData.Connections)
            .SourceEndpoint.Pin);

        viewData.ShowChoiceStacks = false;

        Assert.Empty(row.OutputPins);
        Assert.NotEmpty(row.Node.OutputPins);
        Assert.True(row.Node.IsGraphVisible);

        pin.InvalidateInteractiveAnchor(interactiveProvider);
        Assert.Equal(rowAnchor,
            Assert.Single(viewData.Connections).SourceEndpoint.Anchor);
    }

    [Fact]
    public void RefreshReusesSemanticNodeAndPinViewObjectsAcrossModeChanges()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Stable", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var response = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(300, 0));
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var nodeBefore = viewData.Nodes.Single(node =>
            node.ProjectionIdentifier == response.AuthoringNodeId);
        var pinBefore = nodeBefore.InputPins.Single(pin => pin.PinId == "flow-in");

        session.EnterViewMode();

        var nodeAfter = viewData.Nodes.Single(node =>
            node.ProjectionIdentifier == response.AuthoringNodeId);
        var pinAfter = nodeAfter.InputPins.Single(pin => pin.PinId == "flow-in");
        Assert.Same(nodeBefore, nodeAfter);
        Assert.Same(pinBefore, pinAfter);
        Assert.False(nodeAfter.ArePinsVisible);
    }

    [Fact]
    public void CompatibilityRejectsNodeSelfAndWrongDirectionBeforeCommit()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Compatibility",
            new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional,
            DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry,
            new AuthoringPoint(0, 0));
        var response = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(300, 0));
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var entry = viewData.Nodes.Single(node =>
            node.ProjectionIdentifier == conversation.Node.AuthoringNodeId);
        var responseView = viewData.Nodes.Single(node =>
            node.ProjectionIdentifier == response.AuthoringNodeId);
        var source = entry.OutputPins.Single(pin => pin.PinId == "start");
        var validTarget = responseView.InputPins.Single(pin => pin.PinId == "flow-in");

        viewData.StartConnectionCommand.Execute(source);

        Assert.True(viewData.CompleteConnectionCommand.CanExecute(validTarget));
        Assert.False(viewData.CompleteConnectionCommand.CanExecute(source));
        Assert.False(viewData.CompleteConnectionCommand.CanExecute(
            entry.InputPins.First()));
        Assert.True(validTarget.IsCompatibleTarget);
        Assert.True(source.TargetState == AuthoringPinTargetState.Source);
    }

    [Fact]
    public void CollapsedMenuChoiceAnchorMovesWithOwningMenu()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Menu", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId, new AuthoringPoint(300, 20));
        session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var menuNode = viewData.Nodes.Single(node => node.IsDialogueMenu);
        var row = Assert.Single(menuNode.MenuChoices);
        row.Anchor = new System.Windows.Point(440, 165);
        menuNode.IsChoiceStackExpanded = false;

        menuNode.Location = new System.Windows.Point(350, 50);

        Assert.Equal(new System.Windows.Point(490, 195), row.Anchor);
        Assert.True(row.HasValidAnchor);
    }

    [Fact]
    public void MenuPresenterRefreshPreservesSemanticPinIdentityAndGeometry()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Menu", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId, new AuthoringPoint(300, 20));
        var choice = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        session.CreateConnection(choice.AuthoringNodeId, "selected-path",
            menu.MenuNodeId, "return-to-menu");
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var menuNode = viewData.Nodes.Single(node => node.IsDialogueMenu);
        var oldRow = Assert.Single(menuNode.MenuChoices);
        var pin = Assert.Single(oldRow.OutputPins);
        oldRow.Anchor = new System.Windows.Point(440, 165);

        session.EnterViewMode();

        var replacementRow = Assert.Single(menuNode.MenuChoices);
        var endpoint = Assert.Single(viewData.Connections).SourceEndpoint;
        Assert.Same(oldRow, replacementRow);
        Assert.Same(pin, Assert.Single(replacementRow.OutputPins));
        Assert.Same(pin, endpoint.Pin);
        Assert.Equal(new System.Windows.Point(440, 165), endpoint.Anchor);
        Assert.True(endpoint.HasValidAnchor);

        session.EnterEditMode();

        endpoint = Assert.Single(viewData.Connections).SourceEndpoint;
        Assert.Same(pin, Assert.Single(menuNode.MenuChoices).OutputPins.Single());
        Assert.Same(pin, endpoint.Pin);
    }

    [Fact]
    public void DisposedMenuPresenterCannotInvalidateReplacementProvider()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Menu", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId, new AuthoringPoint(300, 20));
        session.CreateDialogueMenuChoice(menu.MenuId, new AuthoringPoint(600, 0));
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var menuNode = viewData.Nodes.Single(node => node.IsDialogueMenu);
        var oldRow = Assert.Single(menuNode.MenuChoices);
        var pin = Assert.Single(oldRow.OutputPins);
        oldRow.Anchor = new System.Windows.Point(440, 165);
        var replacement = new NarrativeGraphMenuChoiceViewData(
            oldRow.Node,
            menuNode,
            oldRow.Order,
            oldRow.ReofferPolicy,
            oldRow.OrderBasis);
        replacement.Anchor = new System.Windows.Point(470, 180);

        oldRow.Dispose();

        Assert.True(pin.HasValidAnchor);
        Assert.Equal(new System.Windows.Point(470, 180), pin.Anchor);
        replacement.Dispose();
        Assert.False(pin.HasValidAnchor);
    }

    [Fact]
    public void RemovedConnectionEndpointStopsListeningToPinAnchorChanges()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Lifetime", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var response = session.CreateConversationNode(
            conversation.ConversationId,
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(300, 0));
        session.CreateConnection(conversation.Node.AuthoringNodeId, "start",
            response.AuthoringNodeId, "flow-in");
        var viewData = new DraftNarrativeGraphViewData(session.Document, session);
        var connection = Assert.Single(viewData.Connections);
        var sourcePin = connection.SourceEndpoint.Pin!;
        var notifications = 0;
        connection.SourceEndpoint.PropertyChanged += (_, _) => notifications++;

        connection.Dispose();
        sourcePin.Anchor = new System.Windows.Point(80, 40);
        sourcePin.HasValidAnchor = true;

        Assert.Equal(0, notifications);
    }

    private static AuthoringSession Session()
    {
        var document = CreateDocument();
        document.MarkSaved(document.ModifiedUtc);
        var session = new AuthoringSession(document);
        session.EnterEditMode();
        return session;
    }

    private static NarrativeAuthoringDocument CreateDocument()
    {
        var questId = AuthoringQuestId.Create();
        return new NarrativeAuthoringDocument(
            "draft", "test.adapter", "Test.esp", null, null, null,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, [], [],
            authoringQuestId: questId,
            origin: AuthoringQuestOrigin.NewQuest,
            pluginBenchProjectId: "project",
            pluginBenchManifestPath: Path.Combine(Path.GetTempPath(), "project.json"),
            pluginBenchBaselineRelativePath: "Source/Test.esp",
            authoringKey: "DraftQuest");
    }
}
