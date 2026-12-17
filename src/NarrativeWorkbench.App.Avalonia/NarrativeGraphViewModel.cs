using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.GraphLayout;
using NodifyM.Avalonia.ViewModelBase;

namespace NarrativeWorkbench.App.Avalonia;

public enum NarrativeGraphDetailLevel
{
    Overview,
    Compact,
    Detailed,
}

public sealed partial class NarrativeGraphViewModel : NodifyEditorViewModelBase
{
    public Func<string, string, bool>? PersistentConnectionRequested { get; set; }

    public Func<string, bool>? PersistentDisconnectRequested { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewMode))]
    [NotifyPropertyChangedFor(nameof(ModeLabel))]
    private bool _isEditMode;

    [ObservableProperty]
    private string _scenarioName = string.Empty;

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    private int _nodeCount;

    [ObservableProperty]
    private int _connectionCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private int _selectedCount;

    [ObservableProperty]
    private string _selectedNodeTitle = "No graph node selected";

    [ObservableProperty]
    private string _selectedNodeKind = "Narrative graph";

    [ObservableProperty]
    private string _selectedNodeIdentity = "Select a node to inspect its source context.";

    [ObservableProperty]
    private string _selectedNodeDetail = "The graph is immutable in View mode.";

    [ObservableProperty]
    private string _selectedNodePathLabel = "No proven source path.";

    [ObservableProperty]
    private string _selectedNodeSourceState = "No source selected";

    [ObservableProperty]
    private string? _selectedNodeId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomStatusLabel))]
    private double _zoom = 1d;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MaximumZoom))]
    [NotifyPropertyChangedFor(nameof(ZoomStatusLabel))]
    private bool _isAccessibilityZoomEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailLevelLabel))]
    private NarrativeGraphDetailLevel _detailLevel = NarrativeGraphDetailLevel.Detailed;

    [ObservableProperty]
    private bool _isMinimapVisible = true;

    [ObservableProperty]
    private NarrativeGraphLayoutMode _selectedLayoutMode = NarrativeGraphLayoutMode.Flow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLegendFocus))]
    [NotifyPropertyChangedFor(nameof(IsDialogueFocusActive))]
    [NotifyPropertyChangedFor(nameof(IsConditionFocusActive))]
    [NotifyPropertyChangedFor(nameof(IsSceneFocusActive))]
    [NotifyPropertyChangedFor(nameof(IsScriptFocusActive))]
    [NotifyPropertyChangedFor(nameof(IsUnresolvedFocusActive))]
    private NarrativeGraphFocusCategory? _activeFocusCategory;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLegendFocus))]
    [NotifyPropertyChangedFor(nameof(IsQuestStageFocusActive))]
    private NarrativeGraphQuestStageFocusOption _selectedQuestStageFocus =
        NarrativeGraphQuestStageFocusOption.AllStages;

    public NarrativeGraphViewModel()
    {
        SelectedNodes.CollectionChanged += SelectedNodesChanged;
        Clear();
    }

    public void LoadDefinition(NarrativeGraphDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        LoadDefinitionCore(definition, "Read-only projection");
    }

    public void Clear(string message = "Select a quest with narrative data.")
    {
        Nodes = new ObservableCollection<object?>();
        Connections = new ObservableCollection<ConnectionViewModelBase>();
        SelectedNodes.Clear();
        ScenarioName = "No narrative projection";
        NodeCount = 0;
        ConnectionCount = 0;
        SelectedNodeTitle = "No graph node selected";
        SelectedNodeKind = "Narrative graph";
        SelectedNodeIdentity = "Select a node to inspect its source context.";
        SelectedNodeDetail = "The graph is immutable in View mode.";
        SelectedNodePathLabel = "No proven source path.";
        SelectedNodeSourceState = "No source selected";
        SelectedNodeId = null;
        RefreshNavigationState();
        Status = message;
    }

    public string ModeLabel => IsEditMode ? "Mode: Edit" : "Mode: View";

    public bool IsViewMode => !IsEditMode;

    public bool HasSelection => SelectedCount > 0;

    public IReadOnlyList<NarrativeGraphLayoutMode> LayoutModes { get; } =
        Enum.GetValues<NarrativeGraphLayoutMode>();

    public ObservableCollection<NarrativeGraphQuestStageFocusOption> QuestStageFocusOptions { get; } =
        [NarrativeGraphQuestStageFocusOption.AllStages];

    public IReadOnlyList<NarrativeGraphNodeViewModel> EntryNodes =>
        Nodes.OfType<NarrativeGraphNodeViewModel>().Where(node => node.IsEntry).ToArray();

    public IReadOnlyList<NarrativeGraphNodeViewModel> TerminalNodes =>
        Nodes.OfType<NarrativeGraphNodeViewModel>().Where(node => node.IsTerminal).ToArray();

    public bool CanFocusEntryPoints => EntryNodes.Count > 0;

    public bool CanFocusTerminalNodes => TerminalNodes.Count > 0;

    public bool HasDialogueCategory => HasCategory(NarrativeGraphFocusCategory.Dialogue);

    public bool HasConditionCategory => HasCategory(NarrativeGraphFocusCategory.Condition);

    public bool HasQuestStageCategory => QuestStageFocusOptions.Count > 1;

    public bool HasSceneCategory => HasCategory(NarrativeGraphFocusCategory.Scene);

    public bool HasScriptCategory => HasCategory(NarrativeGraphFocusCategory.Script);

    public bool HasUnresolvedCategory => HasCategory(NarrativeGraphFocusCategory.Unresolved);

    public bool HasLegendFocus => ActiveFocusCategory is not null
        || IsQuestStageFocusActive;

    public bool IsDialogueFocusActive =>
        ActiveFocusCategory == NarrativeGraphFocusCategory.Dialogue;

    public bool IsConditionFocusActive =>
        ActiveFocusCategory == NarrativeGraphFocusCategory.Condition;

    public bool IsQuestStageFocusActive => !SelectedQuestStageFocus.IsAllStages;

    public bool IsSceneFocusActive =>
        ActiveFocusCategory == NarrativeGraphFocusCategory.Scene;

    public bool IsScriptFocusActive =>
        ActiveFocusCategory == NarrativeGraphFocusCategory.Script;

    public bool IsUnresolvedFocusActive =>
        ActiveFocusCategory == NarrativeGraphFocusCategory.Unresolved;

    public string DetailLevelLabel => $"Detail: {DetailLevel}";

    public double MinimumZoom => NarrativeGraphZoomPolicy.MinimumZoom;

    public double MaximumZoom => NarrativeGraphZoomPolicy.MaximumZoom(IsAccessibilityZoomEnabled);

    public string ZoomStatusLabel => $"Zoom: {Zoom:P0} / Max: {MaximumZoom:P0}";

    public void SetEditMode(bool enabled)
    {
        IsEditMode = enabled;
        ApplyPresentationState();
        Status = enabled
            ? "Edit Mode is attached to a PluginBench-owned draft."
            : "View Mode is active; the source projection remains immutable.";
    }

    public bool ApplySelectedLayout()
    {
        var nodes = Nodes.OfType<NarrativeGraphNodeViewModel>().ToArray();
        if (nodes.Length == 0)
        {
            return false;
        }

        NarrativeGraphLayoutAdapter.Apply(
            nodes,
            Connections.OfType<NarrativeGraphConnectionViewModel>().ToArray(),
            SelectedLayoutMode);
        Status = $"Applied deterministic {SelectedLayoutMode} layout.";
        return true;
    }

    public void ToggleCategoryFocus(NarrativeGraphFocusCategory category)
    {
        if (!SelectedQuestStageFocus.IsAllStages)
        {
            SelectedQuestStageFocus = NarrativeGraphQuestStageFocusOption.AllStages;
        }

        ActiveFocusCategory = ActiveFocusCategory == category
            ? null
            : category;
    }

    public void ClearFocus()
    {
        SelectedQuestStageFocus = NarrativeGraphQuestStageFocusOption.AllStages;
        ActiveFocusCategory = null;
        ApplyPresentationFocus();
    }

    public void ApplyAuthoringDocument(NarrativeAuthoringDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var authored = document.Nodes.ToDictionary(
            value => value.AuthoringNodeId,
            StringComparer.Ordinal);
        foreach (var graphNode in Nodes.OfType<NarrativeGraphNodeViewModel>())
        {
            if (authored.TryGetValue(graphNode.Id, out var node))
            {
                graphNode.ApplyDraft(node);
            }
        }

        var graphNodes = Nodes.OfType<NarrativeGraphNodeViewModel>().ToDictionary(
            value => value.Id,
            StringComparer.Ordinal);
        foreach (var graphNode in graphNodes.Values)
        {
            graphNode.InputConnector.IsConnected = false;
            graphNode.OutputConnector.IsConnected = false;
        }

        var connections = new ObservableCollection<ConnectionViewModelBase>();
        foreach (var connection in document.Connections)
        {
            if (!graphNodes.TryGetValue(connection.SourceNodeId, out var source)
                || !graphNodes.TryGetValue(connection.TargetNodeId, out var target))
            {
                continue;
            }

            source.OutputConnector.IsConnected = true;
            target.InputConnector.IsConnected = true;
            var kind = connection.Kind switch
            {
                ConditionConnectionKind.Gate => NarrativeGraphConnectionKind.Gate,
                ConditionConnectionKind.ReturnOrLink => NarrativeGraphConnectionKind.TopicLink,
                ConditionConnectionKind.Scene => NarrativeGraphConnectionKind.Scene,
                _ => NarrativeGraphConnectionKind.Flow,
            };
            connections.Add(new NarrativeGraphConnectionViewModel(
                this,
                source.OutputConnector,
                target.InputConnector,
                ConnectionLabel(kind),
                kind,
                DetailLevel));
        }

        Connections = connections;
        ConnectionCount = connections.Count;

        RefreshSelectedNode();
        ApplyPresentationFocus();
    }

    partial void OnZoomChanged(double value)
    {
        var clamped = NarrativeGraphZoomPolicy.Clamp(value, IsAccessibilityZoomEnabled);
        if (Math.Abs(clamped - value) > double.Epsilon)
        {
            Zoom = clamped;
            return;
        }

        var next = value >= 0.75
            ? NarrativeGraphDetailLevel.Detailed
            : value >= 0.35
                ? NarrativeGraphDetailLevel.Compact
                : NarrativeGraphDetailLevel.Overview;
        if (next == DetailLevel)
        {
            return;
        }

        DetailLevel = next;
        ApplyPresentationState();
        Status = $"{DetailLevel} node detail enabled at {value:P0} zoom.";
    }

    partial void OnIsAccessibilityZoomEnabledChanged(bool value)
    {
        Zoom = NarrativeGraphZoomPolicy.Clamp(Zoom, value);
        Status = value
            ? "Accessibility zoom enabled. Maximum zoom is 300%."
            : "Standard zoom enabled. Maximum zoom is 150%.";
    }

    partial void OnActiveFocusCategoryChanged(NarrativeGraphFocusCategory? value) =>
        ApplyPresentationFocus();

    partial void OnSelectedQuestStageFocusChanged(
        NarrativeGraphQuestStageFocusOption value)
    {
        if (!value.IsAllStages && ActiveFocusCategory is not null)
        {
            ActiveFocusCategory = null;
        }

        ApplyPresentationFocus();
    }

    [RelayCommand]
    private void ToggleMode()
    {
        IsEditMode = !IsEditMode;
        ApplyPresentationState();

        Status = IsEditMode
            ? "Edit interaction enabled for the active PluginBench draft."
            : "View interaction enabled. Connector changes are blocked.";
    }

    [RelayCommand]
    private void ClearSelection() => SelectedNodes.Clear();

    public override void Connect(
        ConnectorViewModelBase source,
        ConnectorViewModelBase target)
    {
        if (!IsEditMode || source == target)
        {
            Status = "Connection ignored because the graph is in View mode or the endpoints match.";
            return;
        }

        if (Connections.Any(connection =>
                connection.Source == source && connection.Target == target))
        {
            Status = "Duplicate connection ignored.";
            return;
        }

        if (PersistentConnectionRequested is not null
            && source is NarrativeGraphConnectorViewModel sourceConnector
            && target is NarrativeGraphConnectorViewModel targetConnector)
        {
            Status = PersistentConnectionRequested(
                sourceConnector.NodeId,
                targetConnector.NodeId)
                    ? "Draft connection added."
                    : "The authoring grammar rejected this connection.";
            return;
        }

        base.Connect(source, target);
        ConnectionCount = Connections.Count;
        Status = "Temporary connection added successfully.";
    }

    public override void DisconnectConnector(ConnectorViewModelBase connector)
    {
        if (!IsEditMode)
        {
            Status = "Disconnection ignored in View mode.";
            return;
        }

        if (PersistentDisconnectRequested is not null
            && connector is NarrativeGraphConnectorViewModel persistentConnector)
        {
            Status = PersistentDisconnectRequested(persistentConnector.NodeId)
                ? "Draft connection removed."
                : "No removable draft connection was attached to this node.";
            return;
        }

        base.DisconnectConnector(connector);
        ConnectionCount = Connections.Count;
        Status = "Temporary connections removed from the connector.";
    }

    private void LoadDefinitionCore(NarrativeGraphDefinition fixture, string sourceLabel)
    {
        var stopwatch = Stopwatch.StartNew();
        var nodeMap = fixture.Nodes.ToDictionary(
            definition => definition.Id,
            definition => new NarrativeGraphNodeViewModel(
                definition,
                DetailLevel,
                IsEditMode),
            StringComparer.Ordinal);
        var nodes = new ObservableCollection<object?>(nodeMap.Values);
        var connections = new ObservableCollection<ConnectionViewModelBase>();
        foreach (var definition in fixture.Connections)
        {
            var source = nodeMap[definition.SourceId].OutputConnector;
            var target = nodeMap[definition.TargetId].InputConnector;
            source.IsConnected = true;
            target.IsConnected = true;
            connections.Add(new NarrativeGraphConnectionViewModel(
                this,
                source,
                target,
                ConnectionLabel(definition.Kind),
                definition.Kind,
                DetailLevel));
        }

        Nodes = nodes;
        Connections = connections;
        SelectedNodes.Clear();
        stopwatch.Stop();
        ScenarioName = fixture.Name;
        NodeCount = nodes.Count;
        ConnectionCount = connections.Count;
        RefreshNavigationState();
        NarrativeGraphLayoutAdapter.Apply(
            nodeMap.Values.ToArray(),
            connections.OfType<NarrativeGraphConnectionViewModel>().ToArray(),
            SelectedLayoutMode);
        Status = $"{sourceLabel} materialized in {stopwatch.Elapsed.TotalMilliseconds:F1} ms.";
    }

    private void SelectedNodesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SelectedCount = SelectedNodes.Count;
        var selectedNodes = SelectedNodes.OfType<NarrativeGraphNodeViewModel>().ToArray();
        var selected = selectedNodes.LastOrDefault();
        SelectedNodeId = selected?.Id;
        if (selectedNodes.Length > 1)
        {
            SelectedNodeTitle = $"{selectedNodes.Length} nodes selected";
            SelectedNodeKind = "Multi-selection";
            SelectedNodeIdentity = string.Join(
                ", ",
                selectedNodes.Take(4).Select(node => node.Id)) +
                (selectedNodes.Length > 4 ? ", ..." : string.Empty);
            SelectedNodeDetail = "Inspector detail follows the most recently selected node while the complete selection remains highlighted.";
            SelectedNodePathLabel = selected?.PathLabel ?? "Multiple source paths selected.";
            SelectedNodeSourceState = "Multiple source states";
            return;
        }

        RefreshSelectedNode();
    }

    private void RefreshSelectedNode()
    {
        var selected = SelectedNodes.OfType<NarrativeGraphNodeViewModel>().LastOrDefault();
        SelectedNodeTitle = selected?.Title ?? "No graph node selected";
        SelectedNodeKind = selected?.Kind ?? "Narrative graph";
        SelectedNodeIdentity = selected?.SourceIdentity
            ?? selected?.Id
            ?? "Select a node to inspect its source context.";
        SelectedNodeDetail = selected?.Detail ?? "The graph is immutable in View mode.";
        SelectedNodePathLabel = selected?.PathLabel ?? "No proven source path.";
        SelectedNodeSourceState = selected?.SourceState ?? "No source selected";
    }

    private void ApplyPresentationState()
    {
        foreach (var node in Nodes.OfType<NarrativeGraphNodeViewModel>())
        {
            node.ApplyPresentation(DetailLevel, IsEditMode);
        }

        foreach (var connection in Connections.OfType<NarrativeGraphConnectionViewModel>())
        {
            connection.ApplyPresentation(DetailLevel);
        }

        ApplyPresentationFocus();
    }

    private void RefreshNavigationState()
    {
        var nodes = Nodes.OfType<NarrativeGraphNodeViewModel>().ToArray();
        SelectedLayoutMode = NarrativeGraphLayoutAdapter.Recommend(
            nodes,
            Connections.OfType<NarrativeGraphConnectionViewModel>().ToArray());
        QuestStageFocusOptions.Clear();
        QuestStageFocusOptions.Add(NarrativeGraphQuestStageFocusOption.AllStages);
        foreach (var stageNumber in nodes
                     .Where(node => node.QuestStageNumber is not null)
                     .Select(node => node.QuestStageNumber!.Value)
                     .Distinct()
                     .OrderBy(value => value))
        {
            QuestStageFocusOptions.Add(new NarrativeGraphQuestStageFocusOption(
                stageNumber,
                $"Quest Stage: {stageNumber}"));
        }

        SelectedQuestStageFocus = NarrativeGraphQuestStageFocusOption.AllStages;
        ActiveFocusCategory = null;
        OnPropertyChanged(nameof(CanFocusEntryPoints));
        OnPropertyChanged(nameof(CanFocusTerminalNodes));
        OnPropertyChanged(nameof(HasDialogueCategory));
        OnPropertyChanged(nameof(HasConditionCategory));
        OnPropertyChanged(nameof(HasQuestStageCategory));
        OnPropertyChanged(nameof(HasSceneCategory));
        OnPropertyChanged(nameof(HasScriptCategory));
        OnPropertyChanged(nameof(HasUnresolvedCategory));
    }

    private bool HasCategory(NarrativeGraphFocusCategory category) =>
        Nodes.OfType<NarrativeGraphNodeViewModel>().Any(node => node.IsCategory(category));

    private void ApplyPresentationFocus()
    {
        var nodes = Nodes.OfType<NarrativeGraphNodeViewModel>().ToArray();
        var stageContext = SelectedQuestStageFocus.StageNumber is { } stageNumber
            ? BuildStageContext(stageNumber)
            : null;
        var hasFocus = ActiveFocusCategory is not null || stageContext is not null;
        foreach (var node in nodes)
        {
            var focused = ActiveFocusCategory is { } category
                ? node.IsCategory(category)
                : stageContext?.Contains(node.Id) == true;
            node.PresentationOpacity = !hasFocus || focused ? 1d : 0.38d;
        }

        var byId = nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        foreach (var connection in Connections.OfType<NarrativeGraphConnectionViewModel>())
        {
            connection.PresentationOpacity = !hasFocus
                ? 0.78d
                : byId.GetValueOrDefault(connection.SourceNodeId)?.PresentationOpacity == 1d
                    && byId.GetValueOrDefault(connection.TargetNodeId)?.PresentationOpacity == 1d
                        ? 0.62d
                        : 0.14d;
        }
    }

    private HashSet<string> BuildStageContext(int stageNumber)
    {
        var context = Nodes
            .OfType<NarrativeGraphNodeViewModel>()
            .Where(node => node.QuestStageNumber == stageNumber)
            .Select(node => node.Id)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var connection in Connections.OfType<NarrativeGraphConnectionViewModel>())
        {
            if (context.Contains(connection.SourceNodeId))
            {
                context.Add(connection.TargetNodeId);
            }
            else if (context.Contains(connection.TargetNodeId))
            {
                context.Add(connection.SourceNodeId);
            }
        }

        return context;
    }

    private static string ConnectionLabel(NarrativeGraphConnectionKind kind) => kind switch
    {
        NarrativeGraphConnectionKind.Flow => "Flow",
        NarrativeGraphConnectionKind.Gate => "Gate",
        NarrativeGraphConnectionKind.TopicLink => "Topic",
        NarrativeGraphConnectionKind.Scene => "Scene",
        _ => "Unresolved",
    };
}

