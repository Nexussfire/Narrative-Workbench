using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Core;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.App.Wpf;

public sealed class NarrativeGraphViewData : INotifyPropertyChanged,
    INarrativeGraphViewportRealization
{
    internal const int DenseGraphNodeThreshold = 50;
    internal const double SemanticZoomThreshold = 0.35;
    internal const double ExtremeSemanticZoomThreshold = 0.16;

    private NarrativeGraphNodeViewData? _selectedNode;
    private bool _isSynchronizingGraphSelection;
    private Point _viewportLocation;
    private double _viewportZoom = 1;
    private bool _isMinimapVisible;
    private bool _useEnhancedConnections = true;
    private NarrativeGraphCategory? _activeLegendCategory;
    private readonly IIdentityResolver _identityResolver;
    private readonly INarrativeExplanationService _explanationService;
    private readonly SkyrimAuthoringConditionPresenter
        _authoringConditionPresenter;
    private readonly SkyrimConditionLibrary _conditionLibrary;
    private readonly SkyrimConditionExpressionFormatter _conditionFormatter;
    private readonly SkyrimNarrativePathCatalog _pathCatalog;
    private readonly SkyrimPluginDialogueAudit _dialogueAudit;
    private NpcSpeakerColorContext _npcSpeakerColorContext =
        NpcSpeakerColorContext.Empty;
    private readonly SkyrimStageNarrativeSummaryService _stageSummaryService =
        new();
    private readonly Dictionary<int, StageNarrativeSummary> _stageSummaries =
        [];
    private readonly IReadOnlyDictionary<int, string?> _stageLogText;
    private StageNarrativeSummary? _activeStageNarrativeSummary;
    private CancellationTokenSource? _stageSummaryCancellation;
    private int _stageSummaryRequestVersion;
    private int _presentationFocusRequestVersion;
    private bool _isStageNarrativeSummaryLoading;
    private string? _stageNarrativeSummaryLoadError;
    private ConditionCategoryOption? _selectedConditionCategory;
    private string _conditionSearchText = string.Empty;
    private IReadOnlyDictionary<string, IReadOnlySet<string>>
        _neighborsByNode;
    private IReadOnlyDictionary<
        string,
        IReadOnlyList<NarrativeGraphConnectionViewData>> _connectionsByNode;
    private readonly HashSet<NarrativeGraphConnectionViewData>
        _denseSelectedConnections = [];
    private bool _denseFullFocusApplied;
    private QuestStageFocusOption _selectedQuestStageFocus =
        QuestStageFocusOption.AllStages;
    private NarrativeExplanation? _selectedExplanation;
    private IAuthoringSession? _authoringSession;
    private bool _isSynchronizingAuthoringLayout;
    private bool _isApplyingViewLayoutHistory;
    private bool _isApplyingAutomaticLayout;
    private bool _isNodeMoveBatchActive;
    private IReadOnlyDictionary<string, Point>? _viewMoveBefore;
    private readonly GraphLayoutHistory _viewLayoutHistory = new();
    private Dictionary<string, Point> _knownNodeLocations =
        new(StringComparer.Ordinal);
    private GraphInteractionMode _historyMode = GraphInteractionMode.View;
    private NarrativeGraphLayoutMode _selectedLayoutMode;
    private bool _hasManualLayoutChanges;
    private GraphInteractionMode _lastInspectorMode = GraphInteractionMode.View;
    private bool _showChoiceStacks = true;
    private DialogueChoicePreviewSession? _choicePreview;
    private SkyrimConditionPreviewEvaluator? _conditionPreviewEvaluator;
    private SkyrimNarrativeConversationContext _conversationContext;
    private NarrativeGraphExchangePresentation _exchangePresentation;
    private readonly SkyrimNarrativeStageClusterContext _stageClusterContext;
    private NarrativeGraphClusterPresentation _clusterPresentation;
    private readonly NarrativeGraphViewportRealization _viewportRealization;

    public NarrativeGraphViewData(
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology topology,
        IIdentityResolver? identityResolver = null,
        INarrativeExplanationService? explanationService = null,
        Quest? quest = null,
        SkyrimPluginDialogueAudit? dialogueAudit = null)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(topology);

        Projection = projection;
        Topology = topology;
        _conversationContext = projection.ConversationContext;
        _exchangePresentation = NarrativeGraphExchangeAssembler.Build(
            projection,
            _conversationContext);
        _stageClusterContext = SkyrimNarrativeStageClusterContext.Build(
            projection,
            topology);
        _clusterPresentation = NarrativeGraphClusterPresentation.Build(
            projection.Nodes.Select(node => node.ProjectionIdentifier),
            _conversationContext,
            _exchangePresentation,
            _stageClusterContext);
        _identityResolver = SkyrimCanonicalIdentityResolver.Wrap(
            identityResolver);
        _explanationService = explanationService
            ?? new SkyrimNarrativeExplanationService();
        _authoringConditionPresenter =
            new SkyrimAuthoringConditionPresenter(_identityResolver);
        _conditionLibrary = SkyrimConditionLibrary.Default;
        _conditionFormatter = new SkyrimConditionExpressionFormatter(
            _identityResolver,
            _conditionLibrary);
        _pathCatalog = SkyrimNarrativePathContextMapper.Map(
            projection,
            topology);
        _dialogueAudit = dialogueAudit
            ?? SkyrimPluginDialogueAudit.Empty(string.Empty);
        _stageLogText = quest?.Stages
            .GroupBy(stage => stage.Number)
            .ToDictionary(group => group.Key, group => group.First().LogText)
            ?? new Dictionary<int, string?>();
        StartConnectionCommand =
            new RelayCommand<AuthoringGraphPinViewData>(
                pin =>
                {
                    if (IsEditMode && pin?.CanStartConnection == true)
                    {
                        PendingConnection.Source = pin;
                        PendingConnection.IsVisible = true;
                        ApplyPendingCompatibility(pin);
                    }
                },
                pin => IsEditMode && pin?.CanStartConnection == true);
        CompleteConnectionCommand =
            new RelayCommand<AuthoringGraphPinViewData>(
                target => CompletePendingConnection(target),
                CanCompletePendingConnection);
        PendingConnection.PropertyChanged += PendingConnection_PropertyChanged;
        BeginMoveCommand = new RelayCommand<object>(
            _ => BeginNodeMove());
        CompleteMoveCommand = new RelayCommand<object>(
            _ => CommitNodeMove());
        var explanations = projection.Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            node => _explanationService.Explain(node, topology),
            StringComparer.Ordinal);
        var pinPlan = SkyrimNarrativePinPlanBuilder.Default.Build(projection);
        _selectedLayoutMode = NarrativeGraphLayout.Recommend(
            projection,
            nodeId => string.Join(
                Environment.NewLine,
                new[]
                {
                    explanations[nodeId].Title,
                    _pathCatalog.Find(nodeId)?.CompactLabel,
                }.Where(value => !string.IsNullOrWhiteSpace(value))),
            _exchangePresentation,
            collapseMenuChoices: true);
        var detailedLayout = NarrativeGraphLayout.CreateDetailed(
            projection,
            _selectedLayoutMode,
            nodeId => string.Join(
                Environment.NewLine,
                new[]
                {
                    explanations[nodeId].Title,
                    _pathCatalog.Find(nodeId)?.CompactLabel,
                }.Where(value => !string.IsNullOrWhiteSpace(value))),
            LayoutOrderKey,
            _conversationContext,
            _exchangePresentation,
            collapseMenuChoices: true,
            clusterPresentation: _clusterPresentation);
        var positions = detailedLayout.Positions;
        Nodes = new ObservableCollection<NarrativeGraphNodeViewData>(
            projection.Nodes
            .Select(node =>
            {
                var explanation = explanations[node.ProjectionIdentifier];
                return new NarrativeGraphNodeViewData(
                    node,
                    explanation.Title,
                    positions[node.ProjectionIdentifier],
                    projection.Diagnostics.Any(diagnostic =>
                        diagnostic.NodeIdentifier
                            == node.ProjectionIdentifier),
                    _pathCatalog.Find(node.ProjectionIdentifier),
                    pinPlan.GetNode(node.ProjectionIdentifier).Pins);
            }));
        SelectedNodes = [];
        SelectedNodes.CollectionChanged += SelectedNodes_CollectionChanged;
        var nodesById = Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            StringComparer.Ordinal);
        ConfigureSourceMenus(projection.DialogueMenus, nodesById);
        Connections = new ObservableCollection<NarrativeGraphConnectionViewData>(
            projection.Connections
            .Select(connection => new NarrativeGraphConnectionViewData(
                connection,
                nodesById[connection.SourceNodeIdentifier],
                nodesById[connection.TargetNodeIdentifier],
                pinPlan.GetConnection(connection.ProjectionIdentifier))));
        _viewportRealization = new NarrativeGraphViewportRealization(
            Nodes,
            Connections);
        foreach (var connection in Connections)
        {
            connection.ApplyConversationContext(
                _conversationContext.ConnectionContexts.GetValueOrDefault(
                    connection.Identifier));
        }
        ApplyConversationContextToNodes();
        NarrativeGraphConnectionViewData.UpdatePinConnectionCounts(
            Nodes,
            Connections);
        _neighborsByNode = BuildNeighborIndex(Nodes, Connections);
        _connectionsByNode = BuildConnectionIndex(Nodes, Connections);
        QuestStageFocusOptions = BuildQuestStageFocusOptions(
            topology,
            Nodes,
            _neighborsByNode);
        foreach (var node in Nodes)
        {
            node.PropertyChanged += Node_PropertyChanged;
        }

        SynchronizeKnownNodeLocations();

        ApplyPresentationFocus();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SkyrimNarrativeProjection Projection { get; }

    public SkyrimQuestTopology Topology { get; }

    public ObservableCollection<NarrativeGraphNodeViewData> Nodes { get; }

    public SkyrimNarrativeConversationContext ConversationContext =>
        _conversationContext;

    internal SkyrimNarrativeStageClusterContext StageClusterContext =>
        _stageClusterContext;

    public ObservableCollection<NarrativeGraphNodeViewData> SelectedNodes
    {
        get;
    }

    public ObservableCollection<NarrativeGraphConnectionViewData> Connections { get; }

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
        ApplyChoicePreviewState();
        OnPropertyChanged(nameof(IsPreviewStateConfigured));
        OnPropertyChanged(nameof(PreviewStateStatus));
        OnPropertyChanged(nameof(ChoicePreviewStatus));
    }

    public void BeginChoicePreview(DialogueMenuId? menuId = null)
    {
        // View-mode source graphs use a detached, transient authoring
        // projection for preview only. It is never attached as a session,
        // persisted, or exposed as an editable surface.
        var document = _authoringSession?.Document
            ?? CreateTransientPreviewDocument();
        _choicePreview = new DialogueChoicePreviewSession(
            document,
            _conditionPreviewEvaluator);
        IsChoicePreviewMode = true;
        var target = menuId
            ?? document.NarrativeFlow.DialogueMenus
                .FirstOrDefault()?.MenuId;
        if (target is not null) _choicePreview.Activate(target);
        ChoicePreviewStatus = target is null
            ? "No authored dialogue menu is available."
            : IsPreviewStateConfigured
                ? "Choice preview uses the explicitly supplied CTDA preview state."
                : "Choice preview is active. Conditions are not evaluated.";
        ApplyChoicePreviewState();
        OnPropertyChanged(nameof(IsChoicePreviewMode));
        OnPropertyChanged(nameof(ChoicePreviewStatus));
    }

    public DialogueChoicePreviewResult? PreviewChoice(string choiceNodeId)
    {
        if (_choicePreview is null || !IsChoicePreviewMode) return null;
        var result = _choicePreview.Select(choiceNodeId);
        ChoicePreviewStatus = result.Message;
        ApplyChoicePreviewState();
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
        ApplyChoicePreviewState();
        OnPropertyChanged(nameof(ChoicePreviewStatus));
    }

    public void EndChoicePreview()
    {
        _choicePreview = null;
        IsChoicePreviewMode = false;
        ChoicePreviewStatus = string.Empty;
        ApplyChoicePreviewState();
        OnPropertyChanged(nameof(IsChoicePreviewMode));
        OnPropertyChanged(nameof(ChoicePreviewStatus));
    }

    private void ConfigureSourceMenus(
        IEnumerable<SkyrimDialogueMenuProjection> menus,
        IReadOnlyDictionary<string, NarrativeGraphNodeViewData> nodesById)
    {
        foreach (var menu in menus)
        {
            if (!nodesById.TryGetValue(menu.ProjectionIdentifier,
                    out var menuNode))
            {
                continue;
            }
            var choices = menu.Choices
                .Where(value => nodesById.ContainsKey(
                    value.ChoiceNodeIdentifier))
                .Select((value, index) => new NarrativeGraphMenuChoiceDefinition(
                    nodesById[value.ChoiceNodeIdentifier],
                    index + 1,
                    DialogueChoiceReofferPolicy.Unspecified,
                    menu.OrderStatus == SkyrimDialogueMenuOrderStatus.Proven
                        ? DialogueMenuOrderBasis.ImportedProven
                        : DialogueMenuOrderBasis.ImportedUnproven))
                .ToArray();
            menuNode.ReconcileMenuChoices(choices);
            foreach (var choice in menuNode.MenuChoices)
            {
                choice.Node.SetEmbeddedChoice(true, ShowChoiceStacks);
            }
        }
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

    private void ConfigureAuthoringMenus()
    {
        if (_authoringSession is null) return;
        var nodesById = Nodes.ToDictionary(
            node => node.ProjectionIdentifier, StringComparer.Ordinal);
        foreach (var menu in _authoringSession.Document.NarrativeFlow.DialogueMenus)
        {
            if (!nodesById.TryGetValue(menu.MenuNodeId, out var menuNode))
            {
                var sourceProjectionId = _authoringSession.Document
                    .FindNode(menu.MenuNodeId)?.SourceProjectionId;
                if (sourceProjectionId is null
                    || !nodesById.TryGetValue(sourceProjectionId, out menuNode))
                    continue;
            }
            var choices = menu.Choices
                .Where(choice => nodesById.ContainsKey(choice.ChoiceNodeId))
                .Select((choice, index) => new NarrativeGraphMenuChoiceDefinition(
                    nodesById[choice.ChoiceNodeId], index + 1,
                    choice.ReofferPolicy, menu.OrderBasis))
                .ToArray();
            menuNode.ReconcileMenuChoices(choices);
            foreach (var choice in menuNode.MenuChoices)
                choice.Node.SetEmbeddedChoice(true, ShowChoiceStacks);
        }
        ApplyChoicePreviewState();
    }

    private void ApplyChoicePreviewState()
    {
        var definitions = _authoringSession?.Document.NarrativeFlow.DialogueMenus
            .SelectMany(menu => menu.Choices)
            .ToDictionary(choice => choice.ChoiceNodeId, StringComparer.Ordinal);
        foreach (var row in Nodes.SelectMany(node => node.MenuChoices))
        {
            AuthoringDialogueMenuChoice? choice = null;
            definitions?.TryGetValue(row.Node.ProjectionIdentifier, out choice);
            row.ApplyPreview(_choicePreview is null
                ? new DialogueChoicePreviewPresentation(
                    false, true, true, false,
                    choice?.ReofferPolicy != DialogueChoiceReofferPolicy.Unspecified)
                : choice is not null
                    ? _choicePreview.GetPresentation(choice)
                    : _choicePreview.GetPresentation(
                        row.Node.ProjectionIdentifier));
        }
    }

    private NarrativeAuthoringDocument CreateTransientPreviewDocument()
    {
        var sourcePlugin = Projection.QuestSourceIdentifier
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            .LastOrDefault()
            ?? Projection.QuestSourceIdentifier;
        var positions = Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            node => new AuthoringPoint(node.Location.X, node.Location.Y),
            StringComparer.Ordinal);
        return new SkyrimNarrativeAuthoringDocumentFactory().Create(
            Projection,
            sourcePlugin,
            null,
            null,
            positions,
            topology: Topology);
    }

    internal event EventHandler? SelectedNodeChanging;

    public NarrativeGraphNodeViewData? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (ReferenceEquals(_selectedNode, value))
            {
                return;
            }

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
            _selectedExplanation = value?.Node is not { } sourceNode
                ? null
                : _explanationService.Explain(sourceNode, Topology);
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedGraphItem));
            OnPropertyChanged(nameof(SelectedNodeTitle));
            OnPropertyChanged(nameof(SelectedNodeSummary));
            OnPropertyChanged(nameof(SelectedNodeCategory));
            OnPropertyChanged(nameof(SelectedNodeConfidence));
            OnPropertyChanged(nameof(SelectedNodeDisplayLabel));
            OnPropertyChanged(nameof(SelectedNodeDialogueText));
            OnPropertyChanged(nameof(SelectedNodeExplanationSections));
            OnPropertyChanged(nameof(SelectedNodeEngineExpression));
            OnPropertyChanged(nameof(SelectedNodeRawContext));
            OnPropertyChanged(nameof(SelectedNodeSources));
            OnPropertyChanged(nameof(SelectedNodeConditions));
            OnPropertyChanged(nameof(SelectedNodeScripts));
            OnPropertyChanged(nameof(SelectedNodeDiagnostics));
            OnPropertyChanged(nameof(SelectedTopicInfo));
            OnPropertyChanged(nameof(HasSelectedTopicInfo));
            OnPropertyChanged(nameof(SelectedTopicInfoBadges));
            OnPropertyChanged(nameof(HasSelectedDialogueMenuContext));
            OnPropertyChanged(nameof(SelectedDialogueMenuDetails));
            OnPropertyChanged(nameof(SelectedPathLabel));
            OnPropertyChanged(nameof(SelectedPathAppliesToLabel));
            OnPropertyChanged(nameof(SelectedPathHierarchy));
            OnPropertyChanged(nameof(SelectedPathOrderLabel));
            OnPropertyChanged(nameof(SelectedPathOrderingEvidence));
            OnPropertyChanged(nameof(SelectedIncomingPathRelationships));
            OnPropertyChanged(nameof(SelectedOutgoingPathRelationships));
            OnPropertyChanged(nameof(SelectedAuthoringStatus));
            OnPropertyChanged(nameof(SelectedAuthoringSourceState));
            OnPropertyChanged(nameof(SelectedAuthoringPins));
            OnPropertyChanged(nameof(SelectedDraftDialogueText));
            OnPropertyChanged(nameof(AvailableSpeakerAliases));
            OnPropertyChanged(nameof(SelectedSpeakerAlias));
            OnPropertyChanged(nameof(CanSelectSpeakerAlias));
            OnPropertyChanged(nameof(SelectedDraftTitle));
            OnPropertyChanged(nameof(SelectedDraftAuthorNote));
            OnPropertyChanged(nameof(SelectedTerminalKind));
            OnPropertyChanged(nameof(SelectedConditionPreset));
            OnPropertyChanged(nameof(SelectedConditionSubject));
            OnPropertyChanged(nameof(SelectedConditionReference));
            OnPropertyChanged(nameof(SelectedConditionValue));
            OnPropertyChanged(nameof(SelectedConditionComparison));
            OnPropertyChanged(nameof(SelectedConditionHasFailBranch));
            OnPropertyChanged(nameof(SelectedConditionAliasId));
            OnPropertyChanged(nameof(SelectedConditionExpression));
            OnPropertyChanged(nameof(SelectedConditionExplanation));
            OnPropertyChanged(nameof(SelectedConditionDefinition));
            OnPropertyChanged(nameof(SelectedConditionFields));
            OnPropertyChanged(nameof(SelectedConditionSupportLevel));
            OnPropertyChanged(nameof(SelectedConditionDiagnostics));
            OnPropertyChanged(nameof(SelectedConditionRunOnTarget));
            OnPropertyChanged(nameof(SelectedConditionComparisonValue));
            OnPropertyChanged(nameof(SelectedConditionGroupOperator));
            OnPropertyChanged(nameof(SelectedConditionGroupSummary));
            OnPropertyChanged(nameof(SelectedDraftConnections));
            OnPropertyChanged(nameof(CanCenterSelectedNode));
            NotifyInspectorPresentationChanged();
            Inspector.SelectNode(CreateInspectorSelectionState());
            ApplyPresentationFocus();
        }
    }

    /// <summary>
    /// Shell-facing selection surface for Nodify.  Transient region items are
    /// intentionally ignored so they can never be assigned to the node-only
    /// inspector selection.
    /// </summary>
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

    public string SelectedNodeDisplayLabel =>
        SelectedNode?.Node?.DisplayLabel
        ?? SelectedNode?.DisplayLabel
        ?? string.Empty;

    public string SelectedNodeTitle =>
        (!string.IsNullOrWhiteSpace(
            SelectedNode?.AuthoringNode?.TitleOverride)
            ? SelectedNode.AuthoringNode.TitleOverride
            : null)
        ?? SelectedStructuredConditionPresentation?.Title
        ?? _selectedExplanation?.Title
        ?? SelectedNode?.DisplayLabel
        ?? "No graph node selected";

    public string SelectedNodeSummary =>
        SelectedStructuredConditionPresentation?.Summary
        ?? _selectedExplanation?.Summary
        ?? (SelectedNode?.AuthoringNode is { IsSourceBacked: false } node
            ? $"{node.DisplayTitle} is a Workbench draft node and does not "
                + "modify the source plugin."
            : null)
        ?? "Select a graph node to inspect its purpose and source context.";

    public string SelectedNodeCategory =>
        _selectedExplanation?.Category.ToString()
        ?? SelectedNode?.Category.ToString()
        ?? string.Empty;

    public string SelectedNodeConfidence =>
        _selectedExplanation?.Confidence.ToString()
        ?? (SelectedNode is null ? string.Empty : "Draft");

    public string SelectedNodeDialogueText =>
        (SelectedNode?.AuthoringNode?.IsEditableInDraft == true
            ? SelectedNode.AuthoringNode.DialogueText
            : null)
        ?? _selectedExplanation?.DialogueText
        ?? string.Empty;

    public IReadOnlyList<NarrativeExplanationSection>
        SelectedNodeExplanationSections =>
            SelectedStructuredConditionPresentation is { } condition
                ?
                [
                    new NarrativeExplanationSection(
                        "Condition details",
                        condition.Details.Select(detail =>
                            new NarrativeExplanationDetail(
                                detail.Label,
                                detail.Value))),
                ]
                : _selectedExplanation?.Sections ?? [];

    public string SelectedNodeEngineExpression =>
        SelectedStructuredConditionPresentation?.EngineExpression
        ?? _selectedExplanation?.EngineExpression
        ?? string.Empty;

    private ConditionExplanationResult?
        SelectedStructuredConditionPresentation =>
            SelectedNode?.AuthoringNode?.Condition is { } condition
                ? _conditionFormatter.Present(
                    SkyrimAuthoringConditionPresenter.NormalizeLegacy(
                        condition),
                    Topology)
                : null;

    public IReadOnlyList<string> SelectedNodeRawContext =>
        _selectedExplanation?.RawSourceContext ?? [];

    public Point ViewportLocation
    {
        get => _viewportLocation;
        set => SetField(ref _viewportLocation, value);
    }

    public double ViewportZoom
    {
        get => _viewportZoom;
        set
        {
            var wasOverview = UsesSemanticZoomOverview;
            var wasExtreme = UsesExtremeSemanticZoomOverview;
            if (_viewportZoom.Equals(value))
            {
                return;
            }

            _viewportZoom = value;
            OnPropertyChanged();

            if (wasOverview != UsesSemanticZoomOverview)
            {
                OnPropertyChanged(nameof(UsesSemanticZoomOverview));
                OnPropertyChanged(nameof(UseEnhancedConnectionRendering));
                OnPropertyChanged(nameof(ConnectionZoomTier));
            }

            if (wasExtreme != UsesExtremeSemanticZoomOverview)
            {
                OnPropertyChanged(nameof(UsesExtremeSemanticZoomOverview));
                OnPropertyChanged(nameof(ConnectionZoomTier));
            }
        }
    }

    public bool IsMinimapVisible
    {
        get => _isMinimapVisible;
        set => SetField(ref _isMinimapVisible, value);
    }

    public NarrativeGraphCategory? ActiveLegendCategory
    {
        get => _activeLegendCategory;
        private set
        {
            if (_activeLegendCategory == value)
            {
                return;
            }

            _activeLegendCategory = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasLegendFocus));
            OnPropertyChanged(nameof(IsDialogueFocusActive));
            OnPropertyChanged(nameof(IsConditionFocusActive));
            OnPropertyChanged(nameof(IsQuestStageFocusActive));
            OnPropertyChanged(nameof(IsSceneFocusActive));
            OnPropertyChanged(nameof(IsScriptFocusActive));
            OnPropertyChanged(nameof(IsUnresolvedFocusActive));
            ApplyPresentationFocus();
        }
    }

    public bool HasLegendFocus =>
        ActiveLegendCategory is not null || IsQuestStageFocusActive;

    public IReadOnlyList<QuestStageFocusOption> QuestStageFocusOptions
        { get; }

    public QuestStageFocusOption SelectedQuestStageFocus
    {
        get => _selectedQuestStageFocus;
        set
        {
            var selected = value ?? QuestStageFocusOption.AllStages;
            if (ReferenceEquals(_selectedQuestStageFocus, selected)
                || _selectedQuestStageFocus == selected)
            {
                return;
            }

            _selectedQuestStageFocus = selected;
            if (!selected.IsAllStages)
            {
                ActiveLegendCategory = null;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(IsQuestStageFocusActive));
            OnPropertyChanged(nameof(ActiveQuestStageFilterLabel));
            RefreshStageNarrativeSummary(selected);
            OnPropertyChanged(nameof(HasLegendFocus));
            RequestPresentationFocus();
        }
    }

    public string ActiveQuestStageFilterLabel =>
        SelectedQuestStageFocus.StageNumber is { } stageNumber
            ? $"QUEST STAGE {stageNumber}"
            : string.Empty;

    public StageNarrativeSummary? ActiveStageNarrativeSummary =>
        _activeStageNarrativeSummary;

    public Task StageNarrativeSummaryLoadTask { get; private set; } =
        Task.CompletedTask;

    public bool IsStageNarrativeSummaryLoading =>
        _isStageNarrativeSummaryLoading;

    public string StageNarrativeSummaryStatus =>
        _stageNarrativeSummaryLoadError is { Length: > 0 } error
            ? error
            : IsStageNarrativeSummaryLoading
                ? "Building stage summary..."
                : string.Empty;

    public bool HasActiveStageNarrativeSummary =>
        ActiveStageNarrativeSummary is not null;

    public string ActiveStageSummaryTitle =>
        ActiveStageNarrativeSummary is { } summary
            ? summary.StageNameOrLogText is { Length: > 0 } text
                ? $"Stage {summary.StageNumber}: {text}"
                : $"Stage {summary.StageNumber}"
            : SelectedQuestStageFocus.StageNumber is { } stageNumber
                ? $"Stage {stageNumber}"
                : string.Empty;

    public IReadOnlyList<StageNarrativeItem> ActiveStageEntries =>
        ActiveStageNarrativeSummary?.Entries ?? [];

    public IReadOnlyList<StageNarrativeItem> ActiveStageContent =>
        ActiveStageNarrativeSummary?.ActiveContent ?? [];

    public IReadOnlyList<StageNarrativeItem> ActiveStageRelatedContent =>
        ActiveStageNarrativeSummary?.RelatedStageIndependentContent ?? [];

    public IReadOnlyList<StageNarrativeItem> ActiveStageOutcomes =>
        ActiveStageNarrativeSummary?.Outcomes ?? [];

    public IReadOnlyList<StageSummaryDiagnostic> ActiveStageDiagnostics =>
        ActiveStageNarrativeSummary?.Diagnostics ?? [];

    public string ActiveStageSummaryMetrics =>
        ActiveStageNarrativeSummary is { } summary
            ? $"{summary.Entries.Count} entry reason(s) | "
                + $"{summary.ActiveContent.Count} active item(s) | "
                + $"{summary.ConditionCount} condition(s) | "
                + $"{summary.Outcomes.Count} outcome(s)"
            : string.Empty;

    public string ActiveStageSourceIdentity =>
        ActiveStageNarrativeSummary?.StageSourceIdentifier ?? string.Empty;

    public bool NavigateToStageSummaryItem(StageNarrativeItem? item)
    {
        if (item?.NavigationTargetNodeIdentifier is not { } nodeIdentifier)
        {
            return false;
        }

        var node = Nodes.FirstOrDefault(candidate =>
            candidate.ProjectionIdentifier == nodeIdentifier);
        if (node is null)
        {
            return false;
        }

        SelectSingleNode(node);
        Inspector.OpenDetails();
        return true;
    }

    public void SelectSingleNode(NarrativeGraphNodeViewData? node)
    {
        _isSynchronizingGraphSelection = true;
        try
        {
            SelectedNodes.Clear();
            if (node is not null)
            {
                SelectedNodes.Add(node);
            }
        }
        finally
        {
            _isSynchronizingGraphSelection = false;
        }

        SelectedNode = node;
    }

    public NarrativeGraphNodeViewData? FindNodeBySourceIdentity(
        string sourceIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        return Nodes.FirstOrDefault(node =>
            node.Node?.SourceIdentities.Any(identity =>
                identity.Identifier == sourceIdentity) == true);
    }

    public GraphInteractionMode InteractionMode =>
        _authoringSession?.Mode ?? GraphInteractionMode.View;

    internal IAuthoringSession? AuthoringSession => _authoringSession;

    public bool IsViewMode =>
        InteractionMode == GraphInteractionMode.View;

    public bool IsEditMode =>
        InteractionMode == GraphInteractionMode.Edit;

    public bool IsAuthoringDocumentDirty =>
        _authoringSession?.IsDirty == true;

    public InspectorViewData Inspector { get; } = new();

    public string AuthoringDirtyState =>
        IsAuthoringDocumentDirty ? "Unsaved draft changes" : "Draft is saved";

    public string DraftPathDisplay =>
        _authoringSession?.DraftPath ?? "Draft not saved";

    public string SelectedAuthoringStatus =>
        SelectedNode?.AuthoringNode?.ChangeState switch
        {
            AuthoringChangeState.Modified => "Draft Modified",
            AuthoringChangeState.New => "Draft New",
            AuthoringChangeState.MarkedForDeletion =>
                "Marked for Deletion",
            _ when SelectedNode?.AuthoringNode is
                {
                    IsSourceBacked: true,
                    SupportsDirectSourceDialogueEditing: true,
                } =>
                "Imported / Draft-editable",
            _ when SelectedNode?.AuthoringNode?.IsSourceBacked == true =>
                "Imported / Source-backed",
            _ => "View-only source projection",
        };

    public string SelectedAuthoringSourceState =>
        SelectedNode?.AuthoringNode is { } node
            ? node.IsSourceBacked
                ? node.SupportsDirectSourceDialogueEditing
                    ? $"Source projection: {node.SourceProjectionId}"
                        + Environment.NewLine
                        + "Supported dialogue fields are edited only in the "
                        + "Workbench draft."
                    : $"Source projection: {node.SourceProjectionId}"
                : "Workbench draft element"
            : "Enter Edit Mode to create a Workbench draft.";

    public IReadOnlyList<AuthoringPinDefinition> SelectedAuthoringPins =>
        IsEditMode
            ? SelectedNode?.AuthoringNode?.Pins ?? []
            : [];

    public bool IsDialogueFocusActive =>
        ActiveLegendCategory == NarrativeGraphCategory.Dialogue;

    public bool IsConditionFocusActive =>
        ActiveLegendCategory == NarrativeGraphCategory.Condition;

    public bool IsQuestStageFocusActive =>
        !SelectedQuestStageFocus.IsAllStages;

    public bool IsSceneFocusActive =>
        ActiveLegendCategory == NarrativeGraphCategory.Scene;

    public bool IsScriptFocusActive =>
        ActiveLegendCategory == NarrativeGraphCategory.Script;

    public bool IsUnresolvedFocusActive =>
        ActiveLegendCategory == NarrativeGraphCategory.Unresolved;

    public bool HasDialogueCategory =>
        HasCategory(NarrativeGraphCategory.Dialogue);

    public bool HasConditionCategory =>
        HasCategory(NarrativeGraphCategory.Condition);

    public bool HasQuestStageCategory =>
        QuestStageFocusOptions.Count > 1;

    public bool HasSceneCategory =>
        HasCategory(NarrativeGraphCategory.Scene);

    public bool HasScriptCategory =>
        HasCategory(NarrativeGraphCategory.Script);

    public bool HasUnresolvedCategory =>
        HasCategory(NarrativeGraphCategory.Unresolved);

    public int EntryCount => Nodes.Count(node => node.IsEntry);

    public int TerminalCount => Nodes.Count(node => node.IsTerminal);

    public string FlowSummary =>
        $"Flow: Left to Right  |  {EntryCount} "
        + $"{(EntryCount == 1 ? "entry" : "entries")}  |  "
        + $"{TerminalCount} "
        + $"{(TerminalCount == 1 ? "end" : "ends")}";

    public bool CanFitGraph => Nodes.Count > 0;

    public IReadOnlyList<NarrativeGraphLayoutMode> LayoutModes { get; } =
        Enum.GetValues<NarrativeGraphLayoutMode>();

    public NarrativeGraphLayoutMode SelectedLayoutMode
    {
        get => _selectedLayoutMode;
        set
        {
            if (_selectedLayoutMode == value)
            {
                return;
            }

            _selectedLayoutMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LayoutModeLabel));
        }
    }

    public string LayoutModeLabel => $"Layout: {SelectedLayoutMode}";

    public bool HasManualLayoutChanges => _hasManualLayoutChanges;

    public bool UsesDenseGraphRendering =>
        Nodes.Count >= DenseGraphNodeThreshold;

    public bool UsesSemanticZoomOverview =>
        UsesDenseGraphRendering && ViewportZoom <= SemanticZoomThreshold;

    public bool UsesExtremeSemanticZoomOverview =>
        UsesDenseGraphRendering
        && ViewportZoom <= ExtremeSemanticZoomThreshold;

    public NarrativeGraphConnectionZoomTier ConnectionZoomTier =>
        UsesExtremeSemanticZoomOverview
            ? NarrativeGraphConnectionZoomTier.Extreme
            : UsesSemanticZoomOverview
                ? NarrativeGraphConnectionZoomTier.Overview
                : NarrativeGraphConnectionZoomTier.Detailed;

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

    public bool UseEnhancedConnectionRendering =>
        UseEnhancedConnections && !UsesSemanticZoomOverview;

    public bool CanCenterSelectedNode => SelectedNode is not null;

    public bool CanUndo => IsEditMode
        ? _authoringSession?.CanUndo == true
        : _viewLayoutHistory.CanUndo;

    public bool CanRedo => IsEditMode
        ? _authoringSession?.CanRedo == true
        : _viewLayoutHistory.CanRedo;

    public string UndoActionLabel =>
        IsEditMode ? "Undo Edit" : "Undo Layout";

    public string RedoActionLabel =>
        IsEditMode ? "Redo Edit" : "Redo Layout";

    public string UndoActionToolTip => IsEditMode
        ? "Undo the last draft action (Ctrl+Z)"
        : "Undo the last node layout change (Ctrl+Z)";

    public string RedoActionToolTip => IsEditMode
        ? "Redo the last draft action (Ctrl+Y or Ctrl+Shift+Z)"
        : "Redo the last node layout change (Ctrl+Y or Ctrl+Shift+Z)";

    public bool IsPlacementActive => Placement.ActiveNodeKind is not null;

    public string ActivePlacementLabel => Placement.ActiveNodeKind is { } kind
        ? $"Place {DefaultTitle(kind)}"
        : "Select";

    public AuthoringPlacementController Placement { get; } = new();

    public PendingAuthoringConnectionViewData PendingConnection { get; } =
        new();

    public ICommand StartConnectionCommand { get; }

    public ICommand CompleteConnectionCommand { get; }

    public ICommand BeginMoveCommand { get; }

    public ICommand CompleteMoveCommand { get; }

    public string ConnectionStatus { get; private set; } = string.Empty;

    public bool HasConnectionStatus =>
        !string.IsNullOrWhiteSpace(ConnectionStatus);

    public IReadOnlyList<AuthoringValidationIssue> ValidationIssues =>
        _authoringSession?.Document.ValidationIssues ?? [];

    public IReadOnlyList<NarrativeGraphConnectionViewData>
        SelectedDraftConnections =>
            SelectedNode is null
                ? []
                : Connections.Where(connection =>
                    connection.AuthoringConnection is
                        { IsSourceBacked: false }
                    && (connection.Source == SelectedNode
                        || connection.Target == SelectedNode))
                    .ToArray();

    public bool CanEditSelectedNode =>
        IsEditMode && SelectedNode?.AuthoringNode?.IsEditableInDraft == true;

    public bool CanModifySelectedNode =>
        IsEditMode
        && SelectedNode?.AuthoringNode is
        {
            IsSourceBacked: true,
            IsEditableInDraft: false,
        } node
        && (node.Kind is AuthoringNodeKind.NpcResponse
                or AuthoringNodeKind.PlayerChoice
            || node.Kind == AuthoringNodeKind.Condition
                && node.Condition?.Instance.SupportLevel
                    == ConditionSupportLevel.FullyRecognized
                && node.ImportedConditionGroup?.IsEditable != false);

    public bool CanRevertSelectedNode =>
        IsEditMode
        && SelectedNode?.AuthoringNode is
        {
            IsSourceBacked: true,
            ChangeState: AuthoringChangeState.Modified
        };

    public bool CanDeleteSelectedNode =>
        IsEditMode && SelectedNode?.AuthoringNode?.IsSourceBacked == false;

    public InspectorOwnershipKind SelectedInspectorOwnership =>
        SelectedNode is { AuthoringNode: null }
            ? InspectorOwnershipKind.Source
            : InspectorPresentation.Ownership(
                SelectedNode?.AuthoringNode,
                CanModifySelectedNode);

    public string SelectedInspectorOwnershipLabel =>
        InspectorPresentation.OwnershipLabel(SelectedInspectorOwnership);

    public InspectorSupportKind SelectedInspectorSupport =>
        InspectorPresentation.Support(
            SelectedNode?.AuthoringNode,
            SelectedNode?.Node);

    public string SelectedInspectorSupportLabel =>
        InspectorPresentation.SupportLabel(SelectedInspectorSupport);

    public string SelectedInspectorSupportReason
    {
        get
        {
            if (SelectedNode?.AuthoringNode?.ImportedConditionGroup
                is { } group)
            {
                var readable = group.ExplanationSupport switch
                {
                    ConditionCapabilitySupport.Full =>
                        "The condition group has full explanation support.",
                    ConditionCapabilitySupport.Partial =>
                        "The condition group remains readable with a partial explanation.",
                    _ => "The condition group cannot currently be explained.",
                };
                return group.IsEditable
                    ? readable
                    : readable + " Authoring is blocked: "
                        + (group.EditLockReason
                            ?? group.UnsupportedReasonCode.ToString());
            }

            return SelectedInspectorSupport switch
            {
                InspectorSupportKind.FullySupported =>
                    "This node can be represented without a known source loss.",
                InspectorSupportKind.PartiallySupported =>
                    SelectedConditionDiagnostics.FirstOrDefault()
                    ?? SelectedNodeDiagnostics.FirstOrDefault()
                    ?? "Some source meaning is preserved but cannot be edited safely.",
                InspectorSupportKind.Unsupported =>
                    SelectedConditionDiagnostics.FirstOrDefault()
                    ?? SelectedNodeDiagnostics.FirstOrDefault()
                    ?? "Authoring support is not implemented for this source node.",
                InspectorSupportKind.InvalidSourceData =>
                    SelectedConditionDiagnostics.FirstOrDefault()
                    ?? "The imported condition data is not valid for editing.",
                _ => string.Empty,
            };
        }
    }

    public string SelectedInspectorSourceIdentity =>
        SelectedNode?.AuthoringNode?.SourceProjectionId
        ?? SelectedNode?.Node?.SourceIdentities.FirstOrDefault()?.Identifier
        ?? SelectedNode?.ProjectionIdentifier
        ?? string.Empty;

    public string InspectorSourceSafetyMessage =>
        IsEditMode
            ? "Editing a Workbench draft. The source plugin and protected baseline remain unchanged."
            : string.Empty;

    public string SelectedEntryRoleSummary =>
        SelectedNode?.AuthoringNode?.Kind == AuthoringNodeKind.DialogueEntry
            ? FormatFlags(SelectedNode.AuthoringNode.EntryRoles)
            : string.Empty;

    public string SelectedSourcePatternSummary =>
        SelectedNode?.AuthoringNode?.SourcePattern.ToString()
        ?? SelectedNode?.Node?.SourcePattern.ToString()
        ?? string.Empty;

    public string SelectedFlowEvidenceSummary =>
        SelectedNode?.AuthoringNode is { } node
            ? $"Goodbye: {(node.EndsConversation ? "yes" : "no")}  |  "
                + $"Continuation: {(node.HasContinuation ? "yes" : "no")}"
            : string.Empty;

    public string SelectedSpeakerOwnershipSummary
    {
        get
        {
            var ownership = SelectedNode?.AuthoringNode?.SpeakerOwnership;
            if (ownership is null)
            {
                return string.Empty;
            }

            var candidates = string.Join(", ", ownership.Candidates.Select(
                candidate => candidate.AliasReference is null
                    ? candidate.DisplayLabel
                    : $"{candidate.DisplayLabel} "
                        + $"({FormatAliasReference(candidate.AliasReference)})"));
            return $"{ownership.Status}: "
                + (string.IsNullOrWhiteSpace(candidates)
                    ? ownership.Diagnostic ?? "No proven speaker"
                    : candidates);
        }
    }

    public IReadOnlyList<string> SelectedImportedConditionGroupDetails =>
        SelectedNode?.AuthoringNode?.ImportedConditionGroup is { } group
            ? new[]
            {
                $"Grouping: {group.Grouping}",
                $"Decode support: {group.DecodeSupport}",
                $"Explanation support: {group.ExplanationSupport}",
                $"Authoring support: {group.AuthoringSupport}",
                $"Unsupported reason code: {group.UnsupportedReasonCode}",
                $"Editable: {(group.IsEditable ? "yes" : "no")}",
            }
                .Append(group.EditLockReason ?? string.Empty)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToArray()
            : [];

    public IReadOnlyList<ConditionMemberCapabilityViewData>
        SelectedConditionMemberCapabilities =>
        SelectedNode?.AuthoringNode?.ImportedConditionGroup?.Members
            .Select(member => new ConditionMemberCapabilityViewData(member))
            .ToArray()
        ?? [];

    public string SelectedInspectorContextLabel
    {
        get
        {
            if (SelectedNode?.Node?.SpeakerDisplayName is { } speakerName)
            {
                return $"{speakerName}  |  {SelectedInspectorSourceIdentity}";
            }
            var speaker = SelectedNodeExplanationSections
                .SelectMany(section => section.Details)
                .FirstOrDefault(detail =>
                    detail.Label.Contains(
                        "speaker",
                        StringComparison.OrdinalIgnoreCase)
                    || detail.Label.Contains(
                        "alias",
                        StringComparison.OrdinalIgnoreCase));
            return speaker is null
                ? SelectedInspectorSourceIdentity
                : $"{speaker.Value}  |  {SelectedInspectorSourceIdentity}";
        }
    }

    public bool HasSelectedNode =>
        SelectedNode is not null;

    public bool IsSelectedDialogueNode =>
        SelectedNode?.AuthoringNode?.Kind is AuthoringNodeKind.NpcResponse
            or AuthoringNodeKind.PlayerChoice
        || SelectedNode?.Node?.Kind is SkyrimNarrativeNodeKind.NpcResponse
            or SkyrimNarrativeNodeKind.PlayerChoice;

    public bool IsSelectedNpcResponseNode =>
        SelectedNode?.AuthoringNode?.Kind == AuthoringNodeKind.NpcResponse
        || SelectedNode?.Node?.Kind == SkyrimNarrativeNodeKind.NpcResponse;

    public bool IsSelectedPlayerChoiceNode =>
        SelectedNode?.AuthoringNode?.Kind == AuthoringNodeKind.PlayerChoice
        || SelectedNode?.Node?.Kind == SkyrimNarrativeNodeKind.PlayerChoice;

    public bool IsSelectedDialogueMenuNode => SelectedNode?.IsDialogueMenu == true;

    public IReadOnlyList<NarrativeGraphMenuChoiceViewData>
        SelectedDialogueMenuChoiceRows =>
        SelectedNode?.MenuChoices ?? [];

    public bool IsSelectedConditionNode =>
        SelectedNode?.AuthoringNode?.Kind == AuthoringNodeKind.Condition
        || SelectedNode?.Node?.Kind == SkyrimNarrativeNodeKind.ConditionGate;

    public bool IsSelectedTerminalNode =>
        SelectedNode?.AuthoringNode?.Kind == AuthoringNodeKind.Terminal
        || SelectedNode?.Node?.Kind == SkyrimNarrativeNodeKind.Terminal;

    public bool IsSelectedSourceOnlyNode =>
        HasSelectedNode
        && !IsSelectedDialogueNode
        && !IsSelectedConditionNode
        && !IsSelectedTerminalNode;

    public string SelectedDraftAvailabilityMessage
    {
        get
        {
            if (!IsEditMode)
            {
                return "Switch to Edit Mode to work with a protected Workbench draft.";
            }
            if (IsSelectedDialogueMenuNode)
            {
                return "Select a choice below to edit its player text, availability, reuse behavior, and authored path.";
            }
            if (CanEditSelectedNode)
            {
                return "Editable fields below affect only the Workbench draft. The source plugin remains unchanged.";
            }
            if (CanModifySelectedNode)
            {
                return "This source-backed node is read-only until it is converted to a Workbench draft modification.";
            }

            return SelectedInspectorSupport is
                InspectorSupportKind.PartiallySupported
                or InspectorSupportKind.Unsupported
                or InspectorSupportKind.InvalidSourceData
                    ? $"Draft editing is locked: {SelectedInspectorSupportReason}"
                    : "Authoring support is not implemented for this node kind.";
        }
    }

    public bool ShowModifySelectedNodeAction =>
        IsEditMode && CanModifySelectedNode;

    public bool ShowRevertSelectedNodeAction =>
        IsEditMode && CanRevertSelectedNode;

    public bool ShowDeleteSelectedNodeAction =>
        IsEditMode && CanDeleteSelectedNode;

    public bool HasDialogueTextChange =>
        SelectedNode?.AuthoringNode is { IsSourceBacked: true } node
        && !string.Equals(
            node.OriginalDialogueText,
            node.DialogueText,
            StringComparison.Ordinal);

    public bool HasTitleChange =>
        SelectedNode?.AuthoringNode is { IsSourceBacked: true } node
        && !string.Equals(
            node.OriginalTitleOverride,
            node.TitleOverride,
            StringComparison.Ordinal);

    public bool HasAuthorNoteChange =>
        SelectedNode?.AuthoringNode is { IsSourceBacked: true } node
        && !string.Equals(
            node.OriginalAuthorNote,
            node.AuthorNote,
            StringComparison.Ordinal);

    public string OriginalDialogueText =>
        SelectedNode?.AuthoringNode?.OriginalDialogueText ?? string.Empty;

    public string OriginalTitleOverride =>
        SelectedNode?.AuthoringNode?.OriginalTitleOverride ?? string.Empty;

    public string OriginalAuthorNote =>
        SelectedNode?.AuthoringNode?.OriginalAuthorNote ?? string.Empty;

    public string SelectedOutgoingSummary
    {
        get
        {
            if (SelectedNode is null)
            {
                return "No node selected.";
            }
            var outgoing = Connections.Count(connection =>
                connection.Source == SelectedNode);
            return outgoing == 0
                ? "No outgoing conversation paths."
                : $"{outgoing} outgoing conversation path(s).";
        }
    }

    public string SelectedPathLabel =>
        SelectedNode?.PathContext?.PathLabel ?? "No proven source path label.";

    public string SelectedPathAppliesToLabel =>
        SelectedNode?.PathContext?.AppliesToPathLabel is { } ownerPath
            ? $"Applies to {ownerPath}"
            : string.Empty;

    public IReadOnlyList<string> SelectedPathHierarchy =>
        SelectedNode?.PathContext?.Hierarchy ?? [];

    public string SelectedPathOrderLabel =>
        SelectedNode?.PathContext?.LocalOrderLabel
        ?? "No source-proven local order.";

    public string SelectedPathOrderingEvidence =>
        SelectedNode?.PathContext?.OrderingEvidence
        ?? "Workbench does not infer a global dialogue sequence.";

    public IReadOnlyList<string> SelectedIncomingPathRelationships =>
        SelectedNode is null
            ? []
            : Connections
                .Where(connection => connection.Target == SelectedNode)
                .OrderBy(connection => connection.Identifier, StringComparer.Ordinal)
                .Select(connection => connection.InspectorLabel)
                .ToArray();

    public IReadOnlyList<string> SelectedOutgoingPathRelationships =>
        SelectedNode is null
            ? []
            : Connections
                .Where(connection => connection.Source == SelectedNode)
                .OrderBy(connection => connection.Identifier, StringComparer.Ordinal)
                .Select(connection => connection.InspectorLabel)
                .ToArray();

    public IReadOnlyList<AuthoringValidationIssue>
        SelectedNodeValidationIssues =>
            SelectedNode is null
                ? []
                : ValidationIssues.Where(issue =>
                    issue.ElementId == SelectedNode.ProjectionIdentifier)
                    .ToArray();

    public bool HasSelectedNodeValidationIssues =>
        SelectedNodeValidationIssues.Count > 0;

    public string SelectedValidationSeverityLabel
    {
        get
        {
            var issues = SelectedNodeValidationIssues;
            if (issues.Any(issue =>
                issue.Severity == AuthoringDiagnosticSeverity.Error))
            {
                return "ERROR";
            }
            if (issues.Any(issue =>
                issue.Severity == AuthoringDiagnosticSeverity.Warning))
            {
                return "WARNING";
            }
            return issues.Count > 0 ? "INFO" : "VALID";
        }
    }

    public string SelectedValidationSummary =>
        SelectedNodeValidationIssues.Count == 0
            ? "No authoring validation issues for this node."
            : string.Join(
                Environment.NewLine,
                SelectedNodeValidationIssues.Select(issue =>
                    $"[{issue.Severity}] {issue.Message}"));

    public string SelectedConditionRawFunction =>
        SelectedNode?.AuthoringNode?.Condition?.Instance.RawSource?.FunctionName
        ?? "(not available)";

    public IReadOnlyList<string> SelectedConditionRawFields =>
        SelectedNode?.AuthoringNode?.Condition?.Instance.RawSource?.Fields
            .Select(rawField => $"{rawField.Key}: {rawField.Value}")
            .ToArray()
        ?? [];

    public string OriginalConditionExpression =>
        SelectedNode?.AuthoringNode?.OriginalCondition is { } condition
            ? _authoringConditionPresenter.Present(condition, Topology).Expression
            : string.Empty;

    public IReadOnlyList<AuthoringTerminalKind> TerminalKinds { get; } =
        Enum.GetValues<AuthoringTerminalKind>();

    public IReadOnlyList<AuthoringConditionPreset> ConditionPresets { get; } =
        Enum.GetValues<AuthoringConditionPreset>();

    public IReadOnlyList<AuthoringComparisonOperator> ComparisonOperators
        { get; } = Enum.GetValues<AuthoringComparisonOperator>();

    public IReadOnlyList<ConditionCategoryOption> ConditionCategories { get; } =
        Enum.GetValues<ConditionCategory>()
            .Where(category =>
                category != ConditionCategory.AdvancedOrUnsupported)
            .Select(category => new ConditionCategoryOption(
                category,
                SkyrimConditionLibrary.CategoryLabel(category)))
            .ToArray();

    public IReadOnlyList<ConditionRunOnTargetKind> ConditionRunOnTargets
        { get; } = Enum.GetValues<ConditionRunOnTargetKind>();

    public IReadOnlyList<ConditionRunOnTargetKind>
        SelectedConditionRunOnTargets =>
            SelectedConditionDefinition?.SupportedRunOnTargets
            ?? ConditionRunOnTargets;

    public IReadOnlyList<AuthoringComparisonOperator>
        SelectedConditionComparisonOperators =>
            SelectedConditionDefinition?.SupportedComparisons
            ?? ComparisonOperators;

    public IReadOnlyList<ConditionLogicOperator> ConditionLogicOperators
        { get; } = Enum.GetValues<ConditionLogicOperator>();

    public ConditionCategoryOption? SelectedConditionCategory
    {
        get
        {
            var definition = SelectedConditionDefinition;
            return _selectedConditionCategory
                ?? ConditionCategories.FirstOrDefault(option =>
                    option.Category == definition?.Category);
        }
        set
        {
            if (_selectedConditionCategory == value)
            {
                return;
            }
            _selectedConditionCategory = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FilteredConditionDefinitions));
        }
    }

    public string ConditionSearchText
    {
        get => _conditionSearchText;
        set
        {
            if (_conditionSearchText == value)
            {
                return;
            }
            _conditionSearchText = value ?? string.Empty;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FilteredConditionDefinitions));
        }
    }

    public IReadOnlyList<ConditionDefinition> FilteredConditionDefinitions
    {
        get
        {
            var values = _conditionLibrary.Search(ConditionSearchText);
            var category = SelectedConditionCategory?.Category;
            return category is null
                ? values
                : values.Where(definition =>
                    definition.Category == category).ToArray();
        }
    }

    public ConditionDefinition? SelectedConditionDefinition
    {
        get
        {
            var condition = SelectedNode?.AuthoringNode?.Condition;
            return condition is null
                ? null
                : _conditionLibrary.Find(
                    SkyrimAuthoringConditionPresenter.NormalizeLegacy(
                        condition).DefinitionId);
        }
        set
        {
            var node = SelectedNode?.AuthoringNode;
            if (!CanEditSelectedNode || node is null || value is null)
            {
                return;
            }
            var current = node.Condition is null
                ? null
                : SkyrimAuthoringConditionPresenter.NormalizeLegacy(
                    node.Condition);
            if (current?.DefinitionId == value.Id)
            {
                return;
            }

            var instance = _conditionLibrary.CreateDefault(value);
            var previousCategory = _selectedConditionCategory;
            _selectedConditionCategory = ConditionCategories
                .FirstOrDefault(option => option.Category == value.Category);
            if (!UpdateSelectedNode(
                node.DialogueText,
                node.AuthorNote,
                node.TitleOverride,
                node.TerminalKind,
                new AuthoringCondition(instance)))
            {
                _selectedConditionCategory = previousCategory;
                return;
            }

            NotifyConditionEditorChanged();
        }
    }

    public IReadOnlyList<ConditionEditorFieldViewData>
        SelectedConditionFields
    {
        get
        {
            var condition = SelectedNode?.AuthoringNode?.Condition;
            var definition = SelectedConditionDefinition;
            if (condition is null || definition is null)
            {
                return [];
            }
            var instance =
                SkyrimAuthoringConditionPresenter.NormalizeLegacy(condition);
            var validation = _conditionLibrary.Validate(
                instance,
                SelectedNode?.ProjectionIdentifier).Issues;
            var original = SelectedNode?.AuthoringNode?.OriginalCondition is { }
                originalCondition
                ? SkyrimAuthoringConditionPresenter.NormalizeLegacy(
                    originalCondition)
                : null;
            return definition.Parameters
                .Select(parameter => new ConditionEditorFieldViewData(
                    parameter,
                    instance.GetParameter(parameter.ParameterId),
                    UpdateConditionField,
                    validation.Where(issue =>
                        issue.ParameterId == parameter.ParameterId)
                        .Select(issue => issue.Message),
                    original is not null
                    && !Equals(
                        original.GetParameter(parameter.ParameterId),
                        instance.GetParameter(parameter.ParameterId))))
                .ToArray();
        }
    }

    public string SelectedConditionSupportLevel =>
        SelectedNode?.AuthoringNode?.Condition?.Instance.SupportLevel.ToString()
        ?? "No definition";

    public IReadOnlyList<string> SelectedConditionDiagnostics
    {
        get
        {
            var condition = SelectedNode?.AuthoringNode?.Condition;
            if (condition is null)
            {
                return ["Select a condition definition."];
            }
            var instance =
                SkyrimAuthoringConditionPresenter.NormalizeLegacy(condition);
            return _conditionLibrary.Validate(
                    instance,
                    SelectedNode?.ProjectionIdentifier)
                .Issues.Select(issue => issue.Message)
                .ToArray();
        }
    }

    public ConditionRunOnTargetKind SelectedConditionRunOnTarget
    {
        get => SelectedNode?.AuthoringNode?.Condition?.Instance.RunOnTarget
            ?? ConditionRunOnTargetKind.Subject;
        set => UpdateStructuredCondition(instance =>
            new ConditionInstance(
                instance.DefinitionId,
                instance.ParameterValues.Values,
                value,
                instance.ComparisonOperator,
                instance.ComparisonValue,
                instance.LogicGroupId,
                instance.SupportLevel,
                instance.RawSource,
                instance.SourceIdentity,
                AuthoringChangeState.Modified,
                instance.AuthorNote));
    }

    public string? SelectedConditionComparisonValue
    {
        get => SelectedNode?.AuthoringNode?.Condition?.Instance.ComparisonValue;
        set => UpdateStructuredCondition(instance =>
            new ConditionInstance(
                instance.DefinitionId,
                instance.ParameterValues.Values,
                instance.RunOnTarget,
                instance.ComparisonOperator,
                value,
                instance.LogicGroupId,
                instance.SupportLevel,
                instance.RawSource,
                instance.SourceIdentity,
                AuthoringChangeState.Modified,
                instance.AuthorNote));
    }

    public ConditionLogicOperator SelectedConditionGroupOperator
    {
        get => SelectedNode is null
            ? ConditionLogicOperator.AllOf
            : _authoringSession?.Document.ConditionGroups
                .FirstOrDefault(group =>
                    group.TargetNodeId == SelectedNode.ProjectionIdentifier)
                ?.Operator
                ?? ConditionLogicOperator.AllOf;
        set
        {
            if (SelectedNode is null || _authoringSession is null)
            {
                return;
            }
            _authoringSession.SetConditionGroupOperator(
                SelectedNode.ProjectionIdentifier,
                value);
        }
    }

    public string SelectedConditionGroupSummary =>
        SelectedConditionGroupOperator == ConditionLogicOperator.AllOf
            ? "All conditions must pass."
            : "At least one condition must pass.";

    public bool HasSelectedConditionGroup =>
        SelectedNode is not null
        && _authoringSession?.Document.ConditionGroups.Any(group =>
            group.TargetNodeId == SelectedNode.ProjectionIdentifier) == true;

    public string? SelectedDraftDialogueText
    {
        get => SelectedNode?.AuthoringNode?.DialogueText;
        set => UpdateSelectedEditable(dialogueText: value);
    }

    public IReadOnlyList<NarrativeFlowChoice<DialogueChoiceReofferPolicy>>
        ChoiceReofferPolicies => NarrativeFlowDisplayText.ChoiceReofferPolicies;

    public NarrativeFlowChoice<DialogueChoiceReofferPolicy> SelectedChoiceReofferPolicy
    {
        get => NarrativeFlowDisplayText.Find(
            ChoiceReofferPolicies,
            SelectedMenuChoice?.Choice.ReofferPolicy
                ?? DialogueChoiceReofferPolicy.Unspecified);
        set
        {
            if (value is not null)
            {
                UpdateSelectedMenuChoice(reofferPolicy: value.Value);
            }
        }
    }

    public IReadOnlyList<NarrativeFlowChoice<AvailabilityMatchKind>>
        ChoiceAvailabilityMatches => NarrativeFlowDisplayText.AvailabilityMatches;

    public NarrativeFlowChoice<AvailabilityMatchKind> SelectedChoiceAvailabilityMatch
    {
        get => NarrativeFlowDisplayText.Find(
            ChoiceAvailabilityMatches,
            SelectedMenuChoice?.Choice.AvailabilityMatch
                ?? AvailabilityMatchKind.AllOf);
        set
        {
            if (value is not null)
            {
                UpdateSelectedMenuChoice(availabilityMatch: value.Value);
            }
        }
    }

    public IReadOnlyList<DialogueChoicePredicateOptionViewData>
        SelectedChoicePredicates
    {
        get
        {
            var selected = SelectedMenuChoice;
            if (selected is null || _authoringSession is null)
            {
                return [];
            }

            return _authoringSession.Document.NarrativeFlow.AvailabilityPredicates
                .Where(predicate => predicate.ConversationId
                    == selected.Value.Menu.ConversationId)
                .OrderBy(predicate => predicate.PredicateId.Value,
                    StringComparer.Ordinal)
                .Select(predicate => new DialogueChoicePredicateOptionViewData(
                    predicate.PredicateId,
                    NarrativeFlowDisplayText.Label(predicate.Kind),
                    predicate.TargetAuthoringId ?? "No target selected",
                    selected.Value.Choice.AvailabilityPredicateIds.Contains(
                        predicate.PredicateId),
                    SetSelectedChoicePredicate))
                .ToArray();
        }
    }

    public IReadOnlyList<DialogueChoiceResetTriggerOptionViewData>
        ChoiceResetTriggers
    {
        get
        {
            var values = _authoringSession?.Document.NarrativeFlow.ResetTriggers
                .OrderBy(trigger => trigger.Description,
                    StringComparer.OrdinalIgnoreCase)
                .Select(trigger => new DialogueChoiceResetTriggerOptionViewData(
                    trigger.ResetTriggerId,
                    trigger.Description))
                .ToArray()
                ?? [];
            return [DialogueChoiceResetTriggerOptionViewData.None, .. values];
        }
    }

    public DialogueChoiceResetTriggerOptionViewData SelectedChoiceResetTrigger
    {
        get
        {
            var id = SelectedMenuChoice?.Choice.ResetTriggerId;
            return ChoiceResetTriggers.FirstOrDefault(option => option.Id == id)
                ?? DialogueChoiceResetTriggerOptionViewData.None;
        }
        set => UpdateSelectedMenuChoice(resetTriggerId: value?.Id,
            updateResetTrigger: true);
    }

    public string? SelectedChoiceAuthorNote
    {
        get => SelectedMenuChoice?.Choice.AuthorNote;
        set => UpdateSelectedMenuChoice(authorNote: value,
            updateAuthorNote: true);
    }

    public string SelectedChoiceMenuSummary
    {
        get
        {
            var selected = SelectedMenuChoice;
            if (selected is null)
            {
                return "This player choice is not assigned to a dialogue menu.";
            }
            return $"Choice {selected.Value.Index + 1} of "
                + $"{selected.Value.Menu.Choices.Count} in menu "
                + $"{selected.Value.Menu.MenuId.Value}.";
        }
    }

    public string SelectedChoicePathSummary
    {
        get
        {
            if (SelectedNode is null)
            {
                return string.Empty;
            }
            var outgoing = _authoringSession?.Document.Connections
                .Where(connection => connection.SourceNodeId
                    == SelectedNode.ProjectionIdentifier)
                .Select(connection => NarrativeFlowDisplayText.Label(
                    connection.Kind))
                .Distinct(StringComparer.Ordinal)
                .ToArray()
                ?? [];
            return outgoing.Length == 0
                ? "No authored outgoing path."
                : string.Join(", ", outgoing);
        }
    }

    public bool CanMoveSelectedChoiceUp =>
        CanEditSelectedNode && SelectedMenuChoice is { Index: > 0 };

    public bool CanMoveSelectedChoiceDown =>
        CanEditSelectedNode && SelectedMenuChoice is { } selected
        && selected.Index < selected.Menu.Choices.Count - 1;

    public bool MoveSelectedChoiceUp() => MoveSelectedChoice(-1);

    public bool MoveSelectedChoiceDown() => MoveSelectedChoice(1);

    public IReadOnlyList<SpeakerAliasOptionViewData> AvailableSpeakerAliases
    {
        get
        {
            var slots = _authoringSession?.Document.BindingSlots
                .Where(slot => slot.IsActorCompatible)
                .OrderBy(
                    slot => slot.AliasName,
                    StringComparer.OrdinalIgnoreCase)
                .ThenBy(slot => slot.AliasId.Value, StringComparer.Ordinal)
                .Select(slot => new SpeakerAliasOptionViewData(
                    slot.AliasName,
                    CreateAliasReference(slot),
                    slot.Ownership))
                .ToArray()
                ?? [];
            return
            [
                SpeakerAliasOptionViewData.None,
                .. slots,
            ];
        }
    }

    public SpeakerAliasOptionViewData SelectedSpeakerAlias
    {
        get
        {
            var reference = SelectedNode?.AuthoringNode
                ?.SpeakerAliasReference;
            return AvailableSpeakerAliases.FirstOrDefault(option =>
                    AliasReferenceEquals(option.Reference, reference))
                ?? SpeakerAliasOptionViewData.None;
        }
        set
        {
            if (!CanSelectSpeakerAlias
                || SelectedNode?.AuthoringNode is not { } node
                || value is null
                || AliasReferenceEquals(
                    node.SpeakerAliasReference,
                    value.Reference))
            {
                return;
            }

            _authoringSession?.SetNodeSpeakerAlias(
                node.AuthoringNodeId,
                value.Reference);
        }
    }

    public bool CanSelectSpeakerAlias =>
        CanEditSelectedNode && IsSelectedNpcResponseNode;

    public string? SelectedDraftTitle
    {
        get => SelectedNode?.AuthoringNode?.TitleOverride;
        set => UpdateSelectedEditable(titleOverride: value);
    }

    public string? SelectedDraftAuthorNote
    {
        get => SelectedNode?.AuthoringNode?.AuthorNote;
        set => UpdateSelectedEditable(authorNote: value);
    }

    public AuthoringTerminalKind SelectedTerminalKind
    {
        get => SelectedNode?.AuthoringNode?.TerminalKind
            ?? AuthoringTerminalKind.Unspecified;
        set => UpdateSelectedEditable(terminalKind: value);
    }

    public AuthoringConditionPreset SelectedConditionPreset
    {
        get => SelectedNode?.AuthoringNode?.Condition?.Preset
            ?? AuthoringConditionPreset.ActorIdentity;
        set => UpdateCondition(condition =>
            new AuthoringCondition(value));
    }

    public string? SelectedConditionSubject
    {
        get => SelectedNode?.AuthoringNode?.Condition?.Subject;
        set => UpdateCondition(condition => new AuthoringCondition(
            condition.Preset, value, condition.Reference,
            condition.Comparison, condition.Value, condition.AliasId,
            condition.HasFailBranch));
    }

    public string? SelectedConditionReference
    {
        get => SelectedNode?.AuthoringNode?.Condition?.Reference;
        set => UpdateCondition(condition => new AuthoringCondition(
            condition.Preset, condition.Subject, value,
            condition.Comparison, condition.Value, condition.AliasId,
            condition.HasFailBranch));
    }

    public string? SelectedConditionValue
    {
        get => SelectedNode?.AuthoringNode?.Condition?.Value;
        set => UpdateCondition(condition => new AuthoringCondition(
            condition.Preset, condition.Subject, condition.Reference,
            condition.Comparison, value, condition.AliasId,
            condition.HasFailBranch));
    }

    public AuthoringComparisonOperator SelectedConditionComparison
    {
        get => SelectedNode?.AuthoringNode?.Condition?.Instance
            .ComparisonOperator
            ?? AuthoringComparisonOperator.Equal;
        set => UpdateStructuredCondition(instance =>
            new ConditionInstance(
                instance.DefinitionId,
                instance.ParameterValues.Values,
                instance.RunOnTarget,
                value,
                instance.ComparisonValue,
                instance.LogicGroupId,
                instance.SupportLevel,
                instance.RawSource,
                instance.SourceIdentity,
                AuthoringChangeState.Modified,
                instance.AuthorNote));
    }

    public bool SelectedConditionHasFailBranch
    {
        get => SelectedNode?.AuthoringNode?.Condition?.HasFailBranch == true;
        set => UpdateCondition(condition => new AuthoringCondition(
            condition.Preset, condition.Subject, condition.Reference,
            condition.Comparison, condition.Value, condition.AliasId, value));
    }

    public string SelectedConditionAliasId
    {
        get => SelectedNode?.AuthoringNode?.Condition?.AliasId?.ToString()
            ?? string.Empty;
        set
        {
            var aliasId = int.TryParse(value, out var parsed)
                ? parsed
                : (int?)null;
            UpdateCondition(condition => new AuthoringCondition(
                condition.Preset, condition.Subject, condition.Reference,
                condition.Comparison, condition.Value, aliasId,
                condition.HasFailBranch));
        }
    }

    public string SelectedConditionExpression =>
        _authoringConditionPresenter.Present(
            SelectedNode?.AuthoringNode?.Condition,
            Topology).Expression;

    public string SelectedConditionExplanation =>
        _authoringConditionPresenter.Present(
            SelectedNode?.AuthoringNode?.Condition,
            Topology).Explanation;

    public bool CanFocusEntryPoints => EntryCount > 0;

    public bool CanFocusTerminalNodes => TerminalCount > 0;

    public IReadOnlyList<NarrativeGraphNodeViewData> EntryNodes =>
        Nodes.Where(node => node.IsEntry).ToArray();

    public IReadOnlyList<NarrativeGraphNodeViewData> TerminalNodes =>
        Nodes.Where(node => node.IsTerminal).ToArray();

    public void ToggleLegendFocus(NarrativeGraphCategory category)
    {
        if (!SelectedQuestStageFocus.IsAllStages)
        {
            _selectedQuestStageFocus = QuestStageFocusOption.AllStages;
            OnPropertyChanged(nameof(SelectedQuestStageFocus));
            OnPropertyChanged(nameof(IsQuestStageFocusActive));
            OnPropertyChanged(nameof(ActiveQuestStageFilterLabel));
            RefreshStageNarrativeSummary(_selectedQuestStageFocus);
        }

        ActiveLegendCategory = ActiveLegendCategory == category
            ? null
            : category;
    }

    public void ClearLegendFocus()
    {
        if (!SelectedQuestStageFocus.IsAllStages)
        {
            _selectedQuestStageFocus = QuestStageFocusOption.AllStages;
            OnPropertyChanged(nameof(SelectedQuestStageFocus));
            OnPropertyChanged(nameof(IsQuestStageFocusActive));
            OnPropertyChanged(nameof(ActiveQuestStageFilterLabel));
            RefreshStageNarrativeSummary(_selectedQuestStageFocus);
        }

        ActiveLegendCategory = null;
        OnPropertyChanged(nameof(HasLegendFocus));
        ApplyPresentationFocus();
    }

    public bool HasCategory(NarrativeGraphCategory category) =>
        Nodes.Any(node => node.Category == category);

    internal void ApplyNpcSpeakerColorContext(
        IEnumerable<SkyrimNpcQuestAssociation>? associations)
    {
        _npcSpeakerColorContext = NpcSpeakerColorContext.Create(associations);
        foreach (var node in Nodes)
        {
            node.ApplyNpcSpeakerColorContext(_npcSpeakerColorContext);
        }
    }

    public void AttachAuthoringSession(IAuthoringSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (ReferenceEquals(_authoringSession, session))
        {
            RefreshAuthoringState();
            return;
        }

        if (_authoringSession is not null)
        {
            _authoringSession.StateChanged -= AuthoringSession_StateChanged;
        }

        var positionsBeforeAttach = CaptureNodeLocations();
        _authoringSession = session;
        _authoringSession.StateChanged += AuthoringSession_StateChanged;
        RefreshAuthoringState();
        if (Nodes.Any(node => positionsBeforeAttach.TryGetValue(
                node.ProjectionIdentifier,
                out var previous) && previous != node.Location))
        {
            _hasManualLayoutChanges = true;
            OnPropertyChanged(nameof(HasManualLayoutChanges));
        }
    }

    public void EnterEditMode()
    {
        _authoringSession?.EnterEditMode();
    }

    public void EnterViewMode()
    {
        _authoringSession?.EnterViewMode();
    }

    public void RefreshAuthoringState()
    {
        SynchronizeHistoryMode();
        _isSynchronizingAuthoringLayout = true;
        try
        {
            SynchronizeDraftElements();
            foreach (var node in Nodes)
            {
                var authoringNode = _authoringSession?.Document.FindNode(
                    node.ProjectionIdentifier)
                    ?? _authoringSession?.Document.Nodes.FirstOrDefault(value =>
                        value.SourceProjectionId == node.ProjectionIdentifier);
                node.BindAuthoringState(authoringNode, IsEditMode);
                node.ApplyNpcSpeakerColorContext(_npcSpeakerColorContext);
                if (authoringNode is not null)
                {
                    if (authoringNode.Condition is { } condition
                        && string.IsNullOrWhiteSpace(
                            authoringNode.TitleOverride))
                    {
                        node.SetDynamicTitle(
                            _conditionFormatter.Present(
                                SkyrimAuthoringConditionPresenter
                                    .NormalizeLegacy(condition),
                                Topology).Title);
                    }
                    node.Location = new Point(
                        authoringNode.Position.X,
                        authoringNode.Position.Y);
                }
            }
            ConfigureAuthoringMenus();
            NarrativeGraphConnectionViewData.UpdatePinConnectionCounts(
                Nodes, Connections);
        }
        finally
        {
            _isSynchronizingAuthoringLayout = false;
            SynchronizeKnownNodeLocations();
        }

        OnPropertyChanged(nameof(InteractionMode));
        OnPropertyChanged(nameof(IsViewMode));
        OnPropertyChanged(nameof(IsEditMode));
        OnPropertyChanged(nameof(IsAuthoringDocumentDirty));
        OnPropertyChanged(nameof(AuthoringDirtyState));
        OnPropertyChanged(nameof(DraftPathDisplay));
        OnPropertyChanged(nameof(SelectedAuthoringStatus));
        OnPropertyChanged(nameof(SelectedAuthoringSourceState));
        OnPropertyChanged(nameof(SelectedAuthoringPins));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoActionLabel));
        OnPropertyChanged(nameof(RedoActionLabel));
        OnPropertyChanged(nameof(UndoActionToolTip));
        OnPropertyChanged(nameof(RedoActionToolTip));
        OnPropertyChanged(nameof(CanEditSelectedNode));
        OnPropertyChanged(nameof(CanModifySelectedNode));
        OnPropertyChanged(nameof(CanRevertSelectedNode));
        OnPropertyChanged(nameof(CanDeleteSelectedNode));
        OnPropertyChanged(nameof(ValidationIssues));
        OnPropertyChanged(nameof(FlowSummary));
        OnPropertyChanged(nameof(SelectedConditionExpression));
        OnPropertyChanged(nameof(SelectedConditionExplanation));
        OnPropertyChanged(nameof(SelectedDraftConnections));
        OnPropertyChanged(nameof(SelectedNodeTitle));
        OnPropertyChanged(nameof(SelectedNodeDisplayLabel));
        OnPropertyChanged(nameof(SelectedNodeDialogueText));
        OnPropertyChanged(nameof(SelectedDraftDialogueText));
        OnPropertyChanged(nameof(AvailableSpeakerAliases));
        OnPropertyChanged(nameof(SelectedSpeakerAlias));
        OnPropertyChanged(nameof(CanSelectSpeakerAlias));
        OnPropertyChanged(nameof(SelectedDraftTitle));
        OnPropertyChanged(nameof(SelectedDraftAuthorNote));
        OnPropertyChanged(nameof(SelectedTerminalKind));
        OnPropertyChanged(nameof(SelectedConditionPreset));
        OnPropertyChanged(nameof(SelectedConditionAliasId));
        OnPropertyChanged(nameof(SelectedConditionSubject));
        OnPropertyChanged(nameof(SelectedConditionReference));
        OnPropertyChanged(nameof(SelectedConditionValue));
        OnPropertyChanged(nameof(SelectedConditionComparison));
        OnPropertyChanged(nameof(SelectedConditionHasFailBranch));
        OnPropertyChanged(nameof(HasSelectedConditionGroup));
        OnPropertyChanged(nameof(SelectedConditionGroupOperator));
        OnPropertyChanged(nameof(SelectedConditionGroupSummary));
        NotifyConditionEditorChanged();
        NotifyInspectorPresentationChanged();
        var mode = InteractionMode;
        if (_lastInspectorMode != mode)
        {
            _lastInspectorMode = mode;
            Inspector.UpdateMode(CreateInspectorSelectionState());
        }
        ApplyPresentationFocus();
    }

    public IReadOnlyList<string> SelectedNodeSources =>
        SelectedNode?.Node?.SourceIdentities
            .Select(FormatSourceIdentity)
            .ToArray()
        ?? [];

    private string FormatSourceIdentity(
        SkyrimTopologySourceIdentity identity)
    {
        return _identityResolver.TryResolve(
            identity.Identifier,
            out var resolved)
            ? $"{resolved.HumanReadableLabel}{Environment.NewLine}"
                + $"{resolved.TechnicalLabel}{Environment.NewLine}"
                + $"Raw: {resolved.RawIdentity} [{identity.Scope}]"
            : $"[Unresolved {identity.Identifier}] "
                + $"[{identity.SourcePlugin}; {identity.Scope}]";
    }

    public IReadOnlyList<string> SelectedNodeConditions =>
        SelectedNode?.Node?.Conditions
        ?? (SelectedNode?.AuthoringNode?.Condition is null
            ? []
            : ["Draft condition preset: "
                + SelectedNode.AuthoringNode.Condition.Preset]);

    public IReadOnlyList<string> SelectedNodeScripts =>
        _selectedExplanation is not null
            ? _selectedExplanation.ScriptsOrFragments
            : SelectedNode is null
            ? []
            : SelectedNode.Node?.SourceIdentities
                .SelectMany(identity =>
                    Topology.GetOutgoing(identity.Identifier))
                .Where(relationship =>
                    relationship.Kind
                        == SkyrimTopologyRelationshipKind.HasScriptOrFragment)
                .Select(relationship =>
                    Topology.FindElement(relationship.TargetIdentifier)
                        ?.DisplayLabel)
                .Where(label => !string.IsNullOrWhiteSpace(label))
                .Cast<string>()
                .Distinct(StringComparer.Ordinal)
                .ToArray()
                ?? [];

    public SkyrimInfoInterpretation? SelectedTopicInfo =>
        SelectedNode?.Node?.SourceIdentities
            .Select(identity => identity.Identifier)
            .Select(identity => _dialogueAudit.TryGetInfo(
                    identity,
                    out var info)
                ? info
                : null)
            .FirstOrDefault(info => info is not null);

    public bool HasSelectedTopicInfo => SelectedTopicInfo is not null;

    public IReadOnlyList<string> SelectedTopicInfoBadges
    {
        get
        {
            if (SelectedTopicInfo is not { } info)
            {
                return [];
            }

            return Array.AsReadOnly(info.BehaviorLabels
                .Concat(info.ReusesSharedResponseData
                    ? ["Shared response data"]
                    : [])
                .Concat(info.VmadEvidence.IsPresent
                    ? ["VMAD / fragment evidence"]
                    : [])
                .ToArray());
        }
    }

    public bool HasSelectedDialogueMenuContext =>
        SelectedDialogueMenuDetails.Count > 0;

    public IReadOnlyList<string> SelectedDialogueMenuDetails
    {
        get
        {
            if (SelectedNode is null) return [];
            var source = Projection.DialogueMenus.FirstOrDefault(menu =>
                menu.ProjectionIdentifier == SelectedNode.ProjectionIdentifier
                || menu.Choices.Any(choice => choice.ChoiceNodeIdentifier
                    == SelectedNode.ProjectionIdentifier));
            var authored = _authoringSession?.Document.NarrativeFlow.DialogueMenus
                .FirstOrDefault(menu => menu.MenuNodeId
                    == SelectedNode.ProjectionIdentifier
                    || _authoringSession.Document.FindNode(menu.MenuNodeId)
                        ?.SourceProjectionId == SelectedNode.ProjectionIdentifier
                    || menu.Choices.Any(choice => choice.ChoiceNodeId
                        == SelectedNode.ProjectionIdentifier));
            if (authored is not null)
            {
                var choice = authored.Choices.FirstOrDefault(value =>
                    value.ChoiceNodeId == SelectedNode.ProjectionIdentifier);
                return Array.AsReadOnly(new[]
                {
                    $"Menu: {authored.MenuId.Value}",
                    $"Conversation: {authored.ConversationId.Value}",
                    $"Order basis: {authored.OrderBasis}",
                    $"Choices: {authored.Choices.Count}",
                    choice is null ? "Selected element: menu"
                        : $"Choice {authored.Choices.IndexOf(choice) + 1}; reoffer: {choice.ReofferPolicy}",
                    SelectedNode.IsSourceBacked
                        ? "Source evidence remains immutable; changes are draft overlays."
                        : "No Skyrim export mapping exists.",
                });
            }
            if (source is null) return [];
            var sourceChoice = source.Choices.FirstOrDefault(value =>
                value.ChoiceNodeIdentifier == SelectedNode.ProjectionIdentifier);
            return Array.AsReadOnly(new[]
            {
                $"Source menu: {source.ProjectionIdentifier}",
                $"Order: {source.OrderStatus}",
                $"Choices: {source.Choices.Count}",
                sourceChoice is null ? "Selected element: menu"
                    : $"Source choice ordinal: {sourceChoice.SourceOrdinal + 1}",
                source.CompletenessMessage,
            });
        }
    }

    public IReadOnlyList<string> SelectedNodeDiagnostics =>
        SelectedNode is null
            ? []
            : Projection.Diagnostics
                .Where(diagnostic =>
                    diagnostic.NodeIdentifier is null
                    || diagnostic.NodeIdentifier
                        == SelectedNode.ProjectionIdentifier)
                .Select(SkyrimDiagnosticPresentationService.Present)
                .Concat(_selectedExplanation?.Warnings ?? [])
                .Concat(SelectedNode?.AuthoringNode?.SpeakerOwnership?.Diagnostic
                    is { } speakerDiagnostic
                        ? [speakerDiagnostic]
                        : [])
                .Concat(SelectedNode?.Node?.SpeakerResolution?.Diagnostic
                    is { } sourceSpeakerDiagnostic
                        ? [sourceSpeakerDiagnostic]
                        : [])
                .Concat(Connections
                    .Where(connection => ReferenceEquals(
                        connection.Source,
                        SelectedNode) || ReferenceEquals(
                        connection.Target,
                        SelectedNode))
                    .Select(connection => connection.ResolutionDiagnostic)
                    .Where(value => !string.IsNullOrWhiteSpace(value)))
                .Distinct(StringComparer.Ordinal)
                .ToArray();

    private static string FormatFlags(DialogueEntryRole roles) =>
        roles == DialogueEntryRole.Unknown
            ? "Unknown"
            : string.Join(", ", Enum.GetValues<DialogueEntryRole>()
                .Where(role => role != DialogueEntryRole.Unknown
                    && roles.HasFlag(role)));

    private static string FormatAliasReference(
        AuthoringAliasReference reference) => reference switch
        {
            SourceAliasReference source => source.RawValue,
            DraftAliasReference draft => draft.AliasId.Value,
            _ => reference.OwningQuestId.Value,
        };

    public void ApplySearch(string? query)
    {
        var tokens = query?.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries
                | StringSplitOptions.TrimEntries)
            ?? [];
        foreach (var node in Nodes)
        {
            var values = new[]
                    {
                        node.DisplayLabel,
                        node.PathSummary,
                        node.Node?.DisplayLabel ?? string.Empty,
                        node.ProjectionIdentifier,
                    }
                    .Concat(node.Node?.Conditions ?? [])
                    .Concat((node.Node?.SourceIdentities ?? []).Select(
                        identity => identity.Identifier))
                    .ToArray();
            node.IsSearchMatch = tokens.Length > 0
                && tokens.All(token => values.Any(value => value.Contains(
                    token,
                    StringComparison.OrdinalIgnoreCase)));
        }
    }

    public NarrativeGraphNodeViewData? FindNode(string projectionIdentifier)
    {
        return Nodes.FirstOrDefault(node =>
            node.ProjectionIdentifier == projectionIdentifier);
    }

    public void SelectPlacementTool(AuthoringNodeKind kind)
    {
        Placement.Select(kind);
        OnPropertyChanged(nameof(IsPlacementActive));
        OnPropertyChanged(nameof(ActivePlacementLabel));
    }

    public void CancelPlacement()
    {
        Placement.Cancel();
        OnPropertyChanged(nameof(IsPlacementActive));
        OnPropertyChanged(nameof(ActivePlacementLabel));
    }

    public void CancelPendingConnection()
    {
        PendingConnection.Reset();
        ConnectionStatus = string.Empty;
        OnPropertyChanged(nameof(ConnectionStatus));
        OnPropertyChanged(nameof(HasConnectionStatus));
    }

    public NarrativeGraphNodeViewData? PlaceNode(Point position)
    {
        if (!IsEditMode || !Placement.IsPlacementActive
            || _authoringSession is null)
        {
            return null;
        }

        var kind = Placement.Consume();
        var selectedConversationId = SelectedNode is { } selected
            ? _authoringSession.Document.NarrativeFlow.Conversations
                .FirstOrDefault(value => value.OrderedNodeIds.Contains(
                    selected.ProjectionIdentifier,
                    StringComparer.Ordinal))?.ConversationId
            : null;
        var conversation = selectedConversationId is null
            ? _authoringSession.Document.NarrativeFlow.Conversations.FirstOrDefault()
            : _authoringSession.Document.NarrativeFlow.Conversations.First(value =>
                value.ConversationId == selectedConversationId);
        var created = conversation is null
            ? _authoringSession.CreateConversationWithInitialNode(
                "Conversation 1",
                new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
                DialogueNecessity.Optional,
                DialogueOccurrence.Unspecified,
                kind,
                new AuthoringPoint(position.X, position.Y)).Node
            : kind == AuthoringNodeKind.DialogueMenu
                ? _authoringSession.CreateDialogueMenu(
                    conversation.ConversationId,
                    new AuthoringPoint(position.X, position.Y)) is { } menu
                    ? _authoringSession.Document.FindNode(menu.MenuNodeId)!
                    : throw new InvalidOperationException("Dialogue menu was not created.")
                : _authoringSession.CreateConversationNode(
                    conversation.ConversationId,
                    kind,
                    new AuthoringPoint(position.X, position.Y));
        RefreshAuthoringState();
        SelectSingleNode(FindNode(created.AuthoringNodeId));
        OnPropertyChanged(nameof(IsPlacementActive));
        OnPropertyChanged(nameof(ActivePlacementLabel));
        return SelectedNode;
    }

    public bool Undo()
    {
        if (IsEditMode)
        {
            return _authoringSession?.Undo() == true;
        }

        if (!_viewLayoutHistory.TryUndo(out var positions))
        {
            return false;
        }

        ApplyViewLayout(positions);
        NotifyHistoryStateChanged();
        return true;
    }

    public bool Redo()
    {
        if (IsEditMode)
        {
            return _authoringSession?.Redo() == true;
        }

        if (!_viewLayoutHistory.TryRedo(out var positions))
        {
            return false;
        }

        ApplyViewLayout(positions);
        NotifyHistoryStateChanged();
        return true;
    }

    public bool ApplySelectedLayout()
    {
        var detailedLayout = NarrativeGraphLayout.CreateDetailed(
            Projection,
            SelectedLayoutMode,
            nodeId => string.Join(
                Environment.NewLine,
                new[]
                {
                    FindNode(nodeId)?.DynamicTitle,
                    _pathCatalog.Find(nodeId)?.CompactLabel,
                }.Where(value => !string.IsNullOrWhiteSpace(value))),
            LayoutOrderKey,
            _conversationContext,
            _exchangePresentation,
            ShowChoiceStacks,
            _clusterPresentation,
            enableDenseClusterPacking: true);
        var positions = detailedLayout.Positions;
        var before = CaptureNodeLocations();
        if (before.All(pair => positions.TryGetValue(
                pair.Key,
                out var position) && position == pair.Value))
        {
            return false;
        }

        BeginNodeMove();
        _isApplyingAutomaticLayout = true;
        try
        {
            foreach (var node in Nodes)
            {
                if (positions.TryGetValue(
                        node.ProjectionIdentifier,
                        out var position))
                {
                    node.Location = position;
                }
            }
        }
        finally
        {
            _isApplyingAutomaticLayout = false;
            CommitNodeMove();
        }

        return true;
    }

    public bool ModifySelectedNode()
    {
        var modified = SelectedNode is { } selected
            && _authoringSession?.ModifySourceBackedNode(
                selected.ProjectionIdentifier) == true;
        if (modified)
        {
            Inspector.OpenDraft();
        }
        return modified;
    }

    public bool RevertSelectedNode()
    {
        var reverted = SelectedNode is { } selected
            && _authoringSession?.RevertSourceBackedNode(
                selected.ProjectionIdentifier) == true;
        if (reverted)
        {
            Inspector.OpenDetails();
        }
        return reverted;
    }

    public bool DeleteSelectedNode() =>
        SelectedNode is { } selected
        && _authoringSession?.DeleteDraftNode(
            selected.ProjectionIdentifier) == true;

    public bool UpdateSelectedNode(
        string? dialogueText,
        string? authorNote,
        string? titleOverride,
        AuthoringTerminalKind terminalKind,
        AuthoringCondition? condition) =>
        SelectedNode is { } selected
        && _authoringSession?.UpdateNode(
            selected.ProjectionIdentifier,
            dialogueText,
            authorNote,
            titleOverride,
            terminalKind,
            condition) == true;

    private void UpdateSelectedEditable(
        string? dialogueText = null,
        string? authorNote = null,
        string? titleOverride = null,
        AuthoringTerminalKind? terminalKind = null)
    {
        var node = SelectedNode?.AuthoringNode;
        if (!CanEditSelectedNode || node is null)
        {
            return;
        }

        UpdateSelectedNode(
            dialogueText ?? node.DialogueText,
            authorNote ?? node.AuthorNote,
            titleOverride ?? node.TitleOverride,
            terminalKind ?? node.TerminalKind,
            node.Condition);
    }

    private (AuthoringDialogueMenu Menu,
        AuthoringDialogueMenuChoice Choice, int Index)? SelectedMenuChoice
    {
        get
        {
            if (SelectedNode is null || _authoringSession is null)
            {
                return null;
            }
            foreach (var menu in _authoringSession.Document.NarrativeFlow.DialogueMenus)
            {
                for (var index = 0; index < menu.Choices.Count; index++)
                {
                    var choice = menu.Choices[index];
                    if (choice.ChoiceNodeId == SelectedNode.ProjectionIdentifier)
                    {
                        return (menu, choice, index);
                    }
                }
            }
            return null;
        }
    }

    private void UpdateSelectedMenuChoice(
        DialogueChoiceReofferPolicy? reofferPolicy = null,
        AvailabilityMatchKind? availabilityMatch = null,
        IEnumerable<AvailabilityPredicateId>? predicateIds = null,
        ResetTriggerId? resetTriggerId = null,
        bool updateResetTrigger = false,
        string? authorNote = null,
        bool updateAuthorNote = false)
    {
        var selected = SelectedMenuChoice;
        if (!CanEditSelectedNode || selected is null || _authoringSession is null)
        {
            return;
        }
        var choice = selected.Value.Choice;
        _authoringSession.UpdateDialogueMenuChoice(
            choice.ChoiceNodeId,
            reofferPolicy ?? choice.ReofferPolicy,
            availabilityMatch ?? choice.AvailabilityMatch,
            predicateIds ?? choice.AvailabilityPredicateIds,
            updateResetTrigger ? resetTriggerId : choice.ResetTriggerId,
            updateAuthorNote ? authorNote : choice.AuthorNote);
    }

    private void SetSelectedChoicePredicate(
        AvailabilityPredicateId predicateId,
        bool selected)
    {
        var current = SelectedMenuChoice;
        if (current is null)
        {
            return;
        }
        var ids = current.Value.Choice.AvailabilityPredicateIds.ToList();
        if (selected)
        {
            if (!ids.Contains(predicateId)) ids.Add(predicateId);
        }
        else
        {
            ids.Remove(predicateId);
        }
        UpdateSelectedMenuChoice(predicateIds: ids);
    }

    private bool MoveSelectedChoice(int delta)
    {
        var selected = SelectedMenuChoice;
        return CanEditSelectedNode
            && selected is not null
            && _authoringSession?.MoveDialogueMenuChoice(
                selected.Value.Choice.ChoiceNodeId,
                selected.Value.Index + delta) == true;
    }

    private void UpdateCondition(
        Func<AuthoringCondition, AuthoringCondition> update)
    {
        var node = SelectedNode?.AuthoringNode;
        if (!CanEditSelectedNode || node?.Condition is not { } condition)
        {
            return;
        }

        UpdateSelectedNode(
            node.DialogueText,
            node.AuthorNote,
            node.TitleOverride,
            node.TerminalKind,
            update(condition));
    }

    private void UpdateConditionField(
        ConditionEditorFieldViewData field,
        string? value)
    {
        UpdateStructuredCondition(instance =>
        {
            var definition = SelectedConditionDefinition;
            var parameter = definition?.Parameters.FirstOrDefault(candidate =>
                candidate.ParameterId == field.ParameterId);
            if (parameter is null)
            {
                return instance;
            }
            var isIdentity = parameter.AllowedIdentityRecordTypes.Count > 0;
            var isResolved = !isIdentity
                || string.IsNullOrWhiteSpace(value)
                || _identityResolver.TryResolve(value, out _)
                || parameter.Kind == ConditionParameterKind.QuestAlias
                    && SkyrimQuestAliasResolver.TryResolve(
                        Topology,
                        value,
                        out _);
            return instance.WithParameter(new ConditionParameterValue(
                parameter.ParameterId,
                parameter.Kind,
                value,
                isResolved ? null : $"[Unresolved {value}]",
                isResolved,
                expectedRecordType:
                    parameter.AllowedIdentityRecordTypes.FirstOrDefault()));
        });
    }

    private void UpdateStructuredCondition(
        Func<ConditionInstance, ConditionInstance> update)
    {
        var node = SelectedNode?.AuthoringNode;
        if (!CanEditSelectedNode || node?.Condition is not { } condition)
        {
            return;
        }
        var instance =
            SkyrimAuthoringConditionPresenter.NormalizeLegacy(condition);
        UpdateSelectedNode(
            node.DialogueText,
            node.AuthorNote,
            node.TitleOverride,
            node.TerminalKind,
            new AuthoringCondition(
                update(instance),
                condition.Preset,
                condition.HasFailBranch));
        NotifyConditionEditorChanged();
    }

    private void NotifyConditionEditorChanged()
    {
        OnPropertyChanged(nameof(SelectedConditionDefinition));
        OnPropertyChanged(nameof(SelectedConditionCategory));
        OnPropertyChanged(nameof(FilteredConditionDefinitions));
        OnPropertyChanged(nameof(SelectedConditionFields));
        OnPropertyChanged(nameof(SelectedConditionRunOnTargets));
        OnPropertyChanged(nameof(SelectedConditionComparisonOperators));
        OnPropertyChanged(nameof(SelectedConditionSupportLevel));
        OnPropertyChanged(nameof(SelectedConditionDiagnostics));
        OnPropertyChanged(nameof(SelectedConditionRunOnTarget));
        OnPropertyChanged(nameof(SelectedConditionComparisonValue));
        OnPropertyChanged(nameof(SelectedConditionExpression));
        OnPropertyChanged(nameof(SelectedConditionExplanation));
    }

    public IReadOnlyList<AuthoringValidationIssue> ValidateDraft() =>
        _authoringSession?.Validate() ?? [];

    public bool TryCreateConnection(
        string firstNodeId,
        string firstPinId,
        string secondNodeId,
        string secondPinId,
        out string message)
    {
        if (_authoringSession is null)
        {
            message = "No authoring session is active.";
            return false;
        }

        var first = _authoringSession.Document.FindNode(firstNodeId);
        var firstPin = first?.Pins.FirstOrDefault(pin => pin.PinId == firstPinId);
        if (firstPin?.Direction == AuthoringPinDirection.Output)
        {
            _authoringSession.CreateConnection(
                firstNodeId, firstPinId, secondNodeId, secondPinId);
        }
        else
        {
            _authoringSession.CreateConnection(
                secondNodeId, secondPinId, firstNodeId, firstPinId);
        }

        message = "Draft connection created.";
        return true;
    }

    private void CompletePendingConnection(AuthoringGraphPinViewData? target)
    {
        try
        {
            PendingConnection.Target = target;
            if (PendingConnection.Source is null
                || PendingConnection.Target is null)
            {
                ConnectionStatus = "Drop the connection on a compatible pin.";
                return;
            }

            TryCreateConnection(
                PendingConnection.Source.Node.ProjectionIdentifier,
                PendingConnection.Source.PinId,
                PendingConnection.Target.Node.ProjectionIdentifier,
                PendingConnection.Target.PinId,
                out var message);
            ConnectionStatus = message;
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
        if (_authoringSession is null
            || PendingConnection.Source is not { } source
            || target is null)
        {
            PendingConnection.HoverValidation = null;
            return false;
        }

        var result = AuthoringGraphGrammar.Default.Evaluate(
            _authoringSession.Document,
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

            pin.SetTargetState(CanEvaluateConnection(source, pin)
                ? AuthoringPinTargetState.Compatible
                : AuthoringPinTargetState.Incompatible);
        }
    }

    private bool CanEvaluateConnection(
        AuthoringGraphPinViewData source,
        AuthoringGraphPinViewData target) =>
        _authoringSession is not null
        && AuthoringGraphGrammar.Default.Evaluate(
            _authoringSession.Document,
            source.Node.ProjectionIdentifier,
            source.PinId,
            target.Node.ProjectionIdentifier,
            target.PinId).IsValid;

    private void ClearPendingCompatibility()
    {
        foreach (var pin in Nodes.SelectMany(node => node.AuthoringPins))
        {
            pin.SetTargetState(AuthoringPinTargetState.Neutral);
        }
    }

    public bool DeleteDraftConnection(string connectionId) =>
        _authoringSession?.DeleteDraftConnection(connectionId) == true;

    public void BeginNodeMove()
    {
        _isNodeMoveBatchActive = true;
        foreach (var node in SelectedNodes)
        {
            _viewportRealization.EnsureNodeRealized(node);
        }
        if (IsEditMode)
        {
            _authoringSession?.BeginBatch();
        }
        else
        {
            _viewMoveBefore = CaptureNodeLocations();
        }
    }

    public void CommitNodeMove()
    {
        if (IsEditMode)
        {
            _authoringSession?.CommitBatch();
        }
        else if (_viewMoveBefore is { } before)
        {
            _viewLayoutHistory.Push(before, CaptureNodeLocations());
            _viewMoveBefore = null;
            SynchronizeKnownNodeLocations();
            NotifyHistoryStateChanged();
        }

        _isNodeMoveBatchActive = false;
        foreach (var node in SelectedNodes.Where(node =>
                     !ReferenceEquals(node, SelectedNode)))
        {
            _viewportRealization.ReleasePinnedNode(node);
        }
    }

    private void RefreshStageNarrativeSummary(
        QuestStageFocusOption selected)
    {
        _stageSummaryCancellation?.Cancel();
        _stageSummaryCancellation?.Dispose();
        _stageSummaryCancellation = null;
        var requestVersion = ++_stageSummaryRequestVersion;
        _stageNarrativeSummaryLoadError = null;

        if (selected.StageNumber is not { } stageNumber)
        {
            _activeStageNarrativeSummary = null;
            _isStageNarrativeSummaryLoading = false;
            StageNarrativeSummaryLoadTask = Task.CompletedTask;
            NotifyStageNarrativeSummaryChanged();
            return;
        }

        if (_stageSummaries.TryGetValue(stageNumber, out var cached))
        {
            _activeStageNarrativeSummary = cached;
            _isStageNarrativeSummaryLoading = false;
            StageNarrativeSummaryLoadTask = Task.CompletedTask;
            NotifyStageNarrativeSummaryChanged();
            return;
        }

        _activeStageNarrativeSummary = null;
        _isStageNarrativeSummaryLoading = true;
        var cancellation = new CancellationTokenSource();
        _stageSummaryCancellation = cancellation;
        NotifyStageNarrativeSummaryChanged();
        StageNarrativeSummaryLoadTask = LoadStageNarrativeSummaryAsync(
            stageNumber,
            requestVersion,
            cancellation.Token);
    }

    private async Task LoadStageNarrativeSummaryAsync(
        int stageNumber,
        int requestVersion,
        CancellationToken cancellationToken)
    {
        try
        {
            var summary = await Task.Run(
                () => _stageSummaryService.Build(
                    stageNumber,
                    Topology,
                    Projection,
                    _pathCatalog,
                    _stageLogText.GetValueOrDefault(stageNumber),
                    cancellationToken),
                cancellationToken);
            if (requestVersion != _stageSummaryRequestVersion
                || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            _stageSummaries[stageNumber] = summary;
            _activeStageNarrativeSummary = summary;
            _isStageNarrativeSummaryLoading = false;
            NotifyStageNarrativeSummaryChanged();
        }
        catch (OperationCanceledException)
        {
            // A later stage selection owns the visible state.
        }
        catch (Exception exception)
        {
            if (requestVersion != _stageSummaryRequestVersion)
            {
                return;
            }

            _activeStageNarrativeSummary = null;
            _isStageNarrativeSummaryLoading = false;
            _stageNarrativeSummaryLoadError =
                $"Stage summary could not be built: {exception.Message}";
            NotifyStageNarrativeSummaryChanged();
        }
    }

    private void RequestPresentationFocus()
    {
        if (!UsesDenseGraphRendering
            || Application.Current?.Dispatcher is not { } dispatcher)
        {
            ApplyPresentationFocus();
            return;
        }

        var requestVersion = ++_presentationFocusRequestVersion;
        dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            () =>
            {
                if (requestVersion == _presentationFocusRequestVersion)
                {
                    ApplyPresentationFocus();
                }
            });
    }

    private void ApplyPresentationFocus()
    {
        if (UsesDenseGraphRendering
            && ActiveLegendCategory is null
            && !IsQuestStageFocusActive)
        {
            ApplyDenseSelectionFocus();
            return;
        }

        _denseFullFocusApplied = UsesDenseGraphRendering;
        _denseSelectedConnections.Clear();
        var selectedIds = GetSelectedNodeIdentifiers();
        var selectedContextIds = new HashSet<string>(
            selectedIds,
            StringComparer.Ordinal);
        foreach (var selectedId in selectedIds)
        {
            if (_neighborsByNode.TryGetValue(selectedId, out var neighbors))
            {
                selectedContextIds.UnionWith(neighbors);
            }
        }
        var hasStageGraphFocus = IsQuestStageFocusActive
            && SelectedQuestStageFocus.ContextNodeIdentifiers.Count > 0;
        var hasFocus = selectedIds.Count > 0
            || ActiveLegendCategory is not null
            || hasStageGraphFocus;

        foreach (var node in Nodes)
        {
            var isSelectedContext = selectedContextIds.Contains(
                node.ProjectionIdentifier);
            var isLegendContext = ActiveLegendCategory is { } category
                && node.Category == category;
            var isQuestStageContext = hasStageGraphFocus
                && SelectedQuestStageFocus.ContextNodeIdentifiers.Contains(
                    node.ProjectionIdentifier);
            node.PresentationOpacity = !hasFocus
                || isSelectedContext
                || isLegendContext
                || isQuestStageContext
                    ? 1
                    : 0.42;
        }

        foreach (var connection in Connections)
        {
            var isDirectSelectedConnection =
                selectedIds.Contains(connection.Source.ProjectionIdentifier)
                || selectedIds.Contains(
                    connection.Target.ProjectionIdentifier);
            connection.IsSelectedNeighborConnection =
                isDirectSelectedConnection;
            connection.PresentationOpacity = isDirectSelectedConnection
                ? 1
                : !hasFocus
                    ? 0.78
                    : connection.Source.PresentationOpacity == 1
                        && connection.Target.PresentationOpacity == 1
                            ? 0.58
                            : 0.16;
        }
        _viewportRealization.RefreshConnectionPresentation();
    }

    private void ApplyDenseSelectionFocus()
    {
        if (_denseFullFocusApplied)
        {
            foreach (var node in Nodes)
            {
                node.PresentationOpacity = 1;
            }

            foreach (var connection in Connections)
            {
                connection.IsSelectedNeighborConnection = false;
                connection.PresentationOpacity = 0.78;
            }

            _denseFullFocusApplied = false;
            _denseSelectedConnections.Clear();
        }

        var selectedConnections = GetSelectedNodeIdentifiers()
            .SelectMany(nodeId =>
                _connectionsByNode.TryGetValue(nodeId, out var connections)
                    ? connections
                    : [])
            .ToHashSet();
        foreach (var connection in _denseSelectedConnections.Where(
                     connection => !selectedConnections.Contains(connection)))
        {
            connection.IsSelectedNeighborConnection = false;
            connection.PresentationOpacity = 0.78;
        }

        foreach (var connection in selectedConnections)
        {
            connection.IsSelectedNeighborConnection = true;
            connection.PresentationOpacity = 1;
        }

        _denseSelectedConnections.Clear();
        _denseSelectedConnections.UnionWith(selectedConnections);
        _viewportRealization.RefreshConnectionPresentation();
    }

    private IReadOnlySet<string> GetSelectedNodeIdentifiers()
    {
        var identifiers = SelectedNodes
            .Select(node => node.ProjectionIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        if (SelectedNode is { } selectedNode)
        {
            identifiers.Add(selectedNode.ProjectionIdentifier);
        }

        return identifiers;
    }

    private void SelectedNodes_CollectionChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e)
    {
        RequestPresentationFocus();
        if (_isSynchronizingGraphSelection)
        {
            return;
        }

        if (SelectedNodes.Count == 1)
        {
            SelectedNode = SelectedNodes[0];
        }
        else if (SelectedNode is not null
            && !SelectedNodes.Contains(SelectedNode))
        {
            SelectedNode = null;
        }
    }

    private void AuthoringSession_StateChanged(object? sender, EventArgs e)
    {
        RefreshAuthoringState();
    }

    private void Node_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (_isSynchronizingAuthoringLayout
            || _isApplyingViewLayoutHistory
            || e.PropertyName != nameof(NarrativeGraphNodeViewData.Location)
            || sender is not NarrativeGraphNodeViewData node)
        {
            return;
        }

        if (IsViewMode)
        {
            if (!_isApplyingAutomaticLayout)
            {
                _hasManualLayoutChanges = true;
                OnPropertyChanged(nameof(HasManualLayoutChanges));
            }

            if (!_isNodeMoveBatchActive)
            {
                var after = CaptureNodeLocations();
                var before = new Dictionary<string, Point>(
                    after,
                    StringComparer.Ordinal);
                if (_knownNodeLocations.TryGetValue(
                        node.ProjectionIdentifier,
                        out var previous))
                {
                    before[node.ProjectionIdentifier] = previous;
                }

                _viewLayoutHistory.Push(before, after);
                SynchronizeKnownNodeLocations();
                NotifyHistoryStateChanged();
            }

            return;
        }

        if (_authoringSession is null
            || node.AuthoringNode is not { } authoringNode)
        {
            return;
        }

        if (!_isApplyingAutomaticLayout)
        {
            _hasManualLayoutChanges = true;
            OnPropertyChanged(nameof(HasManualLayoutChanges));
        }

        if (!_isNodeMoveBatchActive)
        {
            _authoringSession.BeginBatch();
        }
        _authoringSession.PreviewMoveNode(
            authoringNode.AuthoringNodeId,
            new AuthoringPoint(node.Location.X, node.Location.Y));
        if (!_isNodeMoveBatchActive)
        {
            _authoringSession.CommitBatch();
        }
    }

    private IReadOnlyDictionary<string, Point> CaptureNodeLocations() =>
        Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            node => node.Location,
            StringComparer.Ordinal);

    private string LayoutOrderKey(string nodeIdentifier)
    {
        var context = _pathCatalog.Find(nodeIdentifier);
        return context is null
            ? nodeIdentifier
            : string.Join(
                "\u001f",
                context.Hierarchy.Append(context.PathLabel)
                    .Append(context.LocalOrderLabel)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Append(nodeIdentifier));
    }

    private void ApplyViewLayout(
        IReadOnlyDictionary<string, Point> positions)
    {
        _isApplyingViewLayoutHistory = true;
        try
        {
            foreach (var node in Nodes)
            {
                if (positions.TryGetValue(
                        node.ProjectionIdentifier,
                        out var position))
                {
                    node.Location = position;
                }
            }
        }
        finally
        {
            _isApplyingViewLayoutHistory = false;
            SynchronizeKnownNodeLocations();
        }
    }

    private void SynchronizeKnownNodeLocations()
    {
        _knownNodeLocations = Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            node => node.Location,
            StringComparer.Ordinal);
    }

    private void SynchronizeHistoryMode()
    {
        if (_historyMode == InteractionMode)
        {
            return;
        }

        _historyMode = InteractionMode;
        _viewMoveBefore = null;
        _isNodeMoveBatchActive = false;
        _viewLayoutHistory.Clear();
    }

    private void NotifyHistoryStateChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    private void SynchronizeDraftElements()
    {
        if (_authoringSession is null)
        {
            return;
        }

        var document = _authoringSession.Document;
        var documentIds = document.Nodes
            .Select(node => node.AuthoringNodeId)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var stale in Nodes
                     .Where(node => node.Node is null
                         && !documentIds.Contains(node.ProjectionIdentifier))
                     .ToArray())
        {
            stale.PropertyChanged -= Node_PropertyChanged;
            SelectedNodes.Remove(stale);
            Nodes.Remove(stale);
            if (ReferenceEquals(SelectedNode, stale))
            {
                SelectedNode = null;
            }
        }

        foreach (var authoringNode in document.Nodes)
        {
            if (FindNode(authoringNode.AuthoringNodeId) is not null
                || authoringNode.SourceProjectionId is { } sourceProjectionId
                    && FindNode(sourceProjectionId) is not null)
            {
                continue;
            }

            var created = new NarrativeGraphNodeViewData(authoringNode);
            created.PropertyChanged += Node_PropertyChanged;
            Nodes.Add(created);
        }

        var sourceConnections = Projection.Connections
            .Select(connection => connection.ProjectionIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var documentConnections = document.Connections
            .Select(connection => connection.AuthoringConnectionId)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var stale in Connections.Where(connection =>
                     connection.AuthoringConnection is not null
                     && !documentConnections.Contains(connection.Identifier))
                 .ToArray())
        {
            stale.Dispose();
            Connections.Remove(stale);
        }

        var nodesById = Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            StringComparer.Ordinal);
        foreach (var authoringNode in document.Nodes.Where(node =>
            node.SourceProjectionId is not null))
        {
            var graphNode = FindNode(authoringNode.SourceProjectionId!);
            if (graphNode is not null)
                nodesById[authoringNode.AuthoringNodeId] = graphNode;
        }
        foreach (var connection in document.Connections)
        {
            if (sourceConnections.Contains(connection.AuthoringConnectionId)
                || Connections.Any(existing =>
                    existing.Identifier == connection.AuthoringConnectionId)
                || !nodesById.TryGetValue(connection.SourceNodeId, out var source)
                || !nodesById.TryGetValue(connection.TargetNodeId, out var target))
            {
                continue;
            }

            Connections.Add(new NarrativeGraphConnectionViewData(
                connection, source, target));
        }

        NarrativeGraphConnectionViewData.UpdatePinConnectionCounts(
            Nodes, Connections);

        _neighborsByNode = BuildNeighborIndex(Nodes, Connections);
        _connectionsByNode = BuildConnectionIndex(Nodes, Connections);
    }

    private static string DefaultTitle(AuthoringNodeKind kind) => kind switch
    {
        AuthoringNodeKind.DialogueEntry => "Dialogue Entry",
        AuthoringNodeKind.DialogueMenu => "Dialogue Menu",
        AuthoringNodeKind.NpcResponse => "NPC Response",
        AuthoringNodeKind.PlayerChoice => "Player Choice",
        AuthoringNodeKind.Condition => "Condition",
        AuthoringNodeKind.Terminal => "Terminal",
        _ => kind.ToString(),
    };

    private static IReadOnlyDictionary<string, IReadOnlySet<string>>
        BuildNeighborIndex(
            IEnumerable<NarrativeGraphNodeViewData> nodes,
            IEnumerable<NarrativeGraphConnectionViewData> connections)
    {
        var index = nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            _ => new HashSet<string>(StringComparer.Ordinal),
            StringComparer.Ordinal);
        foreach (var connection in connections)
        {
            index[connection.Source.ProjectionIdentifier].Add(
                connection.Target.ProjectionIdentifier);
            index[connection.Target.ProjectionIdentifier].Add(
                connection.Source.ProjectionIdentifier);
        }

        return index.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlySet<string>)pair.Value,
            StringComparer.Ordinal);
    }

    private static IReadOnlyDictionary<
        string,
        IReadOnlyList<NarrativeGraphConnectionViewData>>
        BuildConnectionIndex(
            IEnumerable<NarrativeGraphNodeViewData> nodes,
            IEnumerable<NarrativeGraphConnectionViewData> connections)
    {
        var index = nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            _ => new List<NarrativeGraphConnectionViewData>(),
            StringComparer.Ordinal);
        foreach (var connection in connections)
        {
            index[connection.Source.ProjectionIdentifier].Add(connection);
            index[connection.Target.ProjectionIdentifier].Add(connection);
        }

        return index.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<NarrativeGraphConnectionViewData>)
                pair.Value.AsReadOnly(),
            StringComparer.Ordinal);
    }

    private static IReadOnlyList<QuestStageFocusOption>
        BuildQuestStageFocusOptions(
            SkyrimQuestTopology topology,
            IEnumerable<NarrativeGraphNodeViewData> nodes,
            IReadOnlyDictionary<string, IReadOnlySet<string>> neighborsByNode)
    {
        var nodeArray = nodes.ToArray();
        var options = new List<QuestStageFocusOption>
        {
            QuestStageFocusOption.AllStages,
        };
        foreach (var stage in topology.Elements
                     .Where(element =>
                         element.Kind == SkyrimTopologyElementKind.Stage)
                     .Select(element => new
                     {
                         Element = element,
                         Number = ParseStageNumber(element.Metadata),
                     })
                     .Where(item => item.Number is not null)
                     .OrderBy(item => item.Number))
        {
            var stageNumber = stage.Number!.Value;
            var conditionIds = SkyrimStageNarrativeSummaryService
                .GetAssociatedConditionSourceIdentifiers(
                    stageNumber,
                    topology);
            var matchingNodeIds = nodeArray
                .Where(node =>
                    node.Kind
                        == SkyrimNarrativeNodeKind.QuestStageReference
                    && node.Node?.SourceIdentities.Any(identity =>
                        identity.Identifier
                            == stage.Element.SourceIdentifier) == true
                    || node.Node?.SourceIdentities.Any(identity =>
                        conditionIds.Contains(identity.Identifier)) == true)
                .Select(node => node.ProjectionIdentifier)
                .ToHashSet(StringComparer.Ordinal);
            var contextNodeIds = matchingNodeIds
                .Concat(matchingNodeIds.SelectMany(nodeId =>
                    neighborsByNode.GetValueOrDefault(
                        nodeId,
                        new HashSet<string>(StringComparer.Ordinal))))
                .ToHashSet(StringComparer.Ordinal);
            options.Add(QuestStageFocusOption.Create(
                stageNumber,
                contextNodeIds));
        }

        return Array.AsReadOnly(options.ToArray());
    }

    private static int? ParseStageNumber(
        IReadOnlyDictionary<string, string> metadata)
    {
        return ParseInteger(metadata.GetValueOrDefault("StageNumber"));
    }

    private static int? ParseInteger(string? value)
    {
        return double.TryParse(
                value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var number)
            && number >= int.MinValue
            && number <= int.MaxValue
            && Math.Abs(number - Math.Round(number)) < 0.000001
                ? checked((int)Math.Round(number))
                : null;
    }

    private InspectorSelectionState CreateInspectorSelectionState() =>
        new(
            SelectedNode?.ProjectionIdentifier,
            IsEditMode,
            SelectedNode?.AuthoringNode?.IsSourceBacked
                ?? SelectedNode is not null,
            CanEditSelectedNode,
            CanModifySelectedNode,
            SelectedNode?.AuthoringNode?.ChangeState
                ?? AuthoringChangeState.Unchanged);

    private void NotifyInspectorPresentationChanged()
    {
        // Selection changes alter the editability of every inspector field.
        // Raise this with the rest of the selection-derived state so a node
        // selected while already in Edit mode is immediately authorable.
        OnPropertyChanged(nameof(CanEditSelectedNode));
        OnPropertyChanged(nameof(CanModifySelectedNode));
        OnPropertyChanged(nameof(SelectedInspectorOwnership));
        OnPropertyChanged(nameof(SelectedInspectorOwnershipLabel));
        OnPropertyChanged(nameof(SelectedInspectorSupport));
        OnPropertyChanged(nameof(SelectedInspectorSupportLabel));
        OnPropertyChanged(nameof(SelectedInspectorSupportReason));
        OnPropertyChanged(nameof(SelectedInspectorSourceIdentity));
        OnPropertyChanged(nameof(InspectorSourceSafetyMessage));
        OnPropertyChanged(nameof(SelectedEntryRoleSummary));
        OnPropertyChanged(nameof(SelectedSourcePatternSummary));
        OnPropertyChanged(nameof(SelectedFlowEvidenceSummary));
        OnPropertyChanged(nameof(SelectedSpeakerOwnershipSummary));
        OnPropertyChanged(nameof(SelectedImportedConditionGroupDetails));
        OnPropertyChanged(nameof(SelectedConditionMemberCapabilities));
        OnPropertyChanged(nameof(SelectedInspectorContextLabel));
        OnPropertyChanged(nameof(HasSelectedNode));
        OnPropertyChanged(nameof(IsSelectedDialogueNode));
        OnPropertyChanged(nameof(IsSelectedNpcResponseNode));
        OnPropertyChanged(nameof(IsSelectedPlayerChoiceNode));
        OnPropertyChanged(nameof(IsSelectedDialogueMenuNode));
        OnPropertyChanged(nameof(SelectedDialogueMenuChoiceRows));
        OnPropertyChanged(nameof(IsSelectedConditionNode));
        OnPropertyChanged(nameof(IsSelectedTerminalNode));
        OnPropertyChanged(nameof(IsSelectedSourceOnlyNode));
        OnPropertyChanged(nameof(SelectedDraftAvailabilityMessage));
        OnPropertyChanged(nameof(ShowModifySelectedNodeAction));
        OnPropertyChanged(nameof(ShowRevertSelectedNodeAction));
        OnPropertyChanged(nameof(ShowDeleteSelectedNodeAction));
        OnPropertyChanged(nameof(HasDialogueTextChange));
        OnPropertyChanged(nameof(HasTitleChange));
        OnPropertyChanged(nameof(HasAuthorNoteChange));
        OnPropertyChanged(nameof(OriginalDialogueText));
        OnPropertyChanged(nameof(OriginalTitleOverride));
        OnPropertyChanged(nameof(OriginalAuthorNote));
        OnPropertyChanged(nameof(ChoiceReofferPolicies));
        OnPropertyChanged(nameof(SelectedChoiceReofferPolicy));
        OnPropertyChanged(nameof(ChoiceAvailabilityMatches));
        OnPropertyChanged(nameof(SelectedChoiceAvailabilityMatch));
        OnPropertyChanged(nameof(SelectedChoicePredicates));
        OnPropertyChanged(nameof(ChoiceResetTriggers));
        OnPropertyChanged(nameof(SelectedChoiceResetTrigger));
        OnPropertyChanged(nameof(SelectedChoiceAuthorNote));
        OnPropertyChanged(nameof(SelectedChoiceMenuSummary));
        OnPropertyChanged(nameof(SelectedChoicePathSummary));
        OnPropertyChanged(nameof(CanMoveSelectedChoiceUp));
        OnPropertyChanged(nameof(CanMoveSelectedChoiceDown));
        OnPropertyChanged(nameof(SelectedOutgoingSummary));
        OnPropertyChanged(nameof(SelectedNodeValidationIssues));
        OnPropertyChanged(nameof(HasSelectedNodeValidationIssues));
        OnPropertyChanged(nameof(SelectedValidationSeverityLabel));
        OnPropertyChanged(nameof(SelectedValidationSummary));
        OnPropertyChanged(nameof(SelectedConditionRawFunction));
        OnPropertyChanged(nameof(SelectedConditionRawFields));
        OnPropertyChanged(nameof(OriginalConditionExpression));
        OnPropertyChanged(nameof(AvailableSpeakerAliases));
        OnPropertyChanged(nameof(SelectedSpeakerAlias));
        OnPropertyChanged(nameof(CanSelectSpeakerAlias));
    }

    private void NotifyStageNarrativeSummaryChanged()
    {
        OnPropertyChanged(nameof(ActiveStageNarrativeSummary));
        OnPropertyChanged(nameof(HasActiveStageNarrativeSummary));
        OnPropertyChanged(nameof(ActiveStageSummaryTitle));
        OnPropertyChanged(nameof(ActiveStageEntries));
        OnPropertyChanged(nameof(ActiveStageContent));
        OnPropertyChanged(nameof(ActiveStageRelatedContent));
        OnPropertyChanged(nameof(ActiveStageOutcomes));
        OnPropertyChanged(nameof(ActiveStageDiagnostics));
        OnPropertyChanged(nameof(ActiveStageSummaryMetrics));
        OnPropertyChanged(nameof(ActiveStageSourceIdentity));
        OnPropertyChanged(nameof(IsStageNarrativeSummaryLoading));
        OnPropertyChanged(nameof(StageNarrativeSummaryStatus));
    }

    private static AuthoringAliasReference CreateAliasReference(
        NarrativeBindingSlot slot) =>
        (AuthoringAliasReference?)slot.SourceAlias
        ?? new DraftAliasReference(slot.OwningQuestId, slot.AliasId);

    private static bool AliasReferenceEquals(
        AuthoringAliasReference? left,
        AuthoringAliasReference? right) =>
        (left, right) switch
        {
            (null, null) => true,
            (SourceAliasReference first, SourceAliasReference second) =>
                first.OwningQuestId == second.OwningQuestId
                && first.SourceQuestIdentity
                    == second.SourceQuestIdentity
                && first.NumericAliasId == second.NumericAliasId
                && first.RawValue == second.RawValue,
            (DraftAliasReference first, DraftAliasReference second) =>
                first.OwningQuestId == second.OwningQuestId
                && first.AliasId == second.AliasId,
            _ => false,
        };

    private void SetField<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
    }
}

