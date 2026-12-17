using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf;

public sealed record WorkspaceHeaderCommandAvailability(
    bool CanLoad = true,
    bool CanCancel = false,
    bool CanEnterView = true,
    bool CanEnterEdit = false,
    bool CanReferenceLibrary = true,
    bool CanActorSearch = false,
    bool CanClearActor = false,
    bool CanLoadActorSourceContext = false,
    bool CanOpenPapyrusLibrary = false);

public sealed record WorkspaceHeaderActorPresentation(
    string DisplayText = "",
    string ToolTip = "No actor selected. Use Actor Search to select one.",
    string SearchButtonText = "Actor Search",
    string SourceContextButtonText = "Load Source Context",
    bool IsSelected = false);

public sealed record WorkspaceHeaderPluginBenchPresentation(
    string ProjectText = "Inspection Mode",
    string StatusText = "");

public sealed record WorkspaceHeaderReferencePresentation(
    string StatusText = "Reference Setup Required",
    string ToolTip = "Configure the Skyrim Data folder and reference library.");

public sealed record WorkspaceHeaderCodeSourcePresentation(
    bool PapyrusLibraryEnabled = false,
    string PapyrusLibraryToolTip = "Available after a plugin has loaded successfully.",
    string KnowledgeLibraryToolTip = "",
    string PapyrusLibrariesToolTip = "",
    string SourceDirectoryToolTip = "",
    string CompilerToolTip = "");

public sealed record WorkspaceHeaderSearchPresentation(
    Visibility ResultsVisibility = Visibility.Collapsed);

public sealed record WorkspaceHeaderModePresentation(
    string ViewToolTip = "Use the read-only inspection workspace",
    string EditToolTip = "Enter the protected PluginBench authoring workspace");

public sealed record WorkspaceHeaderSourceSelectionPresentation(
    string ToggleContent = "Hide Paths",
    string MenuHeader = "Hide Plugin and Data Paths");

public sealed record WorkspaceHeaderLoadingPresentation(
    Visibility CancelVisibility = Visibility.Collapsed,
    Visibility ProgressVisibility = Visibility.Collapsed,
    Visibility TextVisibility = Visibility.Collapsed);

public sealed record WorkspaceHeaderPresentationState
{
    public WorkspaceHeaderPresentationState(
        bool IsLoading = false,
        WorkspaceHeaderCommandAvailability? Commands = null,
        WorkspaceHeaderActorPresentation? Actor = null,
        WorkspaceHeaderPluginBenchPresentation? PluginBench = null,
        WorkspaceHeaderReferencePresentation? Reference = null,
        WorkspaceHeaderCodeSourcePresentation? CodeSource = null,
        WorkspaceHeaderSearchPresentation? Search = null,
        WorkspaceHeaderModePresentation? Mode = null,
        WorkspaceHeaderSourceSelectionPresentation? SourceSelection = null,
        WorkspaceHeaderLoadingPresentation? Loading = null)
    {
        this.IsLoading = IsLoading;
        this.Commands = Commands ?? new();
        this.Actor = Actor ?? new();
        this.PluginBench = PluginBench ?? new();
        this.Reference = Reference ?? new();
        this.CodeSource = CodeSource ?? new();
        this.Search = Search ?? new();
        this.Mode = Mode ?? new();
        this.SourceSelection = SourceSelection ?? new();
        this.Loading = Loading ?? new();
    }

    public bool IsLoading { get; }

    public WorkspaceHeaderCommandAvailability Commands { get; }

    public WorkspaceHeaderActorPresentation Actor { get; }

    public WorkspaceHeaderPluginBenchPresentation PluginBench { get; }

    public WorkspaceHeaderReferencePresentation Reference { get; }

    public WorkspaceHeaderCodeSourcePresentation CodeSource { get; }

    public WorkspaceHeaderSearchPresentation Search { get; }

    public WorkspaceHeaderModePresentation Mode { get; }

    public WorkspaceHeaderSourceSelectionPresentation SourceSelection { get; }

    public WorkspaceHeaderLoadingPresentation Loading { get; }
}