public sealed partial class NarrativeGraphNodeViewModel : NodeViewModelBase
{
    [ObservableProperty]
    private string _detail;

    [ObservableProperty]
    private bool _showDetailed;

    [ObservableProperty]
    private bool _showCompact;

    [ObservableProperty]
    private bool _showOverview;

    [ObservableProperty]
    private double _connectorOpacity = 1d;

    [ObservableProperty]
    private double _presentationOpacity = 1d;

    public NarrativeGraphNodeViewModel(
        NarrativeGraphNodeDefinition definition,
        NarrativeGraphDetailLevel detailLevel,
        bool isEditMode)
    {
        Id = definition.Id;
        NodeKind = definition.Kind;
        Kind = definition.Kind.ToString();
        KindCode = KindCodeFor(definition.Kind);
        _detail = definition.Detail;
        Title = definition.Label;
        PathLabel = definition.PathLabel
            ?? definition.Id.Replace("node-", "Path ", StringComparison.Ordinal);
        OrderKey = definition.OrderKey ?? definition.Id;
        SourceIdentity = definition.SourceIdentity ?? definition.Id;
        SourceState = definition.SourceState;
        IsEntry = definition.IsEntry;
        IsTerminal = definition.IsTerminal;
        QuestStageNumber = definition.QuestStageNumber;
        AccentBrush = AccentFor(definition.Kind);
        Location = new Point(definition.X, definition.Y);
        InputConnector = new NarrativeGraphConnectorViewModel
        {
            NodeId = Id,
            Title = string.Empty,
            Flow = ConnectorViewModelBase.ConnectorFlow.Input,
        };
        OutputConnector = new NarrativeGraphConnectorViewModel
        {
            NodeId = Id,
            Title = string.Empty,
            Flow = ConnectorViewModelBase.ConnectorFlow.Output,
        };
        Input.Add(InputConnector);
        Output.Add(OutputConnector);
        ApplyPresentation(detailLevel, isEditMode);
    }