public sealed class DialogueChoicePredicateOptionViewData : INotifyPropertyChanged
{
    private readonly Action<AvailabilityPredicateId, bool> _changed;
    private bool _isSelected;

    public DialogueChoicePredicateOptionViewData(
        AvailabilityPredicateId id,
        string label,
        string target,
        bool isSelected,
        Action<AvailabilityPredicateId, bool> changed)
    {
        Id = id;
        Label = label;
        Target = target;
        _isSelected = isSelected;
        _changed = changed;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public AvailabilityPredicateId Id { get; }
    public string Label { get; }
    public string Target { get; }
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(IsSelected)));
            _changed(Id, value);
        }
    }
}

public sealed record DialogueChoiceResetTriggerOptionViewData(
    ResetTriggerId? Id,
    string DisplayName)
{
    public static DialogueChoiceResetTriggerOptionViewData None { get; } =
        new(null, "No reset trigger");
}

public sealed record SpeakerAliasOptionViewData(
    string DisplayName,
    AuthoringAliasReference? Reference,
    NarrativeBindingOwnership? Ownership)
{
    public static SpeakerAliasOptionViewData None { get; } =
        new("(unassigned)", null, null);

    public string OwnershipLabel => Ownership switch
    {
        NarrativeBindingOwnership.SourceBacked => "Source",
        NarrativeBindingOwnership.DraftOwned => "Draft",
        _ => string.Empty,
    };
}

