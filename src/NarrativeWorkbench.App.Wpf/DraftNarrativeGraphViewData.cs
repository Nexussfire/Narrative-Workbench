using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.GraphLayout;

namespace NarrativeWorkbench.App.Wpf;

public sealed class DraftNarrativeGraphViewData : INotifyPropertyChanged,
    INarrativeGraphViewportRealization
{
    private readonly IAuthoringSession? _session;
    private NarrativeAuthoringDocument _document;
    private NarrativeGraphNodeViewData? _selectedNode;
    private Point _viewportLocation;
    private double _viewportZoom = 1;
    private bool _isSynchronizing;
    private bool _useEnhancedConnections = true;
    private bool _isMinimapVisible;
    private bool _showChoiceStacks = true;
    private DialogueChoicePreviewSession? _choicePreview;
    private SkyrimConditionPreviewEvaluator? _conditionPreviewEvaluator;
    private NpcSpeakerColorContext _npcSpeakerColorContext =
        NpcSpeakerColorContext.Empty;
    private NarrativeGraphLayoutMode _selectedLayoutMode =
        NarrativeGraphLayoutMode.Flow;
    private NarrativeGraphCategory? _activeLegendCategory;
    private QuestStageFocusOption _selectedQuestStageFocus =
        QuestStageFocusOption.AllStages;
    private SkyrimNarrativeConversationContext _conversationContext =
        SkyrimNarrativeConversationContext.Empty;
    private NarrativeGraphExchangePresentation _exchangePresentation =
        NarrativeGraphExchangePresentation.Empty;
    private readonly SkyrimNarrativeConversationContext? _sourceConversationContext;
    private readonly SkyrimNarrativeStageClusterContext? _sourceStageClusterContext;
    private NarrativeGraphClusterPresentation _clusterPresentation = new(
        [],
        new Dictionary<string, SkyrimNarrativeStagePlacement>(
            StringComparer.Ordinal));
    private readonly NarrativeGraphViewportRealization _viewportRealization;

    public DraftNarrativeGraphViewData(NarrativeAuthoringDocument document)
        : this(document, null)
    {
    }

    public DraftNarrativeGraphViewData(
        NarrativeAuthoringDocument document,
        IAuthoringSession? session,
        SkyrimNarrativeConversationContext? sourceConversationContext = null,
        SkyrimNarrativeStageClusterContext? sourceStageClusterContext = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _session = session;
        _sourceConversationContext = sourceConversationContext;
        _sourceStageClusterContext = sourceStageClusterContext;
        if (_session is not null)
        {
            _session.StateChanged += Session_StateChanged;
        }

        StartConnectionCommand = new RelayCommand<AuthoringGraphPinViewData>(pin =>
        {
            if (IsEditMode && pin?.CanStartConnection == true)
            {
                PendingConnection.Source = pin;
                PendingConnection.IsVisible = true;
                ApplyPendingCompatibility(pin);
            }
        }, pin => IsEditMode && pin?.CanStartConnection == true);
        CompleteConnectionCommand = new RelayCommand<AuthoringGraphPinViewData>(
            target => CompletePendingConnection(target),
            CanCompletePendingConnection);
        PendingConnection.PropertyChanged += PendingConnection_PropertyChanged;
        BeginMoveCommand = new RelayCommand<object>(_ => BeginMove());
        CompleteMoveCommand = new RelayCommand<object>(_ => CompleteMove());
        SelectedNodes.CollectionChanged += SelectedNodes_CollectionChanged;
        _viewportRealization = new NarrativeGraphViewportRealization(
            Nodes,
            Connections);
        Refresh(document);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal void ApplyNpcSpeakerColorContext(
        IEnumerable<SkyrimNpcQuestAssociation>? associations)
    {
        _npcSpeakerColorContext = NpcSpeakerColorContext.Create(associations);
        foreach (var node in Nodes)
        {
            node.ApplyNpcSpeakerColorContext(_npcSpeakerColorContext);
        }
    }

    public AuthoringNarrativeProjection Projection { get; private set; } = null!;
    public ObservableCollection<NarrativeGraphNodeViewData> Nodes { get; } = [];
    public ObservableCollection<NarrativeGraphConnectionViewData> Connections { get; } = [];
    public ObservableCollection<NarrativeGraphNodeViewData> SelectedNodes { get; } = [];
    public ObservableCollection<NarrativeGraphNodeViewData> RealizedNodes =>
        _viewportRealization.RealizedNodes;
    public ObservableCollection<NarrativeGraphConnectionViewData>
        RealizedConnections => _viewportRealization.RealizedConnections;
    public ObservableCollection<NarrativeGraphSimplifiedConnectionViewData>
        SimplifiedConnections => _viewportRealization.SimplifiedConnections;
    public Rect LogicalGraphBounds => _viewportRealization.LogicalGraphBounds;

    public void UpdateViewport(
        Rect logicalViewport,
        NarrativeGraphConnectionZoomTier zoomTier) =>
        _viewportRealization.UpdateViewport(logicalViewport, zoomTier);

    public void EnsureNodeRealized(NarrativeGraphNodeViewData node) =>
        _viewportRealization.EnsureNodeRealized(node);

    public IReadOnlyList<AuthoringConversation> Conversations =>
        CurrentDocument.NarrativeFlow.Conversations;

    public bool ShowChoiceStacks
    {
        get => _showChoiceStacks;
        set
        {
            if (_showChoiceStacks == value) return;
            _showChoiceStacks = value;
            foreach (var node in Nodes) node.ChoiceStacksEnabled = value;
            OnPropertyChanged();
        }
    }

    public bool IsChoicePreviewMode { get; private set; }

    public string ChoicePreviewStatus { get; private set; } = string.Empty;

    public bool IsPreviewStateConfigured =>
        _conditionPreviewEvaluator is not null;

    public string PreviewStateStatus =>
        IsPreviewStateConfigured
            ? "Explicit preview state configured"
            : "No hypothetical preview state configured";

    public void SetPreviewState(SkyrimPreviewState? state)
    {
        _conditionPreviewEvaluator = state is null
            ? null
            : new SkyrimConditionPreviewEvaluator(state);
        _choicePreview?.SetConditionEvaluator(_conditionPreviewEvaluator);
        if (IsChoicePreviewMode)
        {
            ChoicePreviewStatus = IsPreviewStateConfigured
                ? "Choice preview uses the explicitly supplied CTDA preview state."
                : "Choice preview is active. Conditions are not evaluated.";
        }
        ApplyPreviewState();
        OnPropertyChanged(nameof(IsPreviewStateConfigured));
        OnPropertyChanged(nameof(PreviewStateStatus));
        OnPropertyChanged(nameof(ChoicePreviewStatus));
    }

    internal event EventHandler? SelectedNodeChanging;

    public NarrativeGraphNodeViewData? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (ReferenceEquals(_selectedNode, value)) return;
            SelectedNodeChanging?.Invoke(this, EventArgs.Empty);
            if (value is not null)
            {
                _viewportRealization.EnsureNodeRealized(value);
            }
            if (_selectedNode is not null)
            {
                _viewportRealization.ReleasePinnedNode(_selectedNode);
            }
            _selectedNode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedGraphItem));
            OnPropertyChanged(nameof(CanCenterSelectedNode));
            OnPropertyChanged(nameof(CanDeleteSelectedNode));
            OnPropertyChanged(nameof(SelectedNodeTitle));
            OnPropertyChanged(nameof(SelectedNodeCategory));
            OnPropertyChanged(nameof(SelectedNodeConfidence));
            OnPropertyChanged(nameof(HasSelectedDialogueMenuContext));
            OnPropertyChanged(nameof(SelectedDialogueMenuDetails));
            NotifyChoiceInspectorChanged();
            ApplyPresentationFocus();
        }
    }

    public object? SelectedGraphItem
    {
        get => SelectedNode;
        set
        {
            if (value is NarrativeGraphNodeViewData node)
            {
                SelectedNode = node;
                return;
            }

            SelectedNode = null;
        }
    }

    public Point ViewportLocation
    {
        get => _viewportLocation;
        set { _viewportLocation = value; OnPropertyChanged(); }
    }

    public double ViewportZoom
    {
        get => _viewportZoom;
        set
        {
            var previousTier = ConnectionZoomTier;
            if (_viewportZoom.Equals(value)) return;
            _viewportZoom = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(UsesSemanticZoomOverview));
            OnPropertyChanged(nameof(UsesExtremeSemanticZoomOverview));
            if (previousTier != ConnectionZoomTier)
            {
                OnPropertyChanged(nameof(ConnectionZoomTier));
                _viewportRealization.RefreshConnectionPresentation();
            }
        }
    }

    public bool IsEditMode => _session?.Mode == GraphInteractionMode.Edit;
    public bool IsViewMode => !IsEditMode;
    public GraphInteractionMode InteractionMode =>
        _session?.Mode ?? GraphInteractionMode.View;
    internal IAuthoringSession? AuthoringSession => _session;
    public bool IsAuthoringDocumentDirty => _session?.IsDirty == true;
    public string AuthoringDirtyState => IsAuthoringDocumentDirty ? "Unsaved draft changes" : "Draft saved";
    public bool CanUndo => _session?.CanUndo == true;
    public bool CanRedo => _session?.CanRedo == true;
    public string UndoActionLabel => "Undo Edit";
    public string RedoActionLabel => "Redo Edit";
    public string UndoActionToolTip => "Undo the last draft action (Ctrl+Z)";
    public string RedoActionToolTip => "Redo the last draft action (Ctrl+Y or Ctrl+Shift+Z)";
    public bool CanFitGraph => Nodes.Count > 0;
    public bool CanCenterSelectedNode => SelectedNode is not null;
    public bool CanDeleteSelectedNode => IsEditMode && SelectedNode?.AuthoringNode?.IsSourceBacked == false;
    public bool UseEnhancedConnections
    {
        get => _useEnhancedConnections;
        set
        {
            if (_useEnhancedConnections == value) return;
            _useEnhancedConnections = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(UseEnhancedConnectionRendering));
        }
    }
    public bool UseEnhancedConnectionRendering => UseEnhancedConnections;
    public bool IsMinimapVisible
    {
        get => _isMinimapVisible;
        set
        {
            if (_isMinimapVisible == value) return;
            _isMinimapVisible = value;
            OnPropertyChanged();
        }
    }
    public NarrativeGraphCategory? ActiveLegendCategory => _activeLegendCategory;
    public bool HasLegendFocus => _activeLegendCategory is not null;
    public bool IsDialogueFocusActive =>
        _activeLegendCategory == NarrativeGraphCategory.Dialogue;
    public bool IsConditionFocusActive =>
        _activeLegendCategory == NarrativeGraphCategory.Condition;
    public bool IsQuestStageFocusActive => false;
    public bool IsSceneFocusActive =>
        _activeLegendCategory == NarrativeGraphCategory.Scene;
    public bool IsScriptFocusActive =>
        _activeLegendCategory == NarrativeGraphCategory.Script;
    public bool IsUnresolvedFocusActive =>
        _activeLegendCategory == NarrativeGraphCategory.Unresolved;
    public bool HasDialogueCategory =>
        HasCategory(NarrativeGraphCategory.Dialogue);
    public bool HasConditionCategory =>
        HasCategory(NarrativeGraphCategory.Condition);
    public bool HasQuestStageCategory => false;
    public bool HasSceneCategory =>
        HasCategory(NarrativeGraphCategory.Scene);
    public bool HasScriptCategory => false;
    public bool HasUnresolvedCategory => false;
    public IReadOnlyList<QuestStageFocusOption> QuestStageFocusOptions =>
        [QuestStageFocusOption.AllStages];
    public QuestStageFocusOption SelectedQuestStageFocus
    {
        get => _selectedQuestStageFocus;
        set
        {
            _selectedQuestStageFocus = value ?? QuestStageFocusOption.AllStages;
            OnPropertyChanged();
        }
    }
    public string ActiveQuestStageFilterLabel => string.Empty;
    public bool HasActiveStageNarrativeSummary => false;
    public bool IsStageNarrativeSummaryLoading => false;
    public string StageNarrativeSummaryStatus => string.Empty;
    public string ActiveStageSummaryTitle => string.Empty;
    public IReadOnlyList<StageNarrativeItem> ActiveStageEntries => [];
    public IReadOnlyList<StageNarrativeItem> ActiveStageContent => [];
    public IReadOnlyList<StageNarrativeItem> ActiveStageRelatedContent => [];
    public IReadOnlyList<StageNarrativeItem> ActiveStageOutcomes => [];
    public IReadOnlyList<StageSummaryDiagnostic> ActiveStageDiagnostics => [];
    public string ActiveStageSummaryMetrics => string.Empty;
    public IReadOnlyList<NarrativeGraphLayoutMode> LayoutModes { get; } =
        Enum.GetValues<NarrativeGraphLayoutMode>();
    public NarrativeGraphLayoutMode SelectedLayoutMode
    {
        get => _selectedLayoutMode;
        set
        {
            if (_selectedLayoutMode == value) return;
            _selectedLayoutMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LayoutModeLabel));
        }
    }
    public string LayoutModeLabel => $"Layout: {SelectedLayoutMode}";
    public bool HasManualLayoutChanges { get; private set; }
    public bool UsesDenseGraphRendering => Nodes.Count >= 40;
    public bool UsesSemanticZoomOverview =>
        UsesDenseGraphRendering && ViewportZoom <= 0.28;
    public bool UsesExtremeSemanticZoomOverview =>
        UsesDenseGraphRendering && ViewportZoom <= 0.16;
    public NarrativeGraphConnectionZoomTier ConnectionZoomTier =>
        UsesExtremeSemanticZoomOverview
            ? NarrativeGraphConnectionZoomTier.Extreme
            : UsesSemanticZoomOverview
                ? NarrativeGraphConnectionZoomTier.Overview
                : NarrativeGraphConnectionZoomTier.Detailed;
    public bool IsEmpty => Projection.IsEmpty;
    public string EmptyMessage => IsEditMode
        ? "Choose Conversations to create narrative context, or select a node tool and place the first conversation node."
        : "This draft-owned quest has no dialogue yet. The empty graph is valid; enter Edit Mode to begin manual conversation authoring.";
    public int EntryCount => Nodes.Count(node => node.IsEntry);
    public int TerminalCount => Nodes.Count(node => node.IsTerminal);
    public string FlowSummary =>
        $"Flow: Left to Right  |  {EntryCount} "
        + $"{(EntryCount == 1 ? "entry" : "entries")}  |  "
        + $"{TerminalCount} {(TerminalCount == 1 ? "end" : "ends")}";
    public bool CanFocusEntryPoints => EntryCount > 0;
    public bool CanFocusTerminalNodes => TerminalCount > 0;
    public IReadOnlyList<NarrativeGraphNodeViewData> EntryNodes =>
        Nodes.Where(node => node.IsEntry).ToArray();
    public IReadOnlyList<NarrativeGraphNodeViewData> TerminalNodes =>
        Nodes.Where(node => node.IsTerminal).ToArray();
    public string SelectedNodeTitle => SelectedNode?.DynamicTitle ?? "No graph node selected";
    public string SelectedNodeCategory => SelectedNode?.KindTitle ?? string.Empty;
    public string SelectedNodeConfidence => SelectedNode is null ? string.Empty : "Draft-owned";
    public string SelectedInspectorContextLabel => SelectedNode?.ProjectionIdentifier ?? string.Empty;
    public string SelectedInspectorOwnershipLabel => SelectedNode?.IsSourceBacked == true ? "SOURCE BACKED" : "DRAFT OWNED";
    public string SelectedInspectorSupportLabel => "Authorable";
    public string SelectedValidationSeverityLabel => "VALIDATE DRAFT";
    public string InspectorSourceSafetyMessage => SelectedNode?.IsSourceBacked == true
        ? "Imported evidence is immutable; only a draft overlay may be changed."
        : "This element exists only in the Workbench draft.";
    public bool IsSelectedDialogueNode => SelectedNode?.AuthoringNode?.Kind is
        AuthoringNodeKind.NpcResponse or AuthoringNodeKind.PlayerChoice;
    public bool IsSelectedNpcResponseNode => SelectedNode?.AuthoringNode?.Kind
        == AuthoringNodeKind.NpcResponse;
    public bool IsSelectedPlayerChoiceNode => SelectedNode?.AuthoringNode?.Kind
        == AuthoringNodeKind.PlayerChoice;
    public bool IsSelectedDialogueMenuNode => SelectedNode?.IsDialogueMenu == true;
    public IReadOnlyList<NarrativeGraphMenuChoiceViewData>
        SelectedDialogueMenuChoiceRows => SelectedNode?.MenuChoices ?? [];
    public bool CanEditSelectedNode => IsEditMode
        && SelectedNode?.AuthoringNode?.IsEditableInDraft == true;
    public bool HasDialogueTextChange => false;
    public string? OriginalDialogueText => null;
    public string? SelectedDraftDialogueText
    {
        get => SelectedNode?.AuthoringNode?.DialogueText;
        set
        {
            var node = SelectedNode?.AuthoringNode;
            if (!CanEditSelectedNode || node is null || _session is null) return;
            _session.UpdateNode(node.AuthoringNodeId, value, node.AuthorNote,
                node.TitleOverride, node.TerminalKind, node.Condition);
        }
    }
    public bool CanSelectSpeakerAlias => false;

    public IReadOnlyList<NarrativeFlowChoice<DialogueChoiceReofferPolicy>>
        ChoiceReofferPolicies => NarrativeFlowDisplayText.ChoiceReofferPolicies;
    public NarrativeFlowChoice<DialogueChoiceReofferPolicy> SelectedChoiceReofferPolicy
    {
        get => NarrativeFlowDisplayText.Find(ChoiceReofferPolicies,
            SelectedMenuChoice?.Choice.ReofferPolicy
                ?? DialogueChoiceReofferPolicy.Unspecified);
        set { if (value is not null) UpdateSelectedChoice(reofferPolicy: value.Value); }
    }
    public IReadOnlyList<NarrativeFlowChoice<AvailabilityMatchKind>>
        ChoiceAvailabilityMatches => NarrativeFlowDisplayText.AvailabilityMatches;
    public NarrativeFlowChoice<AvailabilityMatchKind> SelectedChoiceAvailabilityMatch
    {
        get => NarrativeFlowDisplayText.Find(ChoiceAvailabilityMatches,
            SelectedMenuChoice?.Choice.AvailabilityMatch
                ?? AvailabilityMatchKind.AllOf);
        set { if (value is not null) UpdateSelectedChoice(availabilityMatch: value.Value); }
    }
    public IReadOnlyList<DialogueChoicePredicateOptionViewData> SelectedChoicePredicates
    {
        get
        {
            var selected = SelectedMenuChoice;
            if (selected is null || _session is null) return [];
            return CurrentDocument.NarrativeFlow.AvailabilityPredicates
                .Where(predicate => predicate.ConversationId == selected.Value.Menu.ConversationId)
                .OrderBy(predicate => predicate.PredicateId.Value, StringComparer.Ordinal)
                .Select(predicate => new DialogueChoicePredicateOptionViewData(
                    predicate.PredicateId,
                    NarrativeFlowDisplayText.Label(predicate.Kind),
                    predicate.TargetAuthoringId ?? "No target selected",
                    selected.Value.Choice.AvailabilityPredicateIds.Contains(predicate.PredicateId),
                    SetChoicePredicate))
                .ToArray();
        }
    }
    public IReadOnlyList<DialogueChoiceResetTriggerOptionViewData> ChoiceResetTriggers =>
        [DialogueChoiceResetTriggerOptionViewData.None,
         .. CurrentDocument.NarrativeFlow.ResetTriggers
             .OrderBy(trigger => trigger.Description, StringComparer.OrdinalIgnoreCase)
             .Select(trigger => new DialogueChoiceResetTriggerOptionViewData(
                 trigger.ResetTriggerId, trigger.Description))];
    public DialogueChoiceResetTriggerOptionViewData SelectedChoiceResetTrigger
    {
        get => ChoiceResetTriggers.FirstOrDefault(option =>
            option.Id == SelectedMenuChoice?.Choice.ResetTriggerId)
            ?? DialogueChoiceResetTriggerOptionViewData.None;
        set => UpdateSelectedChoice(resetTriggerId: value?.Id,
            updateResetTrigger: true);
    }
    public string? SelectedChoiceAuthorNote
    {
        get => SelectedMenuChoice?.Choice.AuthorNote;
        set => UpdateSelectedChoice(authorNote: value, updateAuthorNote: true);
    }
    public string SelectedChoiceMenuSummary => SelectedMenuChoice is { } selected
        ? $"Choice {selected.Index + 1} of {selected.Menu.Choices.Count} in menu {selected.Menu.MenuId.Value}."
        : "This player choice is not assigned to a dialogue menu.";
    public string SelectedChoicePathSummary => SelectedNode is null
        ? string.Empty
        : CurrentDocument.Connections.Any(connection =>
            connection.SourceNodeId == SelectedNode.ProjectionIdentifier)
            ? "An authored outgoing path is connected."
            : "No authored outgoing path.";
    public bool CanMoveSelectedChoiceUp => CanEditSelectedNode
        && SelectedMenuChoice is { Index: > 0 };
    public bool CanMoveSelectedChoiceDown => CanEditSelectedNode
        && SelectedMenuChoice is { } selected
        && selected.Index < selected.Menu.Choices.Count - 1;
    public bool MoveSelectedChoiceUp() => MoveSelectedChoice(-1);
    public bool MoveSelectedChoiceDown() => MoveSelectedChoice(1);

    public bool HasSelectedDialogueMenuContext =>
        SelectedDialogueMenuDetails.Count > 0;

    public IReadOnlyList<string> SelectedDialogueMenuDetails
    {
        get
        {
            if (SelectedNode is null) return [];
            var menu = CurrentDocument.NarrativeFlow.DialogueMenus
                .FirstOrDefault(value => value.MenuNodeId
                    == SelectedNode.ProjectionIdentifier
                    || value.Choices.Any(choice => choice.ChoiceNodeId
                        == SelectedNode.ProjectionIdentifier));
            if (menu is null) return [];
            var choice = menu.Choices.FirstOrDefault(value =>
                value.ChoiceNodeId == SelectedNode.ProjectionIdentifier);
            return Array.AsReadOnly(new[]
            {
                $"Menu: {menu.MenuId.Value}",
                $"Conversation: {menu.ConversationId.Value}",
                $"Order basis: {menu.OrderBasis}",
                $"Choices: {menu.Choices.Count}",
                choice is null ? "Selected element: menu"
                    : $"Choice {menu.Choices.IndexOf(choice) + 1}; reoffer: {choice.ReofferPolicy}",
                "No Skyrim export mapping exists.",
            });
        }
    }

    public AuthoringPlacementController Placement { get; } = new();
    public bool IsPlacementActive => Placement.ActiveNodeKind is not null;
    public string ActivePlacementLabel => Placement.ActiveNodeKind is { } kind ? $"Place {kind}" : "Select";
    public PendingAuthoringConnectionViewData PendingConnection { get; } = new();
    public ICommand StartConnectionCommand { get; }
    public ICommand CompleteConnectionCommand { get; }
    public ICommand BeginMoveCommand { get; }
    public ICommand CompleteMoveCommand { get; }
    public string ConnectionStatus { get; private set; } = string.Empty;
    public bool HasConnectionStatus => !string.IsNullOrWhiteSpace(ConnectionStatus);

    private NarrativeAuthoringDocument CurrentDocument => _session?.Document ?? _document;

    public void EnterEditMode() => _session?.EnterEditMode();
    public void EnterViewMode() => _session?.EnterViewMode();

    public void SelectPlacementTool(AuthoringNodeKind kind)
    {
        Placement.Select(kind);
        OnPropertyChanged(nameof(IsPlacementActive));
        OnPropertyChanged(nameof(ActivePlacementLabel));
    }

    public bool HasCategory(NarrativeGraphCategory category) =>
        Nodes.Any(node => node.Category == category);

    public void ToggleLegendFocus(NarrativeGraphCategory category)
    {
        _activeLegendCategory = _activeLegendCategory == category
            ? null
            : category;
        NotifyLegendStateChanged();
        ApplyPresentationFocus();
    }

    public void ClearLegendFocus()
    {
        _activeLegendCategory = null;
        NotifyLegendStateChanged();
        ApplyPresentationFocus();
    }

    public bool ApplySelectedLayout()
    {
        if (!IsEditMode || _session is null || Nodes.Count == 0)
        {
            return false;
        }

        var request = CreateLayoutRequest(enableDenseClusterPacking: true);
        var detailedLayout = NarrativeGraphLayoutService.CreateDetailed(
            request,
            SelectedLayoutMode == NarrativeGraphLayoutMode.Compact
                ? NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutMode.Compact
                : NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutMode.Flow);
        var positions = detailedLayout.Positions;
        var changed = Nodes.Any(node => positions.TryGetValue(
            node.ProjectionIdentifier,
            out var position)
            && (node.Location.X != position.X || node.Location.Y != position.Y));
        if (!changed) return false;

        _session.BeginBatch();
        try
        {
            foreach (var node in Nodes)
            {
                if (positions.TryGetValue(node.ProjectionIdentifier, out var position))
                {
                    _session.PreviewMoveNode(
                        node.ProjectionIdentifier,
                        new AuthoringPoint(position.X, position.Y));
                }
            }
            _session.CommitBatch();
            HasManualLayoutChanges = true;
            Refresh(CurrentDocument);
            OnPropertyChanged(nameof(HasManualLayoutChanges));
            return true;
        }
        catch
        {
            _session.CancelBatch();
            throw;
        }
    }

    public void CancelPlacement()
    {
        Placement.Cancel();
        OnPropertyChanged(nameof(IsPlacementActive));
        OnPropertyChanged(nameof(ActivePlacementLabel));
    }

    public NarrativeGraphNodeViewData? PlaceNode(Point point)
    {
        if (!IsEditMode || !Placement.IsPlacementActive || _session is null) return null;
        var kind = Placement.Consume();
        NarrativeAuthoringNode node;
        var selectedConversation = SelectedNode is { } selected
            ? CurrentDocument.NarrativeFlow.Conversations.FirstOrDefault(value =>
                value.OrderedNodeIds.Contains(selected.ProjectionIdentifier, StringComparer.Ordinal))
            : null;
        if ((selectedConversation ?? CurrentDocument.NarrativeFlow.Conversations.FirstOrDefault()) is { } conversation)
        {
            node = kind == AuthoringNodeKind.DialogueMenu
                ? _session.Document.FindNode(_session.CreateDialogueMenu(
                    conversation.ConversationId,
                    new AuthoringPoint(point.X, point.Y)).MenuNodeId)!
                : _session.CreateConversationNode(
                    conversation.ConversationId, kind,
                    new AuthoringPoint(point.X, point.Y));
        }
        else
        {
            node = _session.CreateConversationWithInitialNode(
                "Conversation 1",
                new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
                DialogueNecessity.Optional,
                DialogueOccurrence.Unspecified,
                kind,
                new AuthoringPoint(point.X, point.Y)).Node;
        }
        SelectNode(node.AuthoringNodeId);
        OnPropertyChanged(nameof(IsPlacementActive));
        OnPropertyChanged(nameof(ActivePlacementLabel));
        return SelectedNode;
    }

    public bool Undo() => _session?.Undo() == true;
    public bool Redo() => _session?.Redo() == true;
    public bool DeleteSelectedNode() => SelectedNode is { } node
        && _session?.DeleteDraftNode(node.ProjectionIdentifier) == true;
    public bool DeleteDraftConnection(string id) => _session?.DeleteDraftConnection(id) == true;
    public IReadOnlyList<AuthoringValidationIssue> ValidateDraft() => _session?.Validate() ?? [];

    public void BeginChoicePreview(DialogueMenuId? menuId = null)
    {
        _choicePreview = new DialogueChoicePreviewSession(
            CurrentDocument,
            _conditionPreviewEvaluator);
        IsChoicePreviewMode = true;
        var target = menuId
            ?? CurrentDocument.NarrativeFlow.DialogueMenus.FirstOrDefault()?.MenuId;
        if (target is not null) _choicePreview.Activate(target);
        ChoicePreviewStatus = target is null
            ? "No authored dialogue menu is available."
            : IsPreviewStateConfigured
                ? "Choice preview uses the explicitly supplied CTDA preview state."
                : "Choice preview is active. Conditions are not evaluated.";
        ApplyPreviewState();
        OnPropertyChanged(nameof(IsChoicePreviewMode));
        OnPropertyChanged(nameof(ChoicePreviewStatus));
    }

    public DialogueChoicePreviewResult? PreviewChoice(string choiceNodeId)
    {
        if (!IsChoicePreviewMode || _choicePreview is null) return null;
        var result = _choicePreview.Select(choiceNodeId);
        ChoicePreviewStatus = result.Message;
        ApplyPreviewState();
        OnPropertyChanged(nameof(ChoicePreviewStatus));
        return result;
    }

    public void ResetChoicePreview()
    {
        _choicePreview?.Reset();
        ChoicePreviewStatus = IsChoicePreviewMode
            ? IsPreviewStateConfigured
                ? "Choice preview reset. Conditions use the explicitly supplied CTDA preview state."
                : "Choice preview reset. Conditions are not evaluated."
            : string.Empty;
        ApplyPreviewState();
        OnPropertyChanged(nameof(ChoicePreviewStatus));
    }

    public void EndChoicePreview()
    {
        _choicePreview = null;
        IsChoicePreviewMode = false;
        ChoicePreviewStatus = string.Empty;
        ApplyPreviewState();
        OnPropertyChanged(nameof(IsChoicePreviewMode));
        OnPropertyChanged(nameof(ChoicePreviewStatus));
    }

    private void BeginMove()
    {
        foreach (var node in SelectedNodes)
        {
            _viewportRealization.EnsureNodeRealized(node);
        }
        if (IsEditMode) _session?.BeginBatch();
    }

    private void CompleteMove()
    {
        if (IsEditMode) _session?.CommitBatch();
        foreach (var node in SelectedNodes.Where(node =>
                     !ReferenceEquals(node, SelectedNode)))
        {
            _viewportRealization.ReleasePinnedNode(node);
        }
    }

    private void CompletePendingConnection(AuthoringGraphPinViewData? target)
    {
        try
        {
            PendingConnection.Target = target;
            if (_session is null || PendingConnection.Source is null || PendingConnection.Target is null)
            {
                ConnectionStatus = "Drop the connection on a compatible pin.";
                return;
            }
            var source = PendingConnection.Source;
            var targetPin = PendingConnection.Target;
            _session.CreateConnection(source.Node.ProjectionIdentifier, source.PinId,
                targetPin.Node.ProjectionIdentifier, targetPin.PinId);
            ConnectionStatus = "Draft connection created.";
        }
        catch (Exception exception)
        {
            ConnectionStatus = exception.Message;
        }
        finally
        {
            ClearPendingCompatibility();
            PendingConnection.Reset();
            OnPropertyChanged(nameof(ConnectionStatus));
            OnPropertyChanged(nameof(HasConnectionStatus));
        }
    }

    private bool CanCompletePendingConnection(AuthoringGraphPinViewData? target)
    {
        if (_session is null
            || PendingConnection.Source is not { } source
            || target is null)
        {
            PendingConnection.HoverValidation = null;
            return false;
        }

        var result = AuthoringGraphGrammar.Default.Evaluate(
            _session.Document,
            source.Node.ProjectionIdentifier,
            source.PinId,
            target.Node.ProjectionIdentifier,
            target.PinId);
        PendingConnection.HoverTarget = target;
        PendingConnection.HoverValidation = result;
        return result.IsValid;
    }

    private void PendingConnection_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PendingAuthoringConnectionViewData.HoverTarget))
        {
            _ = CanCompletePendingConnection(PendingConnection.HoverTarget);
        }
    }

    private void ApplyPendingCompatibility(AuthoringGraphPinViewData source)
    {
        foreach (var pin in Nodes.SelectMany(node => node.AuthoringPins))
        {
            if (ReferenceEquals(pin, source))
            {
                pin.SetTargetState(AuthoringPinTargetState.Source);
                continue;
            }

            var valid = _session is not null
                && AuthoringGraphGrammar.Default.Evaluate(
                    _session.Document,
                    source.Node.ProjectionIdentifier,
                    source.PinId,
                    pin.Node.ProjectionIdentifier,
                    pin.PinId).IsValid;
            pin.SetTargetState(valid
                ? AuthoringPinTargetState.Compatible
                : AuthoringPinTargetState.Incompatible);
        }
    }

    private void ClearPendingCompatibility()
    {
        foreach (var pin in Nodes.SelectMany(node => node.AuthoringPins))
        {
            pin.SetTargetState(AuthoringPinTargetState.Neutral);
        }
    }

    private void Session_StateChanged(object? sender, EventArgs e) => Refresh(CurrentDocument);

    private void Refresh(NarrativeAuthoringDocument document)
    {
        _document = document;
        _isSynchronizing = true;
        try
        {
            var selectedId = SelectedNode?.ProjectionIdentifier;
            Projection = new AuthoringNarrativeProjectionService().Project(document);
            _conversationContext = AuthoringConversationContextPresentation.Build(
                Projection,
                document,
                _sourceConversationContext);
            _exchangePresentation = NarrativeGraphExchangeAssembler.Build(
                Projection,
                document,
                _conversationContext);
            var draftStageContext = new SkyrimNarrativeStageClusterContext(
                document.Nodes.ToDictionary(
                    node => node.AuthoringNodeId,
                    node => node.SourceProjectionId is { } sourceId
                        && _sourceStageClusterContext?.NodePlacements
                            .TryGetValue(sourceId, out var placement) == true
                            ? placement
                            : new SkyrimNarrativeStagePlacement(
                                SkyrimNarrativeStagePlacementKind.Unassigned,
                                null,
                                "Draft content has no proven source-stage placement."),
                    StringComparer.Ordinal));
            _clusterPresentation = NarrativeGraphClusterPresentation.Build(
                Projection.Nodes.Select(node => node.NodeId),
                _conversationContext,
                _exchangePresentation,
                draftStageContext);
            var existingById = Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                StringComparer.Ordinal);
            var desiredIds = document.Nodes.Select(node => node.AuthoringNodeId)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var stale in Nodes.Where(node =>
                         !desiredIds.Contains(node.ProjectionIdentifier)).ToArray())
            {
                stale.PropertyChanged -= Node_PropertyChanged;
                Nodes.Remove(stale);
            }

            foreach (var node in document.Nodes)
            {
                if (!existingById.TryGetValue(node.AuthoringNodeId, out var view))
                {
                    view = new NarrativeGraphNodeViewData(node);
                    view.PropertyChanged += Node_PropertyChanged;
                    Nodes.Add(view);
                }
                view.BindAuthoringState(node, IsEditMode);
                view.ApplyNpcSpeakerColorContext(_npcSpeakerColorContext);
                view.Location = new Point(node.Position.X, node.Position.Y);
            }
            var byId = Nodes.ToDictionary(value => value.ProjectionIdentifier, StringComparer.Ordinal);
            ConfigureMenus(byId);
            foreach (var oldConnection in Connections)
            {
                oldConnection.Dispose();
            }
            Connections.Clear();
            foreach (var connection in document.Connections.Where(value =>
                byId.ContainsKey(value.SourceNodeId) && byId.ContainsKey(value.TargetNodeId)))
            {
                var view = new NarrativeGraphConnectionViewData(
                    connection, byId[connection.SourceNodeId], byId[connection.TargetNodeId]);
                view.ApplyConversationContext(
                    _conversationContext.ConnectionContexts.GetValueOrDefault(
                        view.Identifier));
                Connections.Add(view);
            }
            NarrativeGraphConnectionViewData.UpdatePinConnectionCounts(
                Nodes, Connections);
            SelectedNode = selectedId is null ? null : Nodes.FirstOrDefault(value => value.ProjectionIdentifier == selectedId);
            ApplyConversationContextToNodes();
        }
        finally
        {
            _isSynchronizing = false;
        }
        var presentationBounds = NarrativeGraphLayoutService
            .CalculatePresentationBounds(
                CreateLayoutRequest(),
                Nodes.ToDictionary(
                    node => node.ProjectionIdentifier,
                    node => new NarrativeWorkbench.GraphLayout
                        .NarrativeGraphLayoutPoint(
                            node.Location.X,
                            node.Location.Y),
                    StringComparer.Ordinal));
        OnPropertyChanged(nameof(Projection));
        OnPropertyChanged(nameof(Conversations));
        OnPropertyChanged(nameof(IsEditMode));
        OnPropertyChanged(nameof(IsAuthoringDocumentDirty));
        OnPropertyChanged(nameof(AuthoringDirtyState));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(CanFitGraph));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyMessage));
        NotifyChoiceInspectorChanged();
        NotifyLegendStateChanged();
            ApplyPresentationFocus();
    }

    private NarrativeGraphLayoutRequest CreateLayoutRequest(
        bool enableDenseClusterPacking = false)
    {
        var menuChoiceCounts = CurrentDocument.NarrativeFlow.DialogueMenus
            .ToDictionary(menu => menu.MenuNodeId,
                menu => menu.Choices.Count,
                StringComparer.Ordinal);
        var nodes = Projection.Nodes.Select(node =>
        {
            var context = _conversationContext.NodeContexts
                .GetValueOrDefault(node.NodeId);
            var label = node.DisplayLabel;
            var layoutProxy = ShowChoiceStacks
                ? _exchangePresentation.ChoiceMenuByNode.GetValueOrDefault(
                    node.NodeId)
                : null;
            var estimatedHeight = node.Kind == AuthoringNodeKind.DialogueEntry
                ? Math.Max(130,
                    NarrativeGraphLayoutService.EstimateNodeHeight(label))
                : NarrativeGraphLayoutService.EstimateNodeHeight(label);
            if (menuChoiceCounts.TryGetValue(node.NodeId, out var choiceCount))
            {
                estimatedHeight = Math.Max(
                    estimatedHeight,
                    92 + (choiceCount
                        > NarrativeGraphNodeViewData.LargeChoiceStackThreshold
                        ? NarrativeGraphNodeViewData.VirtualChoiceViewportHeight
                        : choiceCount * 44));
            }
            return new NarrativeGraphLayoutNode(
                node.NodeId,
                node.Kind == AuthoringNodeKind.Condition
                    ? NarrativeGraphLayoutNodeKind.Condition
                    : NarrativeGraphLayoutNodeKind.Content,
                label,
                node.NodeId,
                node.Kind == AuthoringNodeKind.DialogueEntry
                    ? Math.Max(330,
                        NarrativeGraphLayoutService.EstimateNodeWidth(label))
                    : NarrativeGraphLayoutService.EstimateNodeWidth(label),
                estimatedHeight,
                context?.RegionKey,
                context?.OrderLabel,
                context?.Role switch
                {
                    SkyrimNarrativeTurnNodeRole.Prompt
                        => NarrativeGraphLayoutNodeRole.Prompt,
                    SkyrimNarrativeTurnNodeRole.ChoiceSet
                        => NarrativeGraphLayoutNodeRole.ChoiceSet,
                    SkyrimNarrativeTurnNodeRole.Choice
                        => NarrativeGraphLayoutNodeRole.Choice,
                    SkyrimNarrativeTurnNodeRole.Response
                        => NarrativeGraphLayoutNodeRole.Response,
                    SkyrimNarrativeTurnNodeRole.Condition
                        => NarrativeGraphLayoutNodeRole.Condition,
                    SkyrimNarrativeTurnNodeRole.Terminal
                        => NarrativeGraphLayoutNodeRole.Terminal,
                    SkyrimNarrativeTurnNodeRole.Scene
                        => NarrativeGraphLayoutNodeRole.Scene,
                    SkyrimNarrativeTurnNodeRole.Unresolved
                        => NarrativeGraphLayoutNodeRole.Unresolved,
                    _ => NarrativeGraphLayoutNodeRole.Generic,
                },
                layoutProxy);
        });
        var edges = Projection.Connections.Select(connection =>
        {
            var context = _conversationContext.ConnectionContexts
                .GetValueOrDefault(connection.ConnectionId);
            var kind = context?.RelationshipKind switch
            {
                SkyrimNarrativeTurnRelationshipKind.EntryCandidate
                    => NarrativeGraphLayoutEdgeKind.EntryCandidate,
                SkyrimNarrativeTurnRelationshipKind.MenuTransition
                    => NarrativeGraphLayoutEdgeKind.MenuTransition,
                SkyrimNarrativeTurnRelationshipKind.ChoiceRoute
                    => NarrativeGraphLayoutEdgeKind.Choice,
                SkyrimNarrativeTurnRelationshipKind.ResponseContinuation
                    => NarrativeGraphLayoutEdgeKind.Continuation,
                SkyrimNarrativeTurnRelationshipKind.ReturnOrReoffer
                    => NarrativeGraphLayoutEdgeKind.Return,
                SkyrimNarrativeTurnRelationshipKind.ConditionGate
                    => NarrativeGraphLayoutEdgeKind.Gate,
                SkyrimNarrativeTurnRelationshipKind.Terminal
                    => NarrativeGraphLayoutEdgeKind.Flow,
                SkyrimNarrativeTurnRelationshipKind.Scene
                    => NarrativeGraphLayoutEdgeKind.Scene,
                SkyrimNarrativeTurnRelationshipKind.Unresolved
                    => NarrativeGraphLayoutEdgeKind.Unresolved,
                _ => NarrativeGraphLayoutEdgeKind.Flow,
            };
            return new NarrativeGraphLayoutEdge(
                connection.SourceNodeId,
                connection.TargetNodeId,
                kind,
                context?.Order,
                context?.EvidenceStatus is not SkyrimNarrativeEvidenceStatus.Unresolved);
        }).Concat(CurrentDocument.NarrativeFlow.DialogueMenus.SelectMany(menu =>
            menu.Choices.Select((choice, index) =>
                new NarrativeGraphLayoutEdge(
                    menu.MenuNodeId,
                    choice.ChoiceNodeId,
                    NarrativeGraphLayoutEdgeKind.MenuChoice,
                    index,
                    menu.OrderBasis is DialogueMenuOrderBasis.AuthorDefined
                        or DialogueMenuOrderBasis.ImportedProven))));
        return new NarrativeGraphLayoutRequest(
            nodes,
            edges,
            _exchangePresentation.Exchanges.Select(exchange =>
                exchange.ToLayoutExchange()),
            _clusterPresentation.Clusters,
            enableDenseClusterPacking);
    }

    private void ApplyConversationContextToNodes()
    {
        foreach (var node in Nodes)
        {
            node.ApplyConversationContext(
                _conversationContext.NodeContexts.GetValueOrDefault(
                    node.ProjectionIdentifier));
        }
    }

    private void NotifyLegendStateChanged()
    {
        OnPropertyChanged(nameof(HasLegendFocus));
        OnPropertyChanged(nameof(IsDialogueFocusActive));
        OnPropertyChanged(nameof(IsConditionFocusActive));
        OnPropertyChanged(nameof(IsSceneFocusActive));
        OnPropertyChanged(nameof(IsScriptFocusActive));
        OnPropertyChanged(nameof(IsUnresolvedFocusActive));
    }

    private void ApplyPresentationFocus()
    {
        var hasFocus = _activeLegendCategory is not null
            || SelectedNode is not null;
        var selectedIdentifier = SelectedNode?.ProjectionIdentifier;
        foreach (var node in Nodes)
        {
            var selected = ReferenceEquals(node, SelectedNode);
            var focused = _activeLegendCategory is { } category
                && node.Category == category;
            node.PresentationOpacity = !hasFocus || selected || focused
                ? 1
                : 0.28;
        }
        foreach (var connection in Connections)
        {
            var isSelectedNeighbor = selectedIdentifier is not null
                && (connection.Source.ProjectionIdentifier
                        == selectedIdentifier
                    || connection.Target.ProjectionIdentifier
                        == selectedIdentifier);
            connection.IsSelectedNeighborConnection = isSelectedNeighbor;
            connection.PresentationOpacity = isSelectedNeighbor
                ? 1
                : !hasFocus ? 0.78 : 0.18;
        }
        _viewportRealization.RefreshConnectionPresentation();
    }

    private (AuthoringDialogueMenu Menu, AuthoringDialogueMenuChoice Choice,
        int Index)? SelectedMenuChoice
    {
        get
        {
            if (SelectedNode is null) return null;
            foreach (var menu in CurrentDocument.NarrativeFlow.DialogueMenus)
            for (var index = 0; index < menu.Choices.Count; index++)
                if (menu.Choices[index].ChoiceNodeId == SelectedNode.ProjectionIdentifier)
                    return (menu, menu.Choices[index], index);
            return null;
        }
    }

    private void UpdateSelectedChoice(
        DialogueChoiceReofferPolicy? reofferPolicy = null,
        AvailabilityMatchKind? availabilityMatch = null,
        IEnumerable<AvailabilityPredicateId>? predicateIds = null,
        ResetTriggerId? resetTriggerId = null,
        bool updateResetTrigger = false,
        string? authorNote = null,
        bool updateAuthorNote = false)
    {
        var selected = SelectedMenuChoice;
        if (!CanEditSelectedNode || selected is null || _session is null) return;
        var choice = selected.Value.Choice;
        _session.UpdateDialogueMenuChoice(choice.ChoiceNodeId,
            reofferPolicy ?? choice.ReofferPolicy,
            availabilityMatch ?? choice.AvailabilityMatch,
            predicateIds ?? choice.AvailabilityPredicateIds,
            updateResetTrigger ? resetTriggerId : choice.ResetTriggerId,
            updateAuthorNote ? authorNote : choice.AuthorNote);
    }

    private void SetChoicePredicate(AvailabilityPredicateId id, bool selected)
    {
        var current = SelectedMenuChoice;
        if (current is null) return;
        var ids = current.Value.Choice.AvailabilityPredicateIds.ToList();
        if (selected) { if (!ids.Contains(id)) ids.Add(id); }
        else ids.Remove(id);
        UpdateSelectedChoice(predicateIds: ids);
    }

    private bool MoveSelectedChoice(int delta)
    {
        var selected = SelectedMenuChoice;
        return CanEditSelectedNode && selected is not null
            && _session?.MoveDialogueMenuChoice(
                selected.Value.Choice.ChoiceNodeId,
                selected.Value.Index + delta) == true;
    }

    private void NotifyChoiceInspectorChanged()
    {
        OnPropertyChanged(nameof(IsSelectedDialogueNode));
        OnPropertyChanged(nameof(IsSelectedNpcResponseNode));
        OnPropertyChanged(nameof(IsSelectedPlayerChoiceNode));
        OnPropertyChanged(nameof(IsSelectedDialogueMenuNode));
        OnPropertyChanged(nameof(SelectedDialogueMenuChoiceRows));
        OnPropertyChanged(nameof(CanEditSelectedNode));
        OnPropertyChanged(nameof(SelectedDraftDialogueText));
        OnPropertyChanged(nameof(SelectedChoiceReofferPolicy));
        OnPropertyChanged(nameof(SelectedChoiceAvailabilityMatch));
        OnPropertyChanged(nameof(SelectedChoicePredicates));
        OnPropertyChanged(nameof(ChoiceResetTriggers));
        OnPropertyChanged(nameof(SelectedChoiceResetTrigger));
        OnPropertyChanged(nameof(SelectedChoiceAuthorNote));
        OnPropertyChanged(nameof(SelectedChoiceMenuSummary));
        OnPropertyChanged(nameof(SelectedChoicePathSummary));
        OnPropertyChanged(nameof(CanMoveSelectedChoiceUp));
        OnPropertyChanged(nameof(CanMoveSelectedChoiceDown));
    }

    private void ConfigureMenus(
        IReadOnlyDictionary<string, NarrativeGraphNodeViewData> byId)
    {
        var activeMenuNodeIds = CurrentDocument.NarrativeFlow.DialogueMenus
            .Select(menu => menu.MenuNodeId)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var node in byId.Values)
        {
            if (node.IsDialogueMenu
                && !activeMenuNodeIds.Contains(node.ProjectionIdentifier))
            {
                node.ReconcileMenuChoices([]);
            }
            node.SetEmbeddedChoice(false, ShowChoiceStacks);
        }

        foreach (var menu in CurrentDocument.NarrativeFlow.DialogueMenus)
        {
            if (!byId.TryGetValue(menu.MenuNodeId, out var menuNode)) continue;
            var choices = menu.Choices
                .Where(choice => byId.ContainsKey(choice.ChoiceNodeId))
                .Select((choice, index) => new NarrativeGraphMenuChoiceDefinition(
                    byId[choice.ChoiceNodeId],
                    index + 1,
                    choice.ReofferPolicy,
                    menu.OrderBasis))
                .ToArray();
            menuNode.ReconcileMenuChoices(choices);
            foreach (var choice in menuNode.MenuChoices)
            {
                choice.Node.SetEmbeddedChoice(true, ShowChoiceStacks);
            }
        }
        ApplyPreviewState();
    }

    private void ApplyPreviewState()
    {
        foreach (var row in Nodes.SelectMany(node => node.MenuChoices))
        {
            var definition = CurrentDocument.NarrativeFlow.DialogueMenus
                .SelectMany(menu => menu.Choices)
                .FirstOrDefault(choice => choice.ChoiceNodeId
                    == row.Node.ProjectionIdentifier);
            row.ApplyPreview(
                definition is null || _choicePreview is null
                    ? new DialogueChoicePreviewPresentation(
                        false, true, true, false,
                        definition?.ReofferPolicy
                            != DialogueChoiceReofferPolicy.Unspecified)
                    : _choicePreview.GetPresentation(definition));
        }
    }

    private void Node_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isSynchronizing || !IsEditMode || e.PropertyName != nameof(NarrativeGraphNodeViewData.Location)
            || sender is not NarrativeGraphNodeViewData node) return;
        _session?.PreviewMoveNode(node.ProjectionIdentifier,
            new AuthoringPoint(node.Location.X, node.Location.Y));
    }

    private void SelectNode(string id) => SelectedNode =
        Nodes.FirstOrDefault(value => value.ProjectionIdentifier == id);

    private void SelectedNodes_CollectionChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e)
    {
        if (SelectedNodes.Count == 1)
        {
            SelectedNode = SelectedNodes[0];
            return;
        }

        if (SelectedNode is not null
            && !SelectedNodes.Contains(SelectedNode))
        {
            SelectedNode = null;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