    public string Id { get; }

    public NarrativeGraphNodeKind NodeKind { get; }

    public string Kind { get; }

    public string KindCode { get; }

    public string PathLabel { get; }

    public string SourceIdentity { get; }

    public string SourceState { get; }

    public string OrderKey { get; }

    public bool IsEntry { get; }

    public bool IsTerminal { get; }

    public int? QuestStageNumber { get; }

    public IBrush AccentBrush { get; }

    public NarrativeGraphConnectorViewModel InputConnector { get; }

    public NarrativeGraphConnectorViewModel OutputConnector { get; }

    public bool IsCategory(NarrativeGraphFocusCategory category) => category switch
    {
        NarrativeGraphFocusCategory.Dialogue => NodeKind is
            NarrativeGraphNodeKind.DialogueEntry or
            NarrativeGraphNodeKind.NpcResponse or
            NarrativeGraphNodeKind.PlayerChoice or
            NarrativeGraphNodeKind.Terminal,
        NarrativeGraphFocusCategory.Condition => NodeKind == NarrativeGraphNodeKind.Condition,
        NarrativeGraphFocusCategory.Scene => NodeKind == NarrativeGraphNodeKind.Scene,
        NarrativeGraphFocusCategory.Script => NodeKind == NarrativeGraphNodeKind.Script,
        NarrativeGraphFocusCategory.Unresolved => NodeKind == NarrativeGraphNodeKind.Unresolved,
        _ => false,
    };