public sealed record NarrativeGraphResponseLineViewData(
    int Index,
    string Text,
    string Evidence)
{
    public string IndexLabel => $"[Index: {Index}]";
}

public sealed record NarrativeGraphChoiceRouteBucketViewData(
    int BucketIndex,
    int FirstChoiceNumber,
    int LastChoiceNumber)
{
    public string RangeLabel => FirstChoiceNumber == LastChoiceNumber
        ? FirstChoiceNumber.ToString(CultureInfo.InvariantCulture)
        : $"{FirstChoiceNumber}–{LastChoiceNumber}";

    public int Count => LastChoiceNumber - FirstChoiceNumber + 1;

    public string ToolTip => Count == 1
        ? $"Choice {FirstChoiceNumber} route"
        : $"Choices {RangeLabel}: {Count} distinct routes share this stable presentation anchor.";
}

public sealed class NarrativeGraphNodeViewData : INotifyPropertyChanged
{
    internal const int LargeChoiceStackThreshold = 20;
    internal const int ChoiceRouteBucketCount = 12;
    internal const double VirtualChoiceRowHeight = 66;
    internal const double VirtualChoiceViewportHeight =
        ChoiceRouteBucketCount * VirtualChoiceRowHeight;

    private Point _location;
    private bool _isSearchMatch;
    private double _presentationOpacity = 1;
    private NarrativeAuthoringNode? _authoringNode;
    private bool _arePinsVisible;
    private IReadOnlyList<AuthoringGraphPinViewData> _inputPins = [];
    private IReadOnlyList<AuthoringGraphPinViewData> _outputPins = [];
    private readonly Dictionary<string, AuthoringGraphPinViewData> _pinCache =
        new(StringComparer.Ordinal);
    private readonly IReadOnlyList<AuthoringPinDefinition> _sourcePins;
    private IReadOnlyList<NarrativeGraphMenuChoiceViewData> _menuChoices = [];
    private bool _isEmbeddedChoice;
    private bool _choiceStacksEnabled = true;
    private bool _isChoiceStackExpanded = true;
    private Brush _speakerBrush = ResolveSecondaryTextBrush();
    private SkyrimNarrativeTurnNodeContext? _conversationContext;
    private bool _isOverviewPresentation;