public enum WorkspaceHeaderCommand
{
    ImportPluginBench,
    OpenPluginBenchProject,
    OpenDraft,
    SaveDraft,
    Load,
    Cancel,
    ReferenceLibrary,
    ReferenceBuilder,
    ActorSearch,
    ClearSelectedActor,
    LoadActorSourceContext,
    OpenProjectFolder,
    OpenDraftsFolder,
    OpenOutputFolder,
    ViewProjectDetails,
    Diagnostics,
    SetPapyrusCompiler,
    SetPapyrusKnowledgeLibrary,
    SetPapyrusLibraries,
    ScanCodeSourceDirectory,
    PapyrusLibrary,
    ClearSearch,
}

public enum WorkspaceHeaderBrowseKind
{
    Plugin,
    DataDirectory,
}

public enum WorkspaceHeaderToggleKind
{
    SourceSelection,
    EnhancedGraphConnections,
}

public abstract record WorkspaceHeaderRequest;

public sealed record WorkspaceHeaderCommandRequest(
    WorkspaceHeaderCommand Command) : WorkspaceHeaderRequest;

public sealed record WorkspaceHeaderBrowseRequest(
    WorkspaceHeaderBrowseKind Kind) : WorkspaceHeaderRequest;

public sealed record WorkspaceHeaderModeRequest(
    GraphInteractionMode Mode) : WorkspaceHeaderRequest;

public sealed record WorkspaceHeaderSearchRequest(
    string Query) : WorkspaceHeaderRequest;

public sealed record WorkspaceHeaderSearchNavigation(
    string QuestSourceIdentifier,
    string? NarrativeNodeIdentifier,
    string? TopologyElementIdentifier) : WorkspaceHeaderRequest;

public sealed record WorkspaceHeaderToggleRequest(
    WorkspaceHeaderToggleKind Kind,
    bool RequestedValue) : WorkspaceHeaderRequest;

public sealed class WorkspaceHeaderRequestEventArgs(
    WorkspaceHeaderRequest request) : EventArgs
{
    public WorkspaceHeaderRequest Request { get; } = request;
}

public partial class WorkspaceHeaderView : UserControl
{
    public static readonly DependencyProperty PluginPathProperty =
        DependencyProperty.Register(
            nameof(PluginPath),
            typeof(string),
            typeof(WorkspaceHeaderView),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty DataDirectoryProperty =
        DependencyProperty.Register(
            nameof(DataDirectory),
            typeof(string),
            typeof(WorkspaceHeaderView),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty SearchQueryProperty =
        DependencyProperty.Register(
            nameof(SearchQuery),
            typeof(string),
            typeof(WorkspaceHeaderView),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty SearchResultsProperty =
        DependencyProperty.Register(
            nameof(SearchResults),
            typeof(IReadOnlyList<WorkspaceSearchResult>),
            typeof(WorkspaceHeaderView),
            new PropertyMetadata(Array.Empty<WorkspaceSearchResult>()));

    public static readonly DependencyProperty CommittedModeProperty =
        DependencyProperty.Register(
            nameof(CommittedMode),
            typeof(GraphInteractionMode),
            typeof(WorkspaceHeaderView),
            new PropertyMetadata(GraphInteractionMode.View));

    public static readonly DependencyProperty EnhancedGraphConnectionsEnabledProperty =
        DependencyProperty.Register(
            nameof(EnhancedGraphConnectionsEnabled),
            typeof(bool),
            typeof(WorkspaceHeaderView),
            new PropertyMetadata(true));

    public static readonly DependencyProperty IsSourceSelectionVisibleProperty =
        DependencyProperty.Register(
            nameof(IsSourceSelectionVisible),
            typeof(bool),
            typeof(WorkspaceHeaderView),
            new PropertyMetadata(true));

    public static readonly DependencyProperty PresentationProperty =
        DependencyProperty.Register(
            nameof(Presentation),
            typeof(WorkspaceHeaderPresentationState),
            typeof(WorkspaceHeaderView),
            new PropertyMetadata(new WorkspaceHeaderPresentationState()));

    public WorkspaceHeaderView() => InitializeComponent();

    public event EventHandler<WorkspaceHeaderRequestEventArgs>? RequestRaised;

    public string PluginPath
    {
        get => (string)GetValue(PluginPathProperty);
        set => SetValue(PluginPathProperty, value);
    }

    public string DataDirectory
    {
        get => (string)GetValue(DataDirectoryProperty);
        set => SetValue(DataDirectoryProperty, value);
    }

    public string SearchQuery
    {
        get => (string)GetValue(SearchQueryProperty);
        set => SetValue(SearchQueryProperty, value);
    }

    public IReadOnlyList<WorkspaceSearchResult> SearchResults
    {
        get => (IReadOnlyList<WorkspaceSearchResult>)GetValue(SearchResultsProperty);
        set => SetValue(SearchResultsProperty, value);
    }

    public GraphInteractionMode CommittedMode
    {
        get => (GraphInteractionMode)GetValue(CommittedModeProperty);
        set => SetValue(CommittedModeProperty, value);
    }

    public bool EnhancedGraphConnectionsEnabled
    {
        get => (bool)GetValue(EnhancedGraphConnectionsEnabledProperty);
        set => SetValue(EnhancedGraphConnectionsEnabledProperty, value);
    }

    public bool IsSourceSelectionVisible
    {
        get => (bool)GetValue(IsSourceSelectionVisibleProperty);
        set => SetValue(IsSourceSelectionVisibleProperty, value);
    }

    public WorkspaceHeaderPresentationState Presentation
    {
        get => (WorkspaceHeaderPresentationState)GetValue(PresentationProperty);
        set => SetValue(PresentationProperty, value);
    }

    internal void FocusSearch(bool selectAll = false)
    {
        SearchTextBox.Focus();
        if (selectAll)
            SearchTextBox.SelectAll();
    }

    private void Command_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WorkspaceHeaderCommand command })
            Raise(new WorkspaceHeaderCommandRequest(command));
    }