    public void ApplyDraft(NarrativeAuthoringNode node)
    {
        Title = node.DisplayTitle;
        if (node.Kind is AuthoringNodeKind.NpcResponse
            or AuthoringNodeKind.PlayerChoice)
        {
            Detail = node.DialogueText ?? string.Empty;
        }
    }

    public void ApplyPresentation(
        NarrativeGraphDetailLevel detailLevel,
        bool isEditMode)
    {
        ShowDetailed = detailLevel == NarrativeGraphDetailLevel.Detailed;
        ShowCompact = detailLevel == NarrativeGraphDetailLevel.Compact;
        ShowOverview = detailLevel == NarrativeGraphDetailLevel.Overview;
        ConnectorOpacity = ShowOverview ? 0d : 1d;
        InputConnector.VisualOpacity = ConnectorOpacity;
        OutputConnector.VisualOpacity = ConnectorOpacity;
        InputConnector.CanConnect = isEditMode && !ShowOverview;
        OutputConnector.CanConnect = isEditMode && !ShowOverview;
    }

    private static string KindCodeFor(NarrativeGraphNodeKind kind) => kind switch
    {
        NarrativeGraphNodeKind.DialogueEntry => "ENTRY",
        NarrativeGraphNodeKind.NpcResponse => "NPC",
        NarrativeGraphNodeKind.PlayerChoice => "CHOICE",
        NarrativeGraphNodeKind.Condition => "GATE",
        NarrativeGraphNodeKind.QuestStage => "STAGE",
        NarrativeGraphNodeKind.Scene => "SCENE",
        NarrativeGraphNodeKind.Script => "SCRIPT",
        NarrativeGraphNodeKind.Terminal => "END",
        _ => "?",
    };