    public NarrativeGraphNodeViewData(
        SkyrimNarrativeNode node,
        string dynamicTitle,
        Point location,
        bool hasDiagnostics,
        SkyrimNarrativeNodePathContext? pathContext = null,
        IEnumerable<AuthoringPinDefinition>? sourcePins = null)
    {
        Node = node;
        ArgumentException.ThrowIfNullOrWhiteSpace(dynamicTitle);
        DynamicTitle = dynamicTitle;
        _location = location;
        HasDiagnostics = hasDiagnostics;
        Kind = node.Kind;
        Semantic = VisualSemantics.ForNarrativeNode(node.Kind);
        Category = CategoryFor(node.Kind);
        IsEntry = node.Kind == SkyrimNarrativeNodeKind.DialogueEntry;
        IsTerminal = node.Kind == SkyrimNarrativeNodeKind.Terminal;
        IsUnresolved = node.Kind == SkyrimNarrativeNodeKind.Unresolved
            || node.SourceState == SkyrimNarrativeSourceState.Unresolved;
        MinimapHeight = NarrativeGraphLayout.EstimatePresentationHeight(
            node,
            dynamicTitle);
        PathContext = pathContext;
        _sourcePins = Array.AsReadOnly((sourcePins ?? []).ToArray());
        ApplyPinDefinitions(_sourcePins);
    }

