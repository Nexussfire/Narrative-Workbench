using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class InspectorViewDataTests
{
    [Fact]
    public void ViewModeDefaultsToDetails()
    {
        var inspector = new InspectorViewData();

        inspector.SelectNode(State(
            "source",
            isEditMode: false,
            isSourceBacked: true,
            isEditable: false,
            canModify: false,
            AuthoringChangeState.Unchanged));

        Assert.Equal(InspectorTabKind.Details, inspector.SelectedTab);
    }

    [Fact]
    public void NewAndModifiedEditableNodesDefaultToDraftInEditMode()
    {
        foreach (var changeState in new[]
                 {
                     AuthoringChangeState.New,
                     AuthoringChangeState.Modified,
                 })
        {
            var inspector = new InspectorViewData();
            inspector.SelectNode(State(
                changeState.ToString(),
                isEditMode: true,
                isSourceBacked: changeState != AuthoringChangeState.New,
                isEditable: true,
                canModify: false,
                changeState));

            Assert.Equal(InspectorTabKind.Draft, inspector.SelectedTab);
        }
    }

    [Fact]
    public void UnchangedSourceNodeDefaultsToDetailsInEditMode()
    {
        var inspector = new InspectorViewData();

        inspector.SelectNode(State(
            "source",
            isEditMode: true,
            isSourceBacked: true,
            isEditable: true,
            canModify: false,
            AuthoringChangeState.Unchanged));

        Assert.Equal(InspectorTabKind.Details, inspector.SelectedTab);
    }

    [Fact]
    public void ModifyAndRevertChooseExpectedTabs()
    {
        var inspector = new InspectorViewData();
        inspector.SelectNode(State(
            "condition",
            isEditMode: true,
            isSourceBacked: true,
            isEditable: false,
            canModify: true,
            AuthoringChangeState.Unchanged));

        inspector.OpenDraft();
        Assert.Equal(InspectorTabKind.Draft, inspector.SelectedTab);

        inspector.OpenDetails();
        Assert.Equal(InspectorTabKind.Details, inspector.SelectedTab);
    }

    [Fact]
    public void SourceDiagnosticOpensSourceAndExpandsDiagnostics()
    {
        var inspector = new InspectorViewData();
        InspectorScrollRequestEventArgs? request = null;
        inspector.ScrollRequested += (_, value) => request = value;

        inspector.OpenSource(InspectorSourceSectionKind.Diagnostics);

        Assert.Equal(InspectorTabKind.Source, inspector.SelectedTab);
        Assert.Equal(
            InspectorSourceSectionKind.Diagnostics,
            request?.SourceSection);
    }

    [Fact]
    public void FieldValidationOpensDraftAndTargetsParameter()
    {
        var inspector = new InspectorViewData();
        InspectorScrollRequestEventArgs? request = null;
        inspector.ScrollRequested += (_, value) => request = value;
        var issue = new AuthoringValidationIssue(
            AuthoringDiagnosticSeverity.Error,
            "Actor is required.",
            "condition",
            parameterId: "actor");

        inspector.OpenValidationIssue(issue);

        Assert.Equal(InspectorTabKind.Draft, inspector.SelectedTab);
        Assert.Equal("actor", request?.ParameterId);
    }

    [Fact]
    public void SameNodeTabSwitchRestoresCapturedScroll()
    {
        var inspector = new InspectorViewData();
        inspector.SelectNode(State(
            "node",
            false,
            true,
            false,
            false,
            AuthoringChangeState.Unchanged));
        InspectorScrollRequestEventArgs? request = null;
        inspector.ScrollRequested += (_, value) => request = value;

        inspector.SelectTab(InspectorTabKind.Source, 125);
        inspector.SelectTab(InspectorTabKind.Details, 42);

        Assert.Equal(125, request?.Offset);
        Assert.False(request?.IsReset);
    }

    [Fact]
    public void SelectionChangeRequestsScrollReset()
    {
        var inspector = new InspectorViewData();
        InspectorScrollRequestEventArgs? request = null;
        inspector.ScrollRequested += (_, value) => request = value;

        inspector.SelectNode(State(
            "other",
            false,
            true,
            false,
            false,
            AuthoringChangeState.Unchanged));

        Assert.True(request?.IsReset);
        Assert.Equal(0, request?.Offset);
    }

    [Fact]
    public void OwnershipAxesAreDeterministic()
    {
        Assert.Equal(
            InspectorOwnershipKind.Source,
            InspectorPresentation.Ownership(
                Node(
                    true,
                    AuthoringChangeState.Unchanged,
                    isEditable: true),
                canModify: false));
        Assert.Equal(
            InspectorOwnershipKind.DraftNew,
            InspectorPresentation.Ownership(
                Node(false, AuthoringChangeState.New, isEditable: true),
                canModify: false));
        Assert.Equal(
            InspectorOwnershipKind.DraftModified,
            InspectorPresentation.Ownership(
                Node(true, AuthoringChangeState.Modified, isEditable: true),
                canModify: false));
        Assert.Equal(
            InspectorOwnershipKind.SourceLocked,
            InspectorPresentation.Ownership(
                Node(true, AuthoringChangeState.Unchanged, isEditable: false),
                canModify: false));
    }

    [Theory]
    [InlineData(
        ConditionSupportLevel.FullyRecognized,
        InspectorSupportKind.FullySupported)]
    [InlineData(
        ConditionSupportLevel.PartiallyRecognized,
        InspectorSupportKind.PartiallySupported)]
    [InlineData(
        ConditionSupportLevel.Unsupported,
        InspectorSupportKind.Unsupported)]
    [InlineData(
        ConditionSupportLevel.InvalidSourceData,
        InspectorSupportKind.InvalidSourceData)]
    public void ConditionSupportMapsWithoutChangingConditionMeaning(
        ConditionSupportLevel source,
        InspectorSupportKind expected)
    {
        var condition = new AuthoringCondition(new ConditionInstance(
            new ConditionDefinitionId("test"),
            [],
            ConditionRunOnTargetKind.Subject,
            AuthoringComparisonOperator.Equal,
            "1",
            supportLevel: source));
        var node = Node(
            true,
            AuthoringChangeState.Unchanged,
            isEditable: false,
            condition);

        Assert.Equal(
            expected,
            InspectorPresentation.Support(node, sourceNode: null));
    }

    [Theory]
    [InlineData(
        SkyrimNarrativeSourceState.Resolved,
        InspectorSupportKind.FullySupported)]
    [InlineData(
        SkyrimNarrativeSourceState.PartiallyResolved,
        InspectorSupportKind.PartiallySupported)]
    [InlineData(
        SkyrimNarrativeSourceState.Unresolved,
        InspectorSupportKind.Unsupported)]
    public void ProjectionSupportMapsSourceCompleteness(
        SkyrimNarrativeSourceState source,
        InspectorSupportKind expected)
    {
        var identity = new SkyrimTopologySourceIdentity(
            "source",
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var node = new SkyrimNarrativeNode(
            "node",
            SkyrimNarrativeNodeKind.DialogueEntry,
            "Entry",
            [identity],
            source);

        Assert.Equal(
            expected,
            InspectorPresentation.Support(null, node));
    }

    [Fact]
    public void OriginalDialogueAppearsOnlyAfterDraftValueChanges()
    {
        var graph = CreateDialogueGraph();
        graph.EnterEditMode();
        graph.SelectedNode = graph.FindNode("response");

        Assert.False(graph.HasDialogueTextChange);
        Assert.Equal("Original response", graph.OriginalDialogueText);

        graph.SelectedDraftDialogueText = "Changed response";

        Assert.True(graph.HasDialogueTextChange);
        Assert.Equal("Original response", graph.OriginalDialogueText);

        Assert.True(graph.RevertSelectedNode());
        Assert.False(graph.HasDialogueTextChange);
        Assert.Equal(InspectorTabKind.Details, graph.Inspector.SelectedTab);
    }

    [Fact]
    public void SelectingDirectlyEditableNpcResponseRefreshesEditabilityImmediately()
    {
        var graph = CreateDialogueGraph();
        graph.EnterEditMode();
        var notifications = new List<string?>();
        graph.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

        graph.SelectedNode = graph.FindNode("response");

        Assert.True(graph.CanEditSelectedNode);
        Assert.Contains(
            nameof(NarrativeGraphViewData.CanEditSelectedNode),
            notifications);
    }

    [Fact]
    public void InspectorStateDoesNotDirtyAuthoringDocument()
    {
        var graph = CreateDialogueGraph();
        graph.SelectedNode = graph.FindNode("response");
        Assert.False(graph.IsAuthoringDocumentDirty);

        graph.Inspector.SelectTab(InspectorTabKind.Source, 0);
        graph.Inspector.OpenDetails();

        Assert.False(graph.IsAuthoringDocumentDirty);
    }

    private static InspectorSelectionState State(
        string? nodeIdentifier,
        bool isEditMode,
        bool isSourceBacked,
        bool isEditable,
        bool canModify,
        AuthoringChangeState changeState) =>
        new(
            nodeIdentifier,
            isEditMode,
            isSourceBacked,
            isEditable,
            canModify,
            changeState);

    private static NarrativeAuthoringNode Node(
        bool isSourceBacked,
        AuthoringChangeState changeState,
        bool isEditable,
        AuthoringCondition? condition = null) =>
        new(
            "node",
            isSourceBacked ? "source" : null,
            AuthoringNodeKind.Condition,
            "Condition",
            new AuthoringPoint(0, 0),
            isSourceBacked,
            changeState,
            [],
            [],
            condition: condition,
            isEditableInDraft: isEditable);

    internal static NarrativeGraphViewData CreateDialogueGraph()
    {
        var questSource = new SkyrimTopologySourceIdentity(
            "QUST 000001:Test.esp",
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var source = new SkyrimTopologySourceIdentity(
            "INFO 000123:Test.esp",
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var topology = new SkyrimQuestTopology(
            "QUST 000001:Test.esp",
            [
                new SkyrimTopologyElement(
                    questSource,
                    SkyrimTopologyElementKind.Quest,
                    "Test quest"),
                new SkyrimTopologyElement(
                    source,
                    SkyrimTopologyElementKind.DialogueInfo,
                    "Original response"),
            ],
            [],
            new SkyrimQuestTopologyCompleteness(
                true,
                "Selected plugin",
                []),
            []);
        var projection = new SkyrimNarrativeProjection(
            "QUST 000001:Test.esp",
            [
                new SkyrimNarrativeNode(
                    "response",
                    SkyrimNarrativeNodeKind.NpcResponse,
                    "Original response",
                    [source],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [],
            [],
            true);
        var graph = new NarrativeGraphViewData(projection, topology);
        var document =
            new SkyrimNarrativeAuthoringDocumentFactory().Create(
                projection,
                "Test.esp",
                null,
                null,
                graph.Nodes.ToDictionary(
                    node => node.ProjectionIdentifier,
                    node => new AuthoringPoint(
                        node.Location.X,
                        node.Location.Y)));
        graph.AttachAuthoringSession(new AuthoringSession(document));
        return graph;
    }
}