    private static IBrush AccentFor(NarrativeGraphNodeKind kind) => kind switch
    {
        NarrativeGraphNodeKind.DialogueEntry => NarrativeGraphBrushes.DialogueEntry,
        NarrativeGraphNodeKind.NpcResponse => NarrativeGraphBrushes.NpcResponse,
        NarrativeGraphNodeKind.PlayerChoice => NarrativeGraphBrushes.PlayerChoice,
        NarrativeGraphNodeKind.Condition => NarrativeGraphBrushes.Condition,
        NarrativeGraphNodeKind.QuestStage => NarrativeGraphBrushes.QuestStage,
        NarrativeGraphNodeKind.Scene => NarrativeGraphBrushes.Scene,
        NarrativeGraphNodeKind.Script => NarrativeGraphBrushes.Script,
        NarrativeGraphNodeKind.Terminal => NarrativeGraphBrushes.Terminal,
        _ => NarrativeGraphBrushes.Unresolved,
    };
}

public sealed partial class NarrativeGraphConnectorViewModel : ConnectorViewModelBase
{
    public string NodeId { get; init; } = string.Empty;

    [ObservableProperty]
    private double _visualOpacity = 1d;
}

public sealed partial class NarrativeGraphConnectionViewModel : ConnectionViewModelBase
{
    private readonly string _fullLabel;