    public NarrativeGraphNodeViewData(NarrativeAuthoringNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        Node = null;
        _authoringNode = node;
        DynamicTitle = node.DisplayTitle;
        _location = new Point(node.Position.X, node.Position.Y);
        HasDiagnostics = node.IsOrphanedSourceLink;
        Kind = KindFor(node.Kind);
        Semantic = VisualSemantics.ForNarrativeNode(Kind);
        Category = CategoryFor(Kind);
        IsEntry = node.Kind == AuthoringNodeKind.DialogueEntry;
        IsTerminal = node.Kind == AuthoringNodeKind.Terminal;
        IsUnresolved = node.IsOrphanedSourceLink;
        MinimapHeight = Math.Max(
            NarrativeGraphLayout.EstimateNodeHeight(DynamicTitle),
            IsEntry ? 130 : 0);
        _sourcePins = Array.AsReadOnly(node.Pins.ToArray());
        ApplyPinDefinitions(_sourcePins);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SkyrimNarrativeNode? Node { get; }

    public SkyrimNarrativeNodePathContext? PathContext { get; }

    public string PathSummary => PathContext?.CompactLabel ?? string.Empty;

    public string RegionKey => _conversationContext?.RegionKey ?? string.Empty;

    public string RegionSummary => _conversationContext is null
        ? string.Empty
        : string.Join(
            " — ",
            new[]
            {
                _conversationContext.RegionKey,
                _conversationContext.OrderLabel,
            }.Where(value => !string.IsNullOrWhiteSpace(value)));

    public string ConversationRole =>
        _conversationContext?.Role.ToString() ?? string.Empty;

    public string ConversationEvidence =>
        _conversationContext?.Diagnostic ?? string.Empty;

    public string ProjectionIdentifier =>
        Node?.ProjectionIdentifier ?? _authoringNode!.AuthoringNodeId;

    public string DisplayLabel => DynamicTitle;

    public string DynamicTitle { get; private set; }

    public double NodePresentationWidth => IsEntry ? 310 : 210;

    public bool IsStartEntry => IsEntry && (Node?.EntryRoles.HasFlag(
            SkyrimDialogueEntryRole.BranchRoot) == true
        || _authoringNode?.EntryRoles.HasFlag(
            DialogueEntryRole.BranchRoot) == true);

    public string DialogueEntrySourceLabel => !IsEntry
        ? string.Empty
        : NonEmpty(Node?.Metadata.GetValueOrDefault("TopicEditorId"))
            ?? DynamicTitle;

    public string DialogueEntryTypeLabel => !IsEntry
        ? string.Empty
        : NonEmpty(Node?.Metadata.GetValueOrDefault("TopicCategory"))
            is { } value ? $"Type: {value}" : string.Empty;

    public string DialogueEntrySubtypeLabel => !IsEntry
        ? string.Empty
        : NonEmpty(Node?.Metadata.GetValueOrDefault("TopicSubtype"))
            is { } value ? $"Subtype: {value}" : string.Empty;

    public string DialogueEntryPriorityLabel => !IsEntry
        ? string.Empty
        : NonEmpty(Node?.Metadata.GetValueOrDefault("TopicPriority"))
            is { } value ? $"Priority: {value}" : string.Empty;

    public string DialogueEntryFlagsLabel
    {
        get
        {
            var flags = NonEmpty(Node?.Metadata.GetValueOrDefault(
                "TopicFlags"));
            return !IsEntry || flags is null || flags == "None"
                ? string.Empty
                : $"Flags: {flags}";
        }
    }

    public IReadOnlyList<NarrativeGraphResponseLineViewData> ResponseLines
    {
        get
        {
            if (!IsNpcResponse)
            {
                return [];
            }
            if (Node?.ResponseLines.Count > 0)
            {
                return Node.ResponseLines.Select(line =>
                    new NarrativeGraphResponseLineViewData(
                        line.SourceOrder,
                        line.Text ?? "[Response text unavailable]",
                        line.LocalizationState.ToString())).ToArray();
            }
            var text = _authoringNode?.DialogueText ?? Node?.DisplayLabel
                ?? DynamicTitle;
            return [new NarrativeGraphResponseLineViewData(
                0, text, "Authored")];
        }
    }

    public bool HasResponseLineRows => ResponseLines.Count > 0;

    public string ContinuationStatusLabel =>
        Node?.Metadata.GetValueOrDefault("ContinuationStatus") == "Unknown"
            ? "Continuation unresolved"
            : string.Empty;

    /// <summary>
    /// Compact semantic heading used by the graph node template.  The full
    /// dialogue remains available through <see cref="NodeBodyText"/>.
    /// </summary>
    public string NodeHeaderTitle =>
        Kind == SkyrimNarrativeNodeKind.NpcResponse
            ? Semantic.Title
            : KindTitle;

    /// <summary>
    /// Concise speaker/source context shown beneath the node heading.
    /// </summary>
    public string NodeSecondaryLabel =>
        Kind != SkyrimNarrativeNodeKind.NpcResponse
            ? string.Empty
            : Node?.SpeakerResolution?.Status switch
            {
                SkyrimSpeakerResolutionStatus.Ambiguous =>
                    "Speaker Ambiguous",
                SkyrimSpeakerResolutionStatus.Unresolved
                    or SkyrimSpeakerResolutionStatus.Partial
                    or SkyrimSpeakerResolutionStatus.Invalid =>
                    Node?.SpeakerDisplayName is { } name
                        ? $"Speaker Unresolved: {name}"
                        : "Speaker Unresolved",
                SkyrimSpeakerResolutionStatus.Resolved =>
                    Node?.SpeakerDisplayName ?? "Speaker resolved",
                SkyrimSpeakerResolutionStatus.Pending =>
                    "Speaker Resolving",
                _ => Node?.SpeakerDisplayName
                    ?? _authoringNode?.SpeakerAliasReference?.ToString()
                    ?? "Speaker not resolved",
            };

    public Brush SpeakerBrush => _speakerBrush;

    public string NodeSpeakerEvidence
    {
        get
        {
            if (Node?.SpeakerResolution is not { } resolution)
            {
                return string.Empty;
            }

            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(resolution.Diagnostic))
            {
                lines.Add(resolution.Diagnostic);
            }
            lines.AddRange(resolution.Candidates.Select(candidate =>
                $"{candidate.DisplayLabel}: {candidate.Evidence}"));
            return string.Join(Environment.NewLine, lines);
        }
    }