    private void BrowsePlugin_Click(object sender, RoutedEventArgs e) =>
        Raise(new WorkspaceHeaderBrowseRequest(WorkspaceHeaderBrowseKind.Plugin));

    private void BrowseDataDirectory_Click(object sender, RoutedEventArgs e) =>
        Raise(new WorkspaceHeaderBrowseRequest(WorkspaceHeaderBrowseKind.DataDirectory));

    private void EnterViewMode_Click(object sender, RoutedEventArgs e) =>
        Raise(new WorkspaceHeaderModeRequest(GraphInteractionMode.View));

    private void EnterEditMode_Click(object sender, RoutedEventArgs e) =>
        Raise(new WorkspaceHeaderModeRequest(GraphInteractionMode.Edit));

    private void SourceSelectionToggle_Click(object sender, RoutedEventArgs e) =>
        Raise(new WorkspaceHeaderToggleRequest(
            WorkspaceHeaderToggleKind.SourceSelection,
            !IsSourceSelectionVisible));

    private void EnhancedGraphConnections_Click(object sender, RoutedEventArgs e)
    {
        var requested = sender switch
        {
            MenuItem menu => menu.IsChecked,
            _ => !EnhancedGraphConnectionsEnabled,
        };
        if (sender is MenuItem checkedMenu)
            checkedMenu.IsChecked = EnhancedGraphConnectionsEnabled;
        Raise(new WorkspaceHeaderToggleRequest(
            WorkspaceHeaderToggleKind.EnhancedGraphConnections,
            requested));
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // MainWindow may reapply the query while recreating the header. Only
        // keyboard-driven edits are user requests; external state hydration
        // must remain side-effect free.
        if (sender is TextBox textBox
            && (textBox.IsKeyboardFocusWithin
                || ReferenceEquals(Keyboard.FocusedElement, textBox)))
        {
            Raise(new WorkspaceHeaderSearchRequest(SearchQuery));
        }
    }

    private void SearchResultsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: WorkspaceSearchResult result })
        {
            Raise(new WorkspaceHeaderSearchNavigation(
                result.Quest.SourceIdentifier,
                result.NarrativeNodeIdentifier,
                result.TopologyElementIdentifier));
        }
    }

    private void CommandClearSearch_Click(object sender, RoutedEventArgs e) =>
        Raise(new WorkspaceHeaderCommandRequest(WorkspaceHeaderCommand.ClearSearch));

    private void Raise(WorkspaceHeaderRequest request) =>
        RequestRaised?.Invoke(this, new WorkspaceHeaderRequestEventArgs(request));
}