    [ObservableProperty]
    private double _presentationOpacity = 0.78d;

    public NarrativeGraphConnectionViewModel(
        NodifyEditorViewModelBase editor,
        ConnectorViewModelBase source,
        ConnectorViewModelBase target,
        string label,
        NarrativeGraphConnectionKind kind,
        NarrativeGraphDetailLevel detailLevel)
        : base(editor, source, target, label)
    {
        _fullLabel = label;
        Kind = kind;
        SourceNodeId = ((NarrativeGraphConnectorViewModel)source).NodeId;
        TargetNodeId = ((NarrativeGraphConnectorViewModel)target).NodeId;
        StrokeBrush = kind switch
        {
            NarrativeGraphConnectionKind.Gate => NarrativeGraphBrushes.Condition,
            NarrativeGraphConnectionKind.TopicLink => NarrativeGraphBrushes.TopicLink,
            NarrativeGraphConnectionKind.Scene => NarrativeGraphBrushes.Scene,
            NarrativeGraphConnectionKind.Unresolved => NarrativeGraphBrushes.UnresolvedConnection,
            _ => NarrativeGraphBrushes.Flow,
        };
        ApplyPresentation(detailLevel);
    }

    public IBrush StrokeBrush { get; }

    public NarrativeGraphConnectionKind Kind { get; }