    internal void ApplyNpcSpeakerColorContext(
        NpcSpeakerColorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _speakerBrush = context.TryGetColor(
                ResolvedSpeakerSourceIdentity,
                out var color)
            ? CreateBrush(color)
            : ResolveSecondaryTextBrush();
        OnPropertyChanged(nameof(SpeakerBrush));
    }

    internal void ApplyConversationContext(
        SkyrimNarrativeTurnNodeContext? context)
    {
        _conversationContext = context;
        OnPropertyChanged(nameof(RegionKey));
        OnPropertyChanged(nameof(RegionSummary));
        OnPropertyChanged(nameof(ConversationRole));
        OnPropertyChanged(nameof(ConversationEvidence));
    }

    /// <summary>
    /// The authoritative dialogue body for an NPC response.  Source-backed
    /// nodes use the imported display text; draft nodes use their existing
    /// authored dialogue value.  No second dialogue representation is kept.
    /// </summary>
    public string NodeBodyText =>
        Kind == SkyrimNarrativeNodeKind.NpcResponse
            ? Node?.DisplayLabel
                ?? _authoringNode?.DialogueText
                ?? DynamicTitle
            : DisplayLabel;

    public SkyrimNarrativeNodeKind Kind { get; }

    public SkyrimNarrativeSourceState SourceState =>
        Node?.SourceState
        ?? (IsUnresolved
            ? SkyrimNarrativeSourceState.Unresolved
            : SkyrimNarrativeSourceState.Resolved);

    public NarrativeGraphCategory Category { get; }

    public bool IsEntry { get; }

    public bool IsTerminal { get; }

    public bool IsDialogueMenu => Kind == SkyrimNarrativeNodeKind.DialogueMenu;

    public bool IsNpcResponse => Kind == SkyrimNarrativeNodeKind.NpcResponse;

    public bool IsUnresolved { get; }

    public string EndpointMarker =>
        IsStartEntry ? "START" : IsTerminal ? "END" : string.Empty;

    public double MinimapHeight { get; private set; }

    public double LogicalPresentationWidth => IsDialogueMenu ? 390 :
        IsEntry ? 350 : 230;

    public bool IsOverviewPresentation
    {
        get => _isOverviewPresentation;
        internal set => SetField(ref _isOverviewPresentation, value);
    }

    public IReadOnlyList<NarrativeGraphMenuChoiceViewData> MenuChoices =>
        _menuChoices;

    public int MenuChoiceCount => _menuChoices.Count;

    public bool HasMenuChoices => _menuChoices.Count > 0;

    public bool UsesVirtualChoiceStack =>
        _menuChoices.Count > LargeChoiceStackThreshold;

    public double ChoiceStackViewportHeight => UsesVirtualChoiceStack
        ? VirtualChoiceViewportHeight
        : double.NaN;

    public IReadOnlyList<NarrativeGraphChoiceRouteBucketViewData>
        ChoiceRouteBuckets => UsesVirtualChoiceStack
            ? BuildChoiceRouteBuckets(_menuChoices.Count)
            : [];

    public bool IsChoiceStackExpanded
    {
        get => _isChoiceStackExpanded;
        set => SetField(ref _isChoiceStackExpanded, value);
    }

    public bool ChoiceStacksEnabled
    {
        get => _choiceStacksEnabled;
        set
        {
            if (_choiceStacksEnabled == value) return;
            _choiceStacksEnabled = value;
            OnPropertyChanged(nameof(IsGraphVisible));
            OnPropertyChanged(nameof(AreChoiceRowsVisible));
            OnPropertyChanged(nameof(InputPins));
            OnPropertyChanged(nameof(OutputPins));
            OnPropertyChanged(nameof(EmbeddedOutputPins));
            OnPropertyChanged(nameof(HasEmbeddedOutputPins));
        }
    }

    public bool IsGraphVisible => !(_choiceStacksEnabled && _isEmbeddedChoice);

    /// <summary>
    /// Identifies a choice whose authoritative graph node is presented through
    /// its owning menu row while choice stacks are enabled.  Viewport
    /// realization uses this presentation fact to avoid creating a collapsed
    /// Nodify container for the hidden node.
    /// </summary>
    public bool IsEmbeddedChoice => _isEmbeddedChoice;

    public bool AreChoiceRowsVisible =>
        IsDialogueMenu && _choiceStacksEnabled;

    public VisualSemantic Semantic { get; }

    public string KindTitle =>
        Kind == SkyrimNarrativeNodeKind.NpcResponse
        && !string.IsNullOrWhiteSpace(Node?.SpeakerDisplayName)
            ? $"{Node.SpeakerDisplayName} NPC Response"
            : Semantic.Title;

    public Geometry IconGeometry =>
        Application.Current.TryFindResource(Semantic.IconResourceKey)
            as Geometry
        ?? Geometry.Empty;

    public Brush CategoryBrush =>
        Application.Current.TryFindResource(Semantic.BrushResourceKey)
            as Brush
        ?? Brushes.White;

    public bool HasDiagnostics { get; }

    public NarrativeAuthoringNode? AuthoringNode => _authoringNode;

    public bool IsSourceBacked => _authoringNode?.IsSourceBacked == true;

    public AuthoringChangeState AuthoringChangeState =>
        _authoringNode?.ChangeState ?? AuthoringChangeState.Unchanged;

    public string AuthoringMarker =>
        !ArePinsVisible
            ? string.Empty
            : AuthoringChangeState switch
            {
                AuthoringChangeState.Modified => "MODIFIED",
                AuthoringChangeState.New => "NEW",
                AuthoringChangeState.MarkedForDeletion => "DELETE",
                _ when IsSourceBacked => "SOURCE",
                _ => string.Empty,
            };

    public bool IsDraftModified =>
        ArePinsVisible
        && AuthoringChangeState == AuthoringChangeState.Modified;

    public bool ArePinsVisible => _arePinsVisible;

    public IReadOnlyList<AuthoringGraphPinViewData> InputPins =>
        IsGraphVisible ? _inputPins : [];

    public IReadOnlyList<AuthoringGraphPinViewData> OutputPins =>
        IsGraphVisible ? _outputPins : [];

    public IReadOnlyList<AuthoringGraphPinViewData> EmbeddedOutputPins =>
        _isEmbeddedChoice && _choiceStacksEnabled
            ? _outputPins
            : [];

    public bool HasEmbeddedOutputPins => EmbeddedOutputPins.Count > 0;

    public IReadOnlyList<AuthoringGraphPinViewData> AuthoringPins =>
        [.. _inputPins, .. _outputPins];

    public double PresentationOpacity
    {
        get => _presentationOpacity;
        set => SetField(ref _presentationOpacity, value);
    }

    public bool IsSearchMatch
    {
        get => _isSearchMatch;
        set => SetField(ref _isSearchMatch, value);
    }

    public Point Location
    {
        get => _location;
        set => SetField(ref _location, value);
    }

    internal void BindAuthoringState(
        NarrativeAuthoringNode? authoringNode,
        bool isEditMode)
    {
        _authoringNode = authoringNode;
        if (authoringNode is not null)
        {
            DynamicTitle = authoringNode.DisplayTitle;
        }
        ApplyPinDefinitions(authoringNode?.Pins ?? _sourcePins);
        _arePinsVisible = isEditMode && authoringNode is not null;
        foreach (var pin in _pinCache.Values)
        {
            pin.NotifyInteractionModeChanged();
        }
        OnPropertyChanged(nameof(AuthoringNode));
        OnPropertyChanged(nameof(IsSourceBacked));
        OnPropertyChanged(nameof(AuthoringChangeState));
        OnPropertyChanged(nameof(AuthoringMarker));
        OnPropertyChanged(nameof(IsDraftModified));
        OnPropertyChanged(nameof(ArePinsVisible));
        OnPropertyChanged(nameof(InputPins));
        OnPropertyChanged(nameof(OutputPins));
        OnPropertyChanged(nameof(EmbeddedOutputPins));
        OnPropertyChanged(nameof(HasEmbeddedOutputPins));
        OnPropertyChanged(nameof(AuthoringPins));
        OnPropertyChanged(nameof(DynamicTitle));
        OnPropertyChanged(nameof(DisplayLabel));
        OnPropertyChanged(nameof(NodeBodyText));
        OnPropertyChanged(nameof(NodeSecondaryLabel));
        OnPropertyChanged(nameof(SpeakerBrush));
    }

    private string? ResolvedSpeakerSourceIdentity =>
        Node?.SpeakerResolution?.ResolvedCandidate?.SourceIdentity
        ?? _authoringNode?.SpeakerOwnership?.ResolvedCandidate?.SourceIdentity;

    private static Brush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Brush ResolveSecondaryTextBrush() =>
        Application.Current?.TryFindResource("Brush.SecondaryText") as Brush
        ?? Brushes.LightGray;

    private static string? NonEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void ApplyPinDefinitions(
        IReadOnlyList<AuthoringPinDefinition> definitions)
    {
        var activeIds = definitions
            .Select(pin => pin.PinId)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var removedId in _pinCache.Keys
                     .Where(id => !activeIds.Contains(id)).ToArray())
        {
            _pinCache.Remove(removedId);
        }

        foreach (var definition in definitions)
        {
            if (_pinCache.TryGetValue(definition.PinId, out var existing))
            {
                existing.UpdateDefinition(definition);
            }
            else
            {
                _pinCache.Add(
                    definition.PinId,
                    new AuthoringGraphPinViewData(this, definition));
            }
        }

        _inputPins = definitions
            .Where(pin => pin.Direction == AuthoringPinDirection.Input)
            .Select(pin => _pinCache[pin.PinId])
            .ToArray();
        _outputPins = definitions
            .Where(pin => pin.Direction == AuthoringPinDirection.Output)
            .Select(pin => _pinCache[pin.PinId])
            .ToArray();
    }

    internal void ReconcileMenuChoices(
        IEnumerable<NarrativeGraphMenuChoiceDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var existing = _menuChoices.ToDictionary(
            choice => choice.Node.ProjectionIdentifier,
            StringComparer.Ordinal);
        var reconciled = new List<NarrativeGraphMenuChoiceViewData>();
        foreach (var definition in definitions)
        {
            if (existing.Remove(
                    definition.Node.ProjectionIdentifier,
                    out var choice))
            {
                choice.Update(
                    definition.Order,
                    definition.ReofferPolicy,
                    definition.OrderBasis);
            }
            else
            {
                choice = new NarrativeGraphMenuChoiceViewData(
                    definition.Node,
                    this,
                    definition.Order,
                    definition.ReofferPolicy,
                    definition.OrderBasis);
            }
            reconciled.Add(choice);
        }

        foreach (var removed in existing.Values)
        {
            removed.Dispose();
        }

        _menuChoices = reconciled.ToArray();
        ApplyStableChoiceRouteAnchors();
        MinimapHeight = Math.Max(
            NarrativeGraphLayout.EstimateNodeHeight(DynamicTitle),
            92 + (UsesVirtualChoiceStack
                ? VirtualChoiceViewportHeight
                : _menuChoices.Sum(choice => Math.Max(
                    44,
                    24 + Math.Ceiling(choice.DisplayText.Length / 44d) * 17))));
        OnPropertyChanged(nameof(MenuChoices));
        OnPropertyChanged(nameof(MenuChoiceCount));
        OnPropertyChanged(nameof(HasMenuChoices));
        OnPropertyChanged(nameof(UsesVirtualChoiceStack));
        OnPropertyChanged(nameof(ChoiceStackViewportHeight));
        OnPropertyChanged(nameof(ChoiceRouteBuckets));
        OnPropertyChanged(nameof(MinimapHeight));
    }

    private void ApplyStableChoiceRouteAnchors()
    {
        if (!UsesVirtualChoiceStack)
        {
            foreach (var choice in _menuChoices)
            {
                choice.UseRowAnchor();
            }
            return;
        }

        var bucketCount = Math.Min(ChoiceRouteBucketCount, _menuChoices.Count);
        for (var index = 0; index < _menuChoices.Count; index++)
        {
            var bucket = Math.Min(
                bucketCount - 1,
                (((index + 1) * bucketCount) - 1) / _menuChoices.Count);
            var relative = new Vector(
                LogicalPresentationWidth - 10,
                88 + ((bucket + 0.5) * VirtualChoiceRowHeight));
            _menuChoices[index].PublishStableRailAnchor(relative);
        }
    }

    private static IReadOnlyList<NarrativeGraphChoiceRouteBucketViewData>
        BuildChoiceRouteBuckets(int choiceCount)
    {
        if (choiceCount <= 0)
        {
            return [];
        }

        var bucketCount = Math.Min(ChoiceRouteBucketCount, choiceCount);
        return Enumerable.Range(0, bucketCount)
            .Select(bucket =>
            {
                var first = (bucket * choiceCount / bucketCount) + 1;
                var last = ((bucket + 1) * choiceCount / bucketCount);
                return new NarrativeGraphChoiceRouteBucketViewData(
                    bucket,
                    first,
                    last);
            })
            .ToArray();
    }

    internal void SetEmbeddedChoice(bool value, bool stacksEnabled)
    {
        _isEmbeddedChoice = value;
        _choiceStacksEnabled = stacksEnabled;
        OnPropertyChanged(nameof(IsEmbeddedChoice));
        OnPropertyChanged(nameof(IsGraphVisible));
        OnPropertyChanged(nameof(InputPins));
        OnPropertyChanged(nameof(OutputPins));
        OnPropertyChanged(nameof(EmbeddedOutputPins));
        OnPropertyChanged(nameof(HasEmbeddedOutputPins));
    }

    internal NarrativeGraphPinResolution ResolveAuthoringPin(
        AuthoringPinDirection direction,
        string? pinId,
        IReadOnlyList<AuthoringPinSemantic> preferredSemantics)
    {
        var pins = direction == AuthoringPinDirection.Input
            ? _inputPins
            : _outputPins;
        if (!string.IsNullOrWhiteSpace(pinId))
        {
            var exact = pins.Where(pin => string.Equals(
                    pin.PinId, pinId, StringComparison.Ordinal))
                .ToArray();
            return exact.Length switch
            {
                1 => NarrativeGraphPinResolution.Resolved(exact[0]),
                > 1 => NarrativeGraphPinResolution.Ambiguous(
                    ProjectionIdentifier,
                    direction,
                    $"pin ID '{pinId}'",
                    pins),
                _ => NarrativeGraphPinResolution.Unresolved(
                    ProjectionIdentifier,
                    direction,
                    $"pin ID '{pinId}'",
                    pins),
            };
        }

        foreach (var semantic in preferredSemantics)
        {
            var compatible = pins.Where(candidate =>
                    candidate.Definition.Direction == direction
                    && candidate.Definition.Semantic == semantic)
                .ToArray();
            if (compatible.Length == 1)
            {
                return NarrativeGraphPinResolution.Resolved(compatible[0]);
            }

            if (compatible.Length > 1)
            {
                return NarrativeGraphPinResolution.Ambiguous(
                    ProjectionIdentifier,
                    direction,
                    $"semantic '{semantic}'",
                    pins);
            }
        }

        var requested = preferredSemantics.Count == 0
            ? "no compatible semantic"
            : $"preferred semantic '{string.Join(" / ", preferredSemantics)}'";
        return NarrativeGraphPinResolution.Unresolved(
            ProjectionIdentifier,
            direction,
            requested,
            pins);
    }

    internal void SetDynamicTitle(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (DynamicTitle == value)
        {
            return;
        }
        DynamicTitle = value;
        OnPropertyChanged(nameof(DynamicTitle));
        OnPropertyChanged(nameof(DisplayLabel));
    }

    private void SetField<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
    }

    private static NarrativeGraphCategory CategoryFor(
        SkyrimNarrativeNodeKind kind) =>
        kind switch
        {
            SkyrimNarrativeNodeKind.DialogueEntry
                or SkyrimNarrativeNodeKind.DialogueMenu
                or SkyrimNarrativeNodeKind.NpcResponse
                or SkyrimNarrativeNodeKind.PlayerChoice
                or SkyrimNarrativeNodeKind.Terminal =>
                NarrativeGraphCategory.Dialogue,
            SkyrimNarrativeNodeKind.ConditionGate =>
                NarrativeGraphCategory.Condition,
            SkyrimNarrativeNodeKind.QuestStageReference =>
                NarrativeGraphCategory.QuestStage,
            SkyrimNarrativeNodeKind.SceneTransition =>
                NarrativeGraphCategory.Scene,
            SkyrimNarrativeNodeKind.Unresolved =>
                NarrativeGraphCategory.Unresolved,
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                null),
        };

    private static SkyrimNarrativeNodeKind KindFor(
        AuthoringNodeKind kind) => kind switch
        {
            AuthoringNodeKind.DialogueEntry =>
                SkyrimNarrativeNodeKind.DialogueEntry,
            AuthoringNodeKind.DialogueMenu =>
                SkyrimNarrativeNodeKind.DialogueMenu,
            AuthoringNodeKind.NpcResponse =>
                SkyrimNarrativeNodeKind.NpcResponse,
            AuthoringNodeKind.PlayerChoice =>
                SkyrimNarrativeNodeKind.PlayerChoice,
            AuthoringNodeKind.Condition =>
                SkyrimNarrativeNodeKind.ConditionGate,
            AuthoringNodeKind.Terminal =>
                SkyrimNarrativeNodeKind.Terminal,
            AuthoringNodeKind.QuestStageReference =>
                SkyrimNarrativeNodeKind.QuestStageReference,
            AuthoringNodeKind.SceneTransition =>
                SkyrimNarrativeNodeKind.SceneTransition,
            _ => SkyrimNarrativeNodeKind.Unresolved,
        };
}