    public string SourceNodeId { get; }

    public string TargetNodeId { get; }

    public void ApplyPresentation(NarrativeGraphDetailLevel detailLevel) =>
        Text = detailLevel == NarrativeGraphDetailLevel.Detailed
            ? _fullLabel
            : string.Empty;
}

internal static class NarrativeGraphBrushes
{
    public static IBrush DialogueEntry { get; } = Brush.Parse("#4FA3FF");
    public static IBrush NpcResponse { get; } = Brush.Parse("#67B7FF");
    public static IBrush PlayerChoice { get; } = Brush.Parse("#57C7A5");
    public static IBrush Condition { get; } = Brush.Parse("#D6A84C");
    public static IBrush QuestStage { get; } = Brush.Parse("#6FBC6A");
    public static IBrush Scene { get; } = Brush.Parse("#B48BE6");
    public static IBrush Script { get; } = Brush.Parse("#E26D76");
    public static IBrush Terminal { get; } = Brush.Parse("#9AA3AD");
    public static IBrush Unresolved { get; } = Brush.Parse("#9AA3AD");
    public static IBrush TopicLink { get; } = Brush.Parse("#78899E");
    public static IBrush UnresolvedConnection { get; } = Brush.Parse("#A68A68");
    public static IBrush Flow { get; } = Brush.Parse("#607D9D");
}