internal sealed record NarrativeGraphMenuChoiceDefinition(
    NarrativeGraphNodeViewData Node,
    int Order,
    DialogueChoiceReofferPolicy ReofferPolicy,
    DialogueMenuOrderBasis OrderBasis);

public sealed class NarrativeGraphMenuChoiceViewData
    : INotifyPropertyChanged, IDisposable
{
    private DialogueChoicePreviewPresentation _preview =
        new(false, true, true, false, false);
    private readonly NarrativeGraphNodeViewData _menuNode;
    private readonly AuthoringGraphPinViewData? _selectedPathPin;
    private Vector _menuRelativeAnchor;
    private bool _hasRelativeAnchor;
    private bool _usesStableRailAnchor;

    public NarrativeGraphMenuChoiceViewData(
        NarrativeGraphNodeViewData node,
        NarrativeGraphNodeViewData menuNode,
        int order,
        DialogueChoiceReofferPolicy reofferPolicy,
        DialogueMenuOrderBasis orderBasis)
    {
        Node = node ?? throw new ArgumentNullException(nameof(node));
        _menuNode = menuNode ?? throw new ArgumentNullException(nameof(menuNode));
        _menuNode.PropertyChanged += MenuNode_PropertyChanged;
        _selectedPathPin = Node.AuthoringPins.SingleOrDefault(pin =>
            pin.Definition.Direction == AuthoringPinDirection.Output
            && pin.Definition.Semantic == AuthoringPinSemantic.SelectedPath);
        Order = order;
        ReofferPolicy = reofferPolicy;
        OrderBasis = orderBasis;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public NarrativeGraphNodeViewData Node { get; }
    public int Order { get; private set; }
    public string NumberLabel => $"{Order}.";
    public string DisplayText => Node.DisplayLabel;
    public DialogueChoiceReofferPolicy ReofferPolicy { get; private set; }
    public DialogueMenuOrderBasis OrderBasis { get; private set; }
    public string ReofferLabel => ReofferPolicy switch
    {
        DialogueChoiceReofferPolicy.RemainAvailable => "Remains",
        DialogueChoiceReofferPolicy.HideAfterSelection => "Hides after use",
        DialogueChoiceReofferPolicy.DisableAfterSelection => "Disables after use",
        DialogueChoiceReofferPolicy.ReofferAfterReset => "Returns after reset",
        _ => "Reuse undecided",
    };
    public string OrderEvidenceLabel => OrderBasis switch
    {
        DialogueMenuOrderBasis.AuthorDefined => "Author order",
        DialogueMenuOrderBasis.ImportedProven => "Source order",
        _ => "Order unproven",
    };
    public IReadOnlyList<AuthoringGraphPinViewData> OutputPins =>
        Node.EmbeddedOutputPins;
    public bool HasOutputPins => OutputPins.Count > 0;
    public Point Anchor
    {
        get => _selectedPathPin?.Anchor ?? default;
        set
        {
            _menuRelativeAnchor = value - _menuNode.Location;
            _hasRelativeAnchor = true;
            _selectedPathPin?.SetPassiveAnchor(this, value);
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(HasValidAnchor)));
        }
    }
    public bool HasValidAnchor
    {
        get => _hasRelativeAnchor && _selectedPathPin?.HasValidAnchor == true;
        set
        {
            if (value && _hasRelativeAnchor)
            {
                _selectedPathPin?.SetPassiveAnchor(
                    this,
                    _menuNode.Location + _menuRelativeAnchor);
            }
            else if (!value)
            {
                _selectedPathPin?.InvalidatePassiveAnchor(this);
            }
        }
    }
    public bool IsVisible => _preview.IsVisible;
    public bool IsEnabled => _preview.IsEnabled;
    public double Opacity => _preview.IsFaded ? 0.55 : 1;
    public bool IsVisited => _preview.IsVisited;
    public bool IsPolicyResolved => _preview.IsPolicyResolved;
    public DialogueChoicePreviewAvailability Availability =>
        _preview.Availability;
    public string AvailabilityLabel => _preview.Availability switch
    {
        DialogueChoicePreviewAvailability.Available => "Available",
        DialogueChoicePreviewAvailability.Unavailable => "Unavailable",
        DialogueChoicePreviewAvailability.Unknown => "Unknown",
        DialogueChoicePreviewAvailability.Unsupported => "Unsupported",
        DialogueChoicePreviewAvailability.RuntimeDependent =>
            "Runtime-dependent",
        _ => string.Empty,
    };
    public string? AvailabilityMessage => _preview.AvailabilityMessage;

    internal void Update(
        int order,
        DialogueChoiceReofferPolicy reofferPolicy,
        DialogueMenuOrderBasis orderBasis)
    {
        var orderChanged = Order != order;
        var reofferChanged = ReofferPolicy != reofferPolicy;
        var basisChanged = OrderBasis != orderBasis;
        Order = order;
        ReofferPolicy = reofferPolicy;
        OrderBasis = orderBasis;
        if (orderChanged)
        {
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(Order)));
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(NumberLabel)));
        }
        if (reofferChanged)
        {
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(ReofferPolicy)));
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(ReofferLabel)));
        }
        if (basisChanged)
        {
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(OrderBasis)));
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(OrderEvidenceLabel)));
        }
    }

    internal void ApplyPreview(DialogueChoicePreviewPresentation preview)
    {
        _preview = preview;
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(IsVisible)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(IsEnabled)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(Opacity)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(IsVisited)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(IsPolicyResolved)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(Availability)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(AvailabilityLabel)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(AvailabilityMessage)));
    }

    public void Dispose()
    {
        _menuNode.PropertyChanged -= MenuNode_PropertyChanged;
        if (_selectedPathPin is not null)
        {
            _selectedPathPin.InvalidatePassiveAnchor(this);
        }
    }

    internal void PublishRowAnchor(
        AuthoringGraphPinViewData pin,
        Point anchor)
    {
        if (!ReferenceEquals(pin, _selectedPathPin)
            || _usesStableRailAnchor)
        {
            return;
        }

        _menuRelativeAnchor = anchor - _menuNode.Location;
        _hasRelativeAnchor = true;
        _selectedPathPin.SetPassiveAnchor(
            this,
            _menuNode.Location + _menuRelativeAnchor);
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(Anchor)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(HasValidAnchor)));
    }

    internal void PublishStableRailAnchor(Vector relativeAnchor)
    {
        _usesStableRailAnchor = true;
        _menuRelativeAnchor = relativeAnchor;
        _hasRelativeAnchor = true;
        _selectedPathPin?.SetPassiveAnchor(
            this,
            _menuNode.Location + _menuRelativeAnchor);
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(Anchor)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(HasValidAnchor)));
    }

    internal void UseRowAnchor()
    {
        if (!_usesStableRailAnchor)
        {
            return;
        }

        _usesStableRailAnchor = false;
        _hasRelativeAnchor = false;
        _selectedPathPin?.InvalidatePassiveAnchor(this);
    }

    private void MenuNode_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(NarrativeGraphNodeViewData.Location)
            || !_hasRelativeAnchor)
        {
            return;
        }

        _selectedPathPin?.SetPassiveAnchor(
            this,
            _menuNode.Location + _menuRelativeAnchor);
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(Anchor)));
    }

}

internal sealed record NarrativeGraphPinResolution(
    AuthoringGraphPinViewData? Pin,
    NarrativeGraphEndpointResolutionStatus Status,
    string Diagnostic)
{
    public static NarrativeGraphPinResolution Resolved(
        AuthoringGraphPinViewData pin) =>
        new(pin, NarrativeGraphEndpointResolutionStatus.Resolved, string.Empty);

    public static NarrativeGraphPinResolution Unresolved(
        string nodeId,
        AuthoringPinDirection direction,
        string requested,
        IReadOnlyList<AuthoringGraphPinViewData> available) =>
        Create(
            NarrativeGraphEndpointResolutionStatus.Unresolved,
            "unresolved",
            nodeId,
            direction,
            requested,
            available);

    public static NarrativeGraphPinResolution Ambiguous(
        string nodeId,
        AuthoringPinDirection direction,
        string requested,
        IReadOnlyList<AuthoringGraphPinViewData> available) =>
        Create(
            NarrativeGraphEndpointResolutionStatus.Ambiguous,
            "ambiguous",
            nodeId,
            direction,
            requested,
            available);

    private static NarrativeGraphPinResolution Create(
        NarrativeGraphEndpointResolutionStatus status,
        string statusLabel,
        string nodeId,
        AuthoringPinDirection direction,
        string requested,
        IReadOnlyList<AuthoringGraphPinViewData> available)
    {
        var availableText = available.Count == 0
            ? "none"
            : string.Join(", ", available.Select(pin =>
                $"{pin.PinId}:{pin.Definition.Semantic}"));
        return new NarrativeGraphPinResolution(
            null,
            status,
            $"Relationship endpoint {statusLabel} for node '{nodeId}': "
            + $"{direction} {requested} is unavailable. "
            + $"Available pins: {availableText}.");
    }
}

public sealed class NarrativeGraphConnectionViewData
    : INotifyPropertyChanged, IDisposable
{
    private double _presentationOpacity = 0.78;
    private bool _isSelectedNeighborConnection;
    private readonly string? _bindingDiagnostic;
    private SkyrimNarrativeTurnConnectionContext? _conversationContext;

    public NarrativeGraphConnectionViewData(
        SkyrimNarrativeConnection connection,
        NarrativeGraphNodeViewData source,
        NarrativeGraphNodeViewData target,
        SkyrimNarrativeConnectionPinBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        Connection = connection;
        Source = source;
        Target = target;
        _bindingDiagnostic = binding.Diagnostic;
        SourceEndpoint = new NarrativeGraphConnectionEndpointViewData(
            source,
            AuthoringPinDirection.Output,
            binding.SourcePinId,
            []);
        TargetEndpoint = new NarrativeGraphConnectionEndpointViewData(
            target,
            AuthoringPinDirection.Input,
            binding.TargetPinId,
            []);
        SubscribeEndpoints();
    }

    public NarrativeGraphConnectionViewData(
        NarrativeAuthoringConnection connection,
        NarrativeGraphNodeViewData source,
        NarrativeGraphNodeViewData target)
    {
        AuthoringConnection = connection;
        Source = source;
        Target = target;
        SourceEndpoint = new NarrativeGraphConnectionEndpointViewData(
            source,
            AuthoringPinDirection.Output,
            connection.SourcePinId,
            []);
        TargetEndpoint = new NarrativeGraphConnectionEndpointViewData(
            target,
            AuthoringPinDirection.Input,
            connection.TargetPinId,
            []);
        SubscribeEndpoints();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SkyrimNarrativeConnection? Connection { get; }

    public NarrativeAuthoringConnection? AuthoringConnection { get; }

    public string Identifier =>
        Connection?.ProjectionIdentifier
        ?? AuthoringConnection!.AuthoringConnectionId;

    public NarrativeGraphNodeViewData Source { get; }

    public NarrativeGraphNodeViewData Target { get; }

    public NarrativeGraphConnectionEndpointViewData SourceEndpoint { get; }

    public NarrativeGraphConnectionEndpointViewData TargetEndpoint { get; }

    public bool HasValidEndpoints =>
        SourceEndpoint.HasValidAnchor && TargetEndpoint.HasValidAnchor;

    public SkyrimNarrativeConnectionKind ConnectionKind =>
        Connection?.Kind
        ?? AuthoringConnection?.Kind switch
        {
            ConditionConnectionKind.Gate =>
                SkyrimNarrativeConnectionKind.Gate,
            ConditionConnectionKind.ReturnOrLink =>
                SkyrimNarrativeConnectionKind.ReturnOrLink,
            ConditionConnectionKind.MenuReturn =>
                SkyrimNarrativeConnectionKind.MenuReturn,
            ConditionConnectionKind.MenuTransition =>
                SkyrimNarrativeConnectionKind.MenuTransition,
            ConditionConnectionKind.Scene =>
                SkyrimNarrativeConnectionKind.Scene,
            ConditionConnectionKind.Unresolved =>
                SkyrimNarrativeConnectionKind.Unresolved,
            _ => SkyrimNarrativeConnectionKind.Flow,
        };

    public string RelationshipLabel =>
        Connection?.DisplayLabel
        ?? AuthoringConnection?.Kind.ToString()
        ?? "Flow";

    public string InspectorLabel =>
        $"{ConnectionKind}: {Source.KindTitle} -> {Target.KindTitle}"
        + (string.IsNullOrWhiteSpace(RelationshipLabel)
            ? string.Empty
                 : $" ({RelationshipLabel})")
        + (_conversationContext is null
            ? string.Empty
            : $" | {_conversationContext.RelationshipKind}"
                + $" ({_conversationContext.EvidenceStatus})");

    public string ConversationEvidence =>
        _conversationContext?.Diagnostic ?? string.Empty;

    public SkyrimNarrativeTurnRelationshipKind?
        ConversationRelationshipKind =>
        _conversationContext?.RelationshipKind;

    internal void ApplyConversationContext(
        SkyrimNarrativeTurnConnectionContext? context)
    {
        _conversationContext = context;
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(nameof(InspectorLabel)));
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(nameof(ConversationEvidence)));
    }

    public string ResolutionDiagnostic => string.Join(
        " ",
        new[]
        {
            _bindingDiagnostic,
            SourceEndpoint.ResolutionDiagnostic,
            TargetEndpoint.ResolutionDiagnostic,
        }.Where(value => !string.IsNullOrWhiteSpace(value))
         .Select(value => $"Relationship '{Identifier}': {value}"));

    public double PresentationOpacity
    {
        get => _presentationOpacity;
        set => SetField(ref _presentationOpacity, value);
    }

    public bool IsSelectedNeighborConnection
    {
        get => _isSelectedNeighborConnection;
        set
        {
            if (SetField(ref _isSelectedNeighborConnection, value))
            {
                PropertyChanged?.Invoke(
                    this,
                    new PropertyChangedEventArgs(nameof(StrokeThickness)));
            }
        }
    }

    public double StrokeThickness =>
        IsSelectedNeighborConnection ? 3.5 : 2;

    public Brush ConnectionBrush =>
        Application.Current?.TryFindResource(ConnectionKind switch
        {
            SkyrimNarrativeConnectionKind.Gate =>
                "Brush.DiagnosticWarning",
            SkyrimNarrativeConnectionKind.ReturnOrLink =>
                "Brush.GraphReturn",
            SkyrimNarrativeConnectionKind.MenuReturn =>
                "Brush.GraphReturn",
            SkyrimNarrativeConnectionKind.MenuTransition =>
                "Brush.Category.Dialogue",
            SkyrimNarrativeConnectionKind.Scene =>
                "Brush.Category.Scene",
            SkyrimNarrativeConnectionKind.Unresolved =>
                "Brush.Unresolved",
            _ => "Brush.Category.Dialogue",
        }) as Brush
        ?? Brushes.Gray;

    public DoubleCollection? StrokeDashArray => ConnectionKind switch
    {
        SkyrimNarrativeConnectionKind.Gate => new DoubleCollection([3, 2]),
        SkyrimNarrativeConnectionKind.ReturnOrLink =>
            new DoubleCollection([6, 2]),
        SkyrimNarrativeConnectionKind.MenuReturn =>
            new DoubleCollection([4, 2]),
        SkyrimNarrativeConnectionKind.Scene => new DoubleCollection([2, 2]),
        SkyrimNarrativeConnectionKind.Unresolved =>
            new DoubleCollection([1, 3]),
        _ => null,
    };

    public void Dispose()
    {
        SourceEndpoint.PropertyChanged -= Endpoint_PropertyChanged;
        TargetEndpoint.PropertyChanged -= Endpoint_PropertyChanged;
        SourceEndpoint.Dispose();
        TargetEndpoint.Dispose();
    }

    internal static void UpdatePinConnectionCounts(
        IEnumerable<NarrativeGraphNodeViewData> nodes,
        IEnumerable<NarrativeGraphConnectionViewData> connections)
    {
        var counts = new Dictionary<AuthoringGraphPinViewData, int>();
        foreach (var pin in nodes.SelectMany(node => node.AuthoringPins))
        {
            pin.SetConnectionCount(0);
        }

        foreach (var endpoint in connections.SelectMany(connection =>
                     new[] { connection.SourceEndpoint, connection.TargetEndpoint }))
        {
            if (endpoint.Pin is not { } pin) continue;
            counts[pin] = counts.GetValueOrDefault(pin) + 1;
        }

        foreach (var (pin, count) in counts)
        {
            pin.SetConnectionCount(count);
        }
    }

    private void SubscribeEndpoints()
    {
        SourceEndpoint.PropertyChanged += Endpoint_PropertyChanged;
        TargetEndpoint.PropertyChanged += Endpoint_PropertyChanged;
    }

    private void Endpoint_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(
                NarrativeGraphConnectionEndpointViewData.HasValidAnchor))
        {
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(HasValidEndpoints)));
        }
        else if (e.PropertyName == nameof(
                     NarrativeGraphConnectionEndpointViewData.ResolutionDiagnostic))
        {
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(ResolutionDiagnostic)));
        }
    }

    private bool SetField<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
        return true;
    }
}

public sealed class ConditionMemberCapabilityViewData
{
    public ConditionMemberCapabilityViewData(
        AuthoringConditionGroupMember member)
    {
        var capability = member.Capability;
        Header = $"Condition {member.SourceOrder + 1}: "
            + capability.FunctionName;
        Details =
        [
            $"Function name: {capability.FunctionName}",
            $"Function recognized: {YesNo(capability.IsFunctionRecognized)}",
            $"Parameters decoded: {YesNo(capability.AreParametersDecoded)}",
            "Parameter types: " + (capability.ParameterTypes.Count == 0
                ? "Unknown"
                : string.Join(", ", capability.ParameterTypes)),
            $"Run-on decoded: {YesNo(capability.IsRunOnDecoded)}",
            $"Comparison decoded: {YesNo(capability.IsComparisonDecoded)}",
            $"Identities resolved: {YesNo(capability.AreIdentitiesResolved)}",
            $"Grouping preserved: {YesNo(capability.IsGroupingPreserved)} "
                + $"({(member.IsOrMember ? "OR" : "AND")})",
            $"Decode support: {capability.DecodeSupport}",
            $"Explanation support: {capability.ExplanationSupport}",
            $"Authoring support: {capability.AuthoringSupport}",
            $"Editable: {YesNo(capability.IsEditable)}",
            "Unsupported reason code: "
                + capability.PrimaryBlockingReasonCode,
            "Exact blocking reason: "
                + (capability.ExactBlockingReason ?? "None"),
            $"Raw expression: {member.RawExpression}",
        ];
    }

    public string Header { get; }

    public IReadOnlyList<string> Details { get; }

    private static string YesNo(bool value) => value ? "Yes" : "No";
}

internal sealed class GraphLayoutHistory
{
    private readonly List<Entry> _entries = [];
    private int _index;

    public bool CanUndo => _index > 0;

    public bool CanRedo => _index < _entries.Count;

    public void Push(
        IReadOnlyDictionary<string, Point> before,
        IReadOnlyDictionary<string, Point> after)
    {
        if (Equivalent(before, after))
        {
            return;
        }

        if (_index < _entries.Count)
        {
            _entries.RemoveRange(_index, _entries.Count - _index);
        }

        _entries.Add(new Entry(Copy(before), Copy(after)));
        _index++;
    }

    public bool TryUndo(out IReadOnlyDictionary<string, Point> positions)
    {
        if (!CanUndo)
        {
            positions = null!;
            return false;
        }

        _index--;
        positions = Copy(_entries[_index].Before);
        return true;
    }

    public bool TryRedo(out IReadOnlyDictionary<string, Point> positions)
    {
        if (!CanRedo)
        {
            positions = null!;
            return false;
        }

        positions = Copy(_entries[_index].After);
        _index++;
        return true;
    }

    public void Clear()
    {
        _entries.Clear();
        _index = 0;
    }

    private static bool Equivalent(
        IReadOnlyDictionary<string, Point> left,
        IReadOnlyDictionary<string, Point> right) =>
        left.Count == right.Count
        && left.All(pair => right.TryGetValue(pair.Key, out var position)
            && position == pair.Value);

    private static IReadOnlyDictionary<string, Point> Copy(
        IReadOnlyDictionary<string, Point> source) =>
        new Dictionary<string, Point>(source, StringComparer.Ordinal);

    private sealed record Entry(
        IReadOnlyDictionary<string, Point> Before,
        IReadOnlyDictionary<string, Point> After);
}

internal static class NarrativeGraphLayout
{
    private const double HorizontalSpacing = 260;
    private const double VerticalSpacing = 130;
    private const double ComponentGap = 90;
    private const double ConditionIndent = 28;
    private const double ConditionGap = 12;
    private const double EstimatedNodeWidth = 220;
    private const int ApproximateCharactersPerLine = 29;
    private const double ApproximateLineHeight = 18;
    private const double NodeChromeHeight = 62;
    private const double NodeGap = 28;

    public static IReadOnlyDictionary<string, Point> Create(
        SkyrimNarrativeProjection projection,
        NarrativeGraphLayoutMode mode,
        Func<string, string>? labelForNode = null,
        Func<string, string>? orderKeyForNode = null,
        NarrativeGraphExchangePresentation? exchangePresentation = null,
        bool collapseMenuChoices = true) =>
        CreateDetailed(
            projection,
            mode,
            labelForNode,
            orderKeyForNode,
            projection.ConversationContext,
            exchangePresentation,
            collapseMenuChoices).Positions;
            
    public static NarrativeGraphLayoutDetailedResult CreateDetailed(
        SkyrimNarrativeProjection projection,
        NarrativeGraphLayoutMode mode,
        Func<string, string>? labelForNode = null,
        Func<string, string>? orderKeyForNode = null,
        SkyrimNarrativeConversationContext? conversationContext = null,
        NarrativeGraphExchangePresentation? exchangePresentation = null,
        bool collapseMenuChoices = true,
        NarrativeGraphClusterPresentation? clusterPresentation = null,
        bool enableDenseClusterPacking = false)
    {
        exchangePresentation ??= NarrativeGraphExchangeAssembler.Build(
            projection,
            conversationContext ?? projection.ConversationContext);
        var result = NarrativeWorkbench.GraphLayout
            .NarrativeGraphLayoutService.CreateDetailed(
                SharedRequest(
                    projection,
                    labelForNode,
                    orderKeyForNode,
                    conversationContext,
                    exchangePresentation,
                    collapseMenuChoices,
                    clusterPresentation,
                    enableDenseClusterPacking),
                mode == NarrativeGraphLayoutMode.Compact
                    ? NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutMode.Compact
                    : NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutMode.Flow);
        return new NarrativeGraphLayoutDetailedResult(
            result.Positions.ToDictionary(
                pair => pair.Key,
                pair => new Point(pair.Value.X, pair.Value.Y),
                StringComparer.Ordinal),
            result.Groups,
            result.Exchanges,
            result.Clusters);
    }

    public static NarrativeGraphLayoutDetailedResult CalculatePresentationBounds(
            SkyrimNarrativeProjection projection,
            SkyrimNarrativeConversationContext conversationContext,
            IReadOnlyDictionary<string,
                NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutPoint> positions,
            NarrativeGraphExchangePresentation? exchangePresentation = null,
            bool collapseMenuChoices = true,
            NarrativeGraphClusterPresentation? clusterPresentation = null)
    {
        exchangePresentation ??= NarrativeGraphExchangeAssembler.Build(
            projection,
            conversationContext);
        var request = SharedRequest(
            projection,
            null,
            null,
            conversationContext,
            exchangePresentation,
            collapseMenuChoices,
            clusterPresentation);
        var result = NarrativeWorkbench.GraphLayout
            .NarrativeGraphLayoutService.CalculatePresentationBounds(
                request,
                positions);
        return new NarrativeGraphLayoutDetailedResult(
            result.Positions.ToDictionary(
                pair => pair.Key,
                pair => new Point(pair.Value.X, pair.Value.Y),
                StringComparer.Ordinal),
            result.Groups,
            result.Exchanges,
            result.Clusters);
    }

    public sealed record NarrativeGraphLayoutDetailedResult(
        IReadOnlyDictionary<string, Point> Positions,
        IReadOnlyDictionary<string, NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutGroupBounds> Groups,
        IReadOnlyDictionary<string, NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutExchangeBounds> Exchanges,
        IReadOnlyDictionary<string, NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutClusterBounds> Clusters);

    public static NarrativeGraphLayoutMode Recommend(
        SkyrimNarrativeProjection projection,
        Func<string, string>? labelForNode = null,
        NarrativeGraphExchangePresentation? exchangePresentation = null,
        bool collapseMenuChoices = true)
    {
        exchangePresentation ??= NarrativeGraphExchangeAssembler.Build(
            projection,
            projection.ConversationContext);
        var recommendation = NarrativeWorkbench.GraphLayout
            .NarrativeGraphLayoutService.Recommend(
                SharedRequest(projection, labelForNode, null,
                    projection.ConversationContext,
                    exchangePresentation,
                    collapseMenuChoices));
        return recommendation
            == NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutMode.Compact
            ? NarrativeGraphLayoutMode.Compact
            : NarrativeGraphLayoutMode.Flow;
    }

    private static NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutRequest SharedRequest(
        SkyrimNarrativeProjection projection,
        Func<string, string>? labelForNode,
        Func<string, string>? orderKeyForNode,
        SkyrimNarrativeConversationContext? conversationContext = null,
        NarrativeGraphExchangePresentation? exchangePresentation = null,
        bool collapseMenuChoices = true,
        NarrativeGraphClusterPresentation? clusterPresentation = null,
        bool enableDenseClusterPacking = false)
    {
        var menus = projection.DialogueMenus.ToDictionary(
            menu => menu.ProjectionIdentifier,
            StringComparer.Ordinal);
        var nodes = projection.Nodes.Select(node =>
        {
            var label = labelForNode?.Invoke(node.ProjectionIdentifier);
            var width = NarrativeWorkbench.GraphLayout
                .NarrativeGraphLayoutService.EstimateNodeWidth(label);
            var height = NarrativeWorkbench.GraphLayout
                .NarrativeGraphLayoutService.EstimateNodeHeight(label);
            if (node.Kind == SkyrimNarrativeNodeKind.DialogueEntry)
            {
                width = Math.Max(width, 330);
                height = Math.Max(height, 130);
            }
            if (node.Kind == SkyrimNarrativeNodeKind.NpcResponse)
            {
                height = Math.Max(height,
                    EstimatePresentationHeight(node, label));
            }
            if (menus.TryGetValue(node.ProjectionIdentifier, out var menu))
            {
                width = 390;
                height = Math.Max(height, EstimateDialogueMenuHeight(menu));
            }
            var layoutProxy = collapseMenuChoices
                ? exchangePresentation?.ChoiceMenuByNode.GetValueOrDefault(
                    node.ProjectionIdentifier)
                : null;

            return new NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNode(
                node.ProjectionIdentifier,
                node.Kind == SkyrimNarrativeNodeKind.ConditionGate
                    ? NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeKind.Condition
                    : NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeKind.Content,
                label,
                orderKeyForNode?.Invoke(node.ProjectionIdentifier),
                width,
                height,
                conversationContext?.NodeContexts.GetValueOrDefault(
                    node.ProjectionIdentifier)?.RegionKey,
                conversationContext?.NodeContexts.GetValueOrDefault(
                    node.ProjectionIdentifier)?.OrderLabel,
                conversationContext?.NodeContexts.GetValueOrDefault(
                    node.ProjectionIdentifier)?.Role switch
                {
                    SkyrimNarrativeTurnNodeRole.Prompt
                        => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeRole.Prompt,
                    SkyrimNarrativeTurnNodeRole.ChoiceSet
                        => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeRole.ChoiceSet,
                    SkyrimNarrativeTurnNodeRole.Choice
                        => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeRole.Choice,
                    SkyrimNarrativeTurnNodeRole.Response
                        => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeRole.Response,
                    SkyrimNarrativeTurnNodeRole.Condition
                        => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeRole.Condition,
                    SkyrimNarrativeTurnNodeRole.Terminal
                        => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeRole.Terminal,
                    SkyrimNarrativeTurnNodeRole.Scene
                        => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeRole.Scene,
                    SkyrimNarrativeTurnNodeRole.Unresolved
                        => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeRole.Unresolved,
                    _ => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutNodeRole.Generic,
                },
                layoutProxy);
        });

        return new NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutRequest(
            nodes,
            projection.Connections
                .Select(connection =>
                {
                    var context = conversationContext?.ConnectionContexts
                        .GetValueOrDefault(connection.ProjectionIdentifier);
                    var kind = context?.RelationshipKind switch
                    {
                        SkyrimNarrativeTurnRelationshipKind.EntryCandidate
                            => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.EntryCandidate,
                        SkyrimNarrativeTurnRelationshipKind.MenuTransition
                            => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.MenuTransition,
                        SkyrimNarrativeTurnRelationshipKind.ChoiceRoute
                            => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Choice,
                        SkyrimNarrativeTurnRelationshipKind.ResponseContinuation
                            => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Continuation,
                        SkyrimNarrativeTurnRelationshipKind.ReturnOrReoffer
                            => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Return,
                        SkyrimNarrativeTurnRelationshipKind.ConditionGate
                            => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Gate,
                        SkyrimNarrativeTurnRelationshipKind.Scene
                            => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Scene,
                        SkyrimNarrativeTurnRelationshipKind.Unresolved
                            => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Unresolved,
                        _ => connection.Kind switch
                        {
                            SkyrimNarrativeConnectionKind.Gate
                                => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Gate,
                            SkyrimNarrativeConnectionKind.ReturnOrLink
                                => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Return,
                            SkyrimNarrativeConnectionKind.Scene
                                => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Scene,
                            _ => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.Flow,
                        },
                    };
                    return new NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdge(
                        connection.SourceNodeIdentifier,
                        connection.TargetNodeIdentifier,
                        kind,
                        context?.Order,
                        context?.EvidenceStatus
                            == SkyrimNarrativeEvidenceStatus.Proven);
                })
                .Concat(projection.DialogueMenus.SelectMany(menu =>
                    menu.Choices.Select(choice =>
                        new NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdge(
                            menu.ProjectionIdentifier,
                            choice.ChoiceNodeIdentifier,
                            NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutEdgeKind.MenuChoice,
                            choice.SourceOrdinal,
                            menu.OrderStatus == SkyrimDialogueMenuOrderStatus.Proven)))),
            exchangePresentation?.Exchanges.Select(exchange =>
                exchange.ToLayoutExchange()),
            clusterPresentation?.Clusters,
            enableDenseClusterPacking);
    }

    private static double EstimateDialogueMenuHeight(
        SkyrimDialogueMenuProjection menu) =>
        menu.Choices.Count > NarrativeGraphNodeViewData.LargeChoiceStackThreshold
            ? 92 + NarrativeGraphNodeViewData.VirtualChoiceViewportHeight
            : 92 + menu.Choices.Sum(choice => Math.Max(
                44,
                24 + (Math.Ceiling(choice.DisplayLabel.Length / 44d) * 17)));

    internal static double EstimatePresentationHeight(
        SkyrimNarrativeNode node,
        string? fallbackLabel)
    {
        ArgumentNullException.ThrowIfNull(node);
        var fallback = NarrativeWorkbench.GraphLayout
            .NarrativeGraphLayoutService.EstimateNodeHeight(fallbackLabel);
        if (node.Kind == SkyrimNarrativeNodeKind.DialogueEntry)
        {
            return Math.Max(130, fallback);
        }
        if (node.Kind != SkyrimNarrativeNodeKind.NpcResponse
            || node.ResponseLines.Count == 0)
        {
            return fallback;
        }

        var bodyHeight = node.ResponseLines.Sum(line => Math.Max(28,
            NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutService
                .EstimateNodeHeight(line.Text) - 44));
        return Math.Max(fallback, 74 + bodyHeight);
    }

    private static IReadOnlyDictionary<string, Point> CreateFlow(
        SkyrimNarrativeProjection projection,
        Func<string, string>? labelForNode,
        Func<string, string>? orderKeyForNode)
    {
        var nodeIds = projection.Nodes
            .Select(node => node.ProjectionIdentifier)
            .OrderBy(id => OrderKey(id, orderKeyForNode),
                StringComparer.Ordinal)
            .ToArray();
        var incomingCounts = nodeIds.ToDictionary(
            id => id,
            _ => 0,
            StringComparer.Ordinal);
        var outgoing = nodeIds.ToDictionary(
            id => id,
            _ => new List<string>(),
            StringComparer.Ordinal);
        foreach (var connection in projection.Connections.Where(
                     connection =>
                         connection.Kind == SkyrimNarrativeConnectionKind.Flow))
        {
            incomingCounts[connection.TargetNodeIdentifier]++;
            outgoing[connection.SourceNodeIdentifier].Add(
                connection.TargetNodeIdentifier);
        }

        var layers = nodeIds.ToDictionary(
            id => id,
            _ => 0,
            StringComparer.Ordinal);
        var remainingIncoming = new Dictionary<string, int>(
            incomingCounts,
            StringComparer.Ordinal);
        var ready = new SortedSet<string>(
            nodeIds.Where(id => remainingIncoming[id] == 0),
            StringComparer.Ordinal);
        var processed = new HashSet<string>(StringComparer.Ordinal);
        while (ready.Count > 0)
        {
            var source = ready.Min!;
            ready.Remove(source);
            processed.Add(source);

            foreach (var target in outgoing[source].OrderBy(
                id => OrderKey(id, orderKeyForNode),
                StringComparer.Ordinal))
            {
                layers[target] = Math.Max(layers[target], layers[source] + 1);
                remainingIncoming[target]--;
                if (remainingIncoming[target] == 0)
                {
                    ready.Add(target);
                }
            }
        }

        var cycleLayer = layers.Values.DefaultIfEmpty().Max() + 1;
        foreach (var id in nodeIds.Where(id => !processed.Contains(id)))
        {
            layers[id] = cycleLayer;
        }

        var positions = new Dictionary<string, Point>(StringComparer.Ordinal);
        foreach (var layer in nodeIds
            .GroupBy(id => layers[id])
            .OrderBy(group => group.Key))
        {
            var y = 50d;
            foreach (var id in layer.OrderBy(
                         id => OrderKey(id, orderKeyForNode),
                         StringComparer.Ordinal))
            {
                positions[id] = new Point(
                    60 + (layer.Key * HorizontalSpacing),
                    y);
                y += Math.Max(
                    VerticalSpacing,
                    EstimateNodeHeight(labelForNode?.Invoke(id)) + NodeGap);
            }
        }

        return positions;
    }

    private static IReadOnlyDictionary<string, Point> CreateCompact(
        SkyrimNarrativeProjection projection,
        Func<string, string>? labelForNode,
        Func<string, string>? orderKeyForNode)
    {
        var nodes = projection.Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            StringComparer.Ordinal);
        var conditionIds = projection.Nodes
            .Where(node => node.Kind == SkyrimNarrativeNodeKind.ConditionGate)
            .Select(node => node.ProjectionIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var primaryIds = nodes.Keys
            .Where(id => !conditionIds.Contains(id))
            .ToArray();
        var flowEdges = projection.Connections
            .Where(connection =>
                connection.Kind == SkyrimNarrativeConnectionKind.Flow
                && !conditionIds.Contains(connection.SourceNodeIdentifier)
                && !conditionIds.Contains(connection.TargetNodeIdentifier))
            .Select(connection => (
                connection.SourceNodeIdentifier,
                connection.TargetNodeIdentifier))
            .ToArray();
        var gateTargets = projection.Connections
            .Where(connection =>
                connection.Kind == SkyrimNarrativeConnectionKind.Gate
                && conditionIds.Contains(connection.SourceNodeIdentifier)
                && nodes.ContainsKey(connection.TargetNodeIdentifier))
            .GroupBy(connection => connection.SourceNodeIdentifier)
            .Select(group => group.OrderBy(
                    connection => OrderKey(
                        connection.TargetNodeIdentifier,
                        orderKeyForNode),
                    StringComparer.Ordinal)
                .First())
            .ToArray();
        var gatesByTarget = gateTargets
            .GroupBy(connection => connection.TargetNodeIdentifier)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(connection => connection.SourceNodeIdentifier)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(id => OrderKey(id, orderKeyForNode),
                        StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);
        var attachedConditions = gateTargets
            .Select(connection => connection.SourceNodeIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var components = WeakComponents(
                primaryIds,
                flowEdges,
                orderKeyForNode)
            .Select(component => LayoutComponent(
                component,
                flowEdges,
                gatesByTarget,
                labelForNode,
                orderKeyForNode))
            .ToList();
        foreach (var conditionId in conditionIds
                     .Where(id => !attachedConditions.Contains(id))
                     .OrderBy(id => OrderKey(id, orderKeyForNode),
                         StringComparer.Ordinal))
        {
            components.Add(new ComponentLayout(
                new Dictionary<string, Point>(StringComparer.Ordinal)
                {
                    [conditionId] = new Point(0, 0),
                },
                EstimatedNodeWidth,
                EstimateNodeHeight(labelForNode?.Invoke(conditionId)),
                OrderKey(conditionId, orderKeyForNode)));
        }

        if (components.Count == 0)
        {
            return new Dictionary<string, Point>(StringComparer.Ordinal);
        }

        var ordered = components
            .OrderBy(component => component.OrderKey, StringComparer.Ordinal)
            .ToArray();
        var totalArea = ordered.Sum(component =>
            (component.Width + ComponentGap)
            * (component.Height + ComponentGap));
        var targetWidth = Math.Max(
            ordered.Max(component => component.Width),
            Math.Sqrt(totalArea * 1.6));
        var result = new Dictionary<string, Point>(StringComparer.Ordinal);
        var x = 60d;
        var y = 50d;
        var rowHeight = 0d;
        foreach (var component in ordered)
        {
            if (x > 60 && x + component.Width > 60 + targetWidth)
            {
                x = 60;
                y += rowHeight + ComponentGap;
                rowHeight = 0;
            }

            foreach (var pair in component.Positions)
            {
                result[pair.Key] = new Point(
                    x + pair.Value.X,
                    y + pair.Value.Y);
            }

            x += component.Width + ComponentGap;
            rowHeight = Math.Max(rowHeight, component.Height);
        }

        return result;
    }

    private static ComponentLayout LayoutComponent(
        IReadOnlyList<string> nodeIds,
        IReadOnlyList<(string Source, string Target)> allFlowEdges,
        IReadOnlyDictionary<string, IReadOnlyList<string>> gatesByTarget,
        Func<string, string>? labelForNode,
        Func<string, string>? orderKeyForNode)
    {
        var members = nodeIds.ToHashSet(StringComparer.Ordinal);
        var edges = allFlowEdges.Where(edge =>
            members.Contains(edge.Source) && members.Contains(edge.Target))
            .ToArray();
        var stronglyConnected = StronglyConnectedComponents(
            nodeIds,
            edges,
            orderKeyForNode);
        var componentByNode = stronglyConnected
            .SelectMany((component, index) => component.Select(node =>
                (node, index)))
            .ToDictionary(pair => pair.node, pair => pair.index,
                StringComparer.Ordinal);
        var componentEdges = edges
            .Select(edge => (
                Source: componentByNode[edge.Source],
                Target: componentByNode[edge.Target]))
            .Where(edge => edge.Source != edge.Target)
            .Distinct()
            .ToArray();
        var incoming = Enumerable.Range(0, stronglyConnected.Count)
            .ToDictionary(index => index, _ => 0);
        var outgoing = Enumerable.Range(0, stronglyConnected.Count)
            .ToDictionary(index => index, _ => new List<int>());
        foreach (var edge in componentEdges)
        {
            incoming[edge.Target]++;
            outgoing[edge.Source].Add(edge.Target);
        }

        var ranks = incoming.Keys.ToDictionary(index => index, _ => 0);
        var ready = new SortedSet<(string Key, int Index)>(
            Comparer<(string Key, int Index)>.Create((left, right) =>
            {
                var keyComparison = string.CompareOrdinal(left.Key, right.Key);
                return keyComparison != 0
                    ? keyComparison
                    : left.Index.CompareTo(right.Index);
            }));
        foreach (var index in incoming.Keys.Where(index => incoming[index] == 0))
        {
            ready.Add((ComponentOrderKey(
                stronglyConnected[index], orderKeyForNode), index));
        }

        while (ready.Count > 0)
        {
            var current = ready.Min;
            ready.Remove(current);
            foreach (var target in outgoing[current.Index])
            {
                ranks[target] = Math.Max(
                    ranks[target],
                    ranks[current.Index] + 1);
                incoming[target]--;
                if (incoming[target] == 0)
                {
                    ready.Add((ComponentOrderKey(
                        stronglyConnected[target], orderKeyForNode), target));
                }
            }
        }

        var positions = new Dictionary<string, Point>(StringComparer.Ordinal);
        var maxHeight = 0d;
        foreach (var rank in stronglyConnected
                     .Select((component, index) => (component, index))
                     .GroupBy(value => ranks[value.index])
                     .OrderBy(group => group.Key))
        {
            var columnY = 0d;
            foreach (var value in rank
                         .OrderBy(item => ComponentOrderKey(
                             item.component, orderKeyForNode),
                             StringComparer.Ordinal))
            {
                foreach (var nodeId in value.component.OrderBy(
                             id => OrderKey(id, orderKeyForNode),
                             StringComparer.Ordinal))
                {
                    positions[nodeId] = new Point(
                        rank.Key * HorizontalSpacing,
                        columnY);
                    columnY += EstimateNodeHeight(labelForNode?.Invoke(nodeId));
                    if (gatesByTarget.TryGetValue(nodeId, out var conditions))
                    {
                        foreach (var conditionId in conditions)
                        {
                            columnY += ConditionGap;
                            positions[conditionId] = new Point(
                                rank.Key * HorizontalSpacing + ConditionIndent,
                                columnY);
                            columnY += EstimateNodeHeight(
                                labelForNode?.Invoke(conditionId));
                        }
                    }

                    columnY += NodeGap;
                }
            }

            maxHeight = Math.Max(maxHeight, Math.Max(0, columnY - NodeGap));
        }

        var width = (ranks.Values.DefaultIfEmpty().Max() * HorizontalSpacing)
            + EstimatedNodeWidth + ConditionIndent;
        return new ComponentLayout(
            positions,
            width,
            maxHeight,
            ComponentOrderKey(nodeIds, orderKeyForNode));
    }

    private static IReadOnlyList<IReadOnlyList<string>> WeakComponents(
        IEnumerable<string> nodeIds,
        IEnumerable<(string Source, string Target)> edges,
        Func<string, string>? orderKeyForNode)
    {
        var adjacency = nodeIds.ToDictionary(
            id => id,
            _ => new List<string>(),
            StringComparer.Ordinal);
        foreach (var edge in edges)
        {
            adjacency[edge.Source].Add(edge.Target);
            adjacency[edge.Target].Add(edge.Source);
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<IReadOnlyList<string>>();
        foreach (var root in adjacency.Keys.OrderBy(
                     id => OrderKey(id, orderKeyForNode),
                     StringComparer.Ordinal))
        {
            if (!visited.Add(root))
            {
                continue;
            }

            var component = new List<string>();
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                component.Add(current);
                foreach (var neighbor in adjacency[current].OrderByDescending(
                             id => OrderKey(id, orderKeyForNode),
                             StringComparer.Ordinal))
                {
                    if (visited.Add(neighbor))
                    {
                        pending.Push(neighbor);
                    }
                }
            }

            result.Add(component);
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<string>>
        StronglyConnectedComponents(
            IReadOnlyList<string> nodeIds,
            IReadOnlyList<(string Source, string Target)> edges,
            Func<string, string>? orderKeyForNode)
    {
        var outgoing = nodeIds.ToDictionary(
            id => id,
            _ => new List<string>(),
            StringComparer.Ordinal);
        foreach (var edge in edges)
        {
            outgoing[edge.Source].Add(edge.Target);
        }

        var index = 0;
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        var lowLinks = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        var onStack = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<IReadOnlyList<string>>();

        void Visit(string nodeId)
        {
            indices[nodeId] = index;
            lowLinks[nodeId] = index;
            index++;
            stack.Push(nodeId);
            onStack.Add(nodeId);
            foreach (var target in outgoing[nodeId].OrderBy(
                         id => OrderKey(id, orderKeyForNode),
                         StringComparer.Ordinal))
            {
                if (!indices.ContainsKey(target))
                {
                    Visit(target);
                    lowLinks[nodeId] = Math.Min(
                        lowLinks[nodeId], lowLinks[target]);
                }
                else if (onStack.Contains(target))
                {
                    lowLinks[nodeId] = Math.Min(
                        lowLinks[nodeId], indices[target]);
                }
            }

            if (lowLinks[nodeId] != indices[nodeId])
            {
                return;
            }

            var component = new List<string>();
            string member;
            do
            {
                member = stack.Pop();
                onStack.Remove(member);
                component.Add(member);
            } while (!string.Equals(member, nodeId, StringComparison.Ordinal));
            result.Add(component);
        }

        foreach (var nodeId in nodeIds.OrderBy(
                     id => OrderKey(id, orderKeyForNode),
                     StringComparer.Ordinal))
        {
            if (!indices.ContainsKey(nodeId))
            {
                Visit(nodeId);
            }
        }

        return result;
    }

    private static string ComponentOrderKey(
        IEnumerable<string> nodeIds,
        Func<string, string>? orderKeyForNode) =>
        nodeIds.Select(id => OrderKey(id, orderKeyForNode))
            .OrderBy(value => value, StringComparer.Ordinal)
            .First();

    private static string OrderKey(
        string nodeId,
        Func<string, string>? orderKeyForNode) =>
        orderKeyForNode?.Invoke(nodeId) ?? nodeId;

    internal static double EstimateNodeHeight(string? label)
        => NarrativeWorkbench.GraphLayout.NarrativeGraphLayoutService
            .EstimateNodeHeight(label);

    private sealed record ComponentLayout(
        IReadOnlyDictionary<string, Point> Positions,
        double Width,
        double Height,
        string OrderKey);
}
