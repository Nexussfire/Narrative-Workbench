using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Avalonia;

public sealed partial class MainWindow : Window
{
    private readonly ShellLayoutSettingsStore _layoutSettingsStore = new();
    private DiagnosticsWindow? _diagnosticsWindow;
    private GridLength _expandedDiagnosticsHeight = new(150);
    private double _preferredExplorerWidth = ShellLayoutSettings.DefaultExplorerWidth;
    private double _preferredInspectorWidth = ShellLayoutSettings.DefaultInspectorWidth;
    private bool _sidebarWidthsAreConstrained;
    private bool _layoutIsInitialized;
    private bool _diagnosticsCollapsedForConstrainedHeight;
    private bool _restoreDiagnosticsAfterConstrainedHeight;

    public MainWindow()
    {
        InitializeComponent();
        if (!OperatingSystem.IsWindows())
        {
            WindowDecorations = global::Avalonia.Controls.WindowDecorations.Full;
            ApplicationTitleBar.IsVisible = false;
            ResizeAnchorLayer.IsVisible = false;
            WindowRoot.RowDefinitions[0].Height = new GridLength(0);
        }
        else
        {
            ConfigureResizeAnchors();
        }
        LoadLayoutSettings();
        Opened += WindowOpened;
        AddHandler(
            InputElement.KeyDownEvent,
            WindowKeyDown,
            RoutingStrategies.Bubble,
            handledEventsToo: true);
        var fitGraphShortcut = new RelayCommand(FrameGraph);
        var centerSelectedShortcut = new RelayCommand(CenterSelectedGraphNode);
        var resetZoomShortcut = new RelayCommand(() => SetZoom(1d));
        WorkspaceTabs.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.F),
            Command = fitGraphShortcut,
        });
        WorkspaceTabs.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.Home),
            Command = centerSelectedShortcut,
        });
        WorkspaceTabs.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.D0),
            Command = resetZoomShortcut,
        });
        WorkspaceTabs.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.NumPad0),
            Command = resetZoomShortcut,
        });
        SizeChanged += WindowSizeChanged;
        Closing += WindowClosing;
    }

    private WorkbenchShellViewModel? Shell => DataContext as WorkbenchShellViewModel;

    private void ConfigureResizeAnchors()
    {
        SetupResizeAnchor(ResizeWest, StandardCursorType.LeftSide, WindowEdge.West);
        SetupResizeAnchor(ResizeEast, StandardCursorType.RightSide, WindowEdge.East);
        SetupResizeAnchor(ResizeNorth, StandardCursorType.TopSide, WindowEdge.North);
        SetupResizeAnchor(ResizeSouth, StandardCursorType.BottomSide, WindowEdge.South);
        SetupResizeAnchor(ResizeNorthWest, StandardCursorType.TopLeftCorner, WindowEdge.NorthWest);
        SetupResizeAnchor(ResizeNorthEast, StandardCursorType.TopRightCorner, WindowEdge.NorthEast);
        SetupResizeAnchor(ResizeSouthWest, StandardCursorType.BottomLeftCorner, WindowEdge.SouthWest);
        SetupResizeAnchor(ResizeSouthEast, StandardCursorType.BottomRightCorner, WindowEdge.SouthEast);
        PropertyChanged += (_, args) =>
        {
            if (args.Property == WindowStateProperty)
            {
                ResizeAnchorLayer.IsVisible = WindowState == WindowState.Normal;
            }
        };
    }

    private void SetupResizeAnchor(
        Control control,
        StandardCursorType cursorType,
        WindowEdge edge)
    {
        control.Cursor = new Cursor(cursorType);
        control.PointerPressed += (_, eventArgs) =>
        {
            if (CanResize && WindowState == WindowState.Normal)
            {
                BeginResizeDrag(edge, eventArgs);
            }
        };
    }

    private void ZoomQuarterClicked(object? sender, RoutedEventArgs e) => SetZoom(0.25);

    private void ZoomHalfClicked(object? sender, RoutedEventArgs e) => SetZoom(0.5);

    private void ZoomFullClicked(object? sender, RoutedEventArgs e) => SetZoom(1.0);

    private void FitGraphClicked(object? sender, RoutedEventArgs e) => FrameGraph();

    private void CenterSelectedGraphNodeClicked(object? sender, RoutedEventArgs e) =>
        CenterSelectedGraphNode();

    private void ApplyGraphLayoutClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell?.Graph.ApplySelectedLayout() == true)
        {
            Dispatcher.UIThread.Post(FrameGraph, DispatcherPriority.Loaded);
        }
    }

    private void FocusGraphEntriesClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is { } shell)
        {
            FrameGraphNodes(shell.Graph.EntryNodes, "entry points");
        }
    }

    private void FocusGraphTerminalsClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is { } shell)
        {
            FrameGraphNodes(shell.Graph.TerminalNodes, "terminal nodes");
        }
    }

    private void FocusDialogueClicked(object? sender, RoutedEventArgs e) =>
        ToggleGraphCategory(NarrativeGraphFocusCategory.Dialogue);

    private void FocusConditionClicked(object? sender, RoutedEventArgs e) =>
        ToggleGraphCategory(NarrativeGraphFocusCategory.Condition);

    private void FocusSceneClicked(object? sender, RoutedEventArgs e) =>
        ToggleGraphCategory(NarrativeGraphFocusCategory.Scene);

    private void FocusScriptClicked(object? sender, RoutedEventArgs e) =>
        ToggleGraphCategory(NarrativeGraphFocusCategory.Script);

    private void FocusUnresolvedClicked(object? sender, RoutedEventArgs e) =>
        ToggleGraphCategory(NarrativeGraphFocusCategory.Unresolved);

    private void ToggleGraphCategory(NarrativeGraphFocusCategory category)
    {
        if (Shell is { } shell)
        {
            shell.Graph.ToggleCategoryFocus(category);
            shell.Graph.Status = shell.Graph.ActiveFocusCategory is { } active
                ? $"Focused {active} graph nodes."
                : "Graph category focus cleared.";
        }
    }

    private void ShowAllGraphCategoriesClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is { } shell)
        {
            shell.Graph.ClearFocus();
            shell.Graph.Status = "Showing all graph categories and stages.";
        }
    }

    private void QuestStageFocusSelectionChanged(
        object? sender,
        SelectionChangedEventArgs e)
    {
        if (Shell is not { } shell
            || sender is not ComboBox
            {
                SelectedItem: NarrativeGraphQuestStageFocusOption option,
            })
        {
            return;
        }

        shell.SelectedStage = option.StageNumber is { } stageNumber
            ? shell.Stages.FirstOrDefault(stage => stage.Number == stageNumber)
            : null;
        shell.Graph.Status = option.IsAllStages
            ? "Quest-stage focus cleared."
            : $"Focused graph context for quest stage {option.StageNumber}.";
    }

    private async void BrowsePluginClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Skyrim plugin read-only",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Skyrim plugins")
                {
                    Patterns = ["*.esp", "*.esm", "*.esl"],
                },
            ],
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        shell.PluginPath = path;
        if (string.IsNullOrWhiteSpace(shell.DataDirectory))
        {
            shell.DataDirectory = Path.GetDirectoryName(path) ?? string.Empty;
        }
    }

    private async void BrowseDataDirectoryClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select the Skyrim Data directory",
            AllowMultiple = false,
        });
        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            shell.DataDirectory = path;
        }
    }

    private async void LoadPluginClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        await shell.LoadAsync();
        Dispatcher.UIThread.Post(FrameGraph, DispatcherPriority.Loaded);
    }

    private void CancelLoadClicked(object? sender, RoutedEventArgs e) =>
        Shell?.CancelLoad();

    private void ReferenceLibraryClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        new ReferenceLibraryWindow { DataContext = shell }.Show(this);
    }

    private void ReferenceBuilderClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        var result = AvaloniaReferenceBuilderLauncher.Launch();
        shell.Status = result;
    }

    private async void ActorSearchClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        try
        {
            var result = await shell.LoadActorSearchAsync();
            var window = new ActorSearchWindow
            {
                DataContext = new ActorSearchViewModel(result),
            };
            window.HighlightRequested += async (_, identity) =>
                await shell.HighlightQuestsForActorAsync(identity);
            window.Show(this);
        }
        catch (Exception exception)
        {
            shell.Status = $"Actor Search failed: {exception.Message}";
        }
    }

    private async void ImportPluginBenchClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell || string.IsNullOrWhiteSpace(shell.PluginPath))
        {
            return;
        }

        var prompt = new ProjectNameWindow
        {
            ProposedName = Path.GetFileNameWithoutExtension(shell.PluginPath),
        };
        var name = await prompt.ShowDialog<string?>(this);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            await shell.ImportCurrentPluginAsync(name);
            Dispatcher.UIThread.Post(FrameGraph, DispatcherPriority.Loaded);
        }
        catch (Exception exception)
        {
            shell.Status = $"PluginBench import failed: {exception.Message}";
        }
    }

    private async void OpenPluginBenchClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open PluginBench project.json",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("PluginBench project") { Patterns = ["project.json"] }],
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await shell.OpenProjectAsync(path);
            Dispatcher.UIThread.Post(FrameGraph, DispatcherPriority.Loaded);
        }
        catch (Exception exception)
        {
            shell.Status = $"PluginBench project open failed: {exception.Message}";
        }
    }

    private void ProjectDetailsClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell?.CurrentProject is { } project)
        {
            new ProjectDetailsWindow { DataContext = project }.Show(this);
        }
    }

    private async void OpenProjectFolderClicked(object? sender, RoutedEventArgs e) =>
        await OpenFolderAsync(Shell?.CurrentProject?.ProjectDirectory);

    private async void OpenDraftsFolderClicked(object? sender, RoutedEventArgs e) =>
        await OpenFolderAsync(Shell?.CurrentProject?.DraftsDirectory);

    private async void OpenOutputFolderClicked(object? sender, RoutedEventArgs e) =>
        await OpenFolderAsync(Shell?.CurrentProject?.OutputDirectory);

    private async Task OpenFolderAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return;
        }

        await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path));
    }

    private void FitGraphContextClicked(object? sender, RoutedEventArgs e) => FrameGraph();

    private void ResetGraphZoomContextClicked(object? sender, RoutedEventArgs e) => SetZoom(1d);

    private void ClearGraphSelectionContextClicked(object? sender, RoutedEventArgs e) =>
        Shell?.Graph.ClearSelectionCommand.Execute(null);

    private async void WindowOpened(object? sender, EventArgs e)
    {
        if (Shell is { } shell)
        {
            await shell.RefreshReferenceLibraryAsync();
        }

        Dispatcher.UIThread.Post(FrameGraph, DispatcherPriority.Loaded);
    }

    private void ApplicationTitleBarPointerPressed(
        object? sender,
        PointerPressedEventArgs e)
    {
        if (e.Source is Button)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximizedState();
            return;
        }

        BeginMoveDrag(e);
    }

    private void MinimizeWindowClicked(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaximizeWindowClicked(object? sender, RoutedEventArgs e) =>
        ToggleMaximizedState();

    private void CloseWindowClicked(object? sender, RoutedEventArgs e) => Close();

    private void ToggleMaximizedState() =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    private void WindowKeyDown(object? sender, KeyEventArgs e)
    {
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (control && e.Key == Key.F)
        {
            QuestFilterTextBox.Focus();
            QuestFilterTextBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (control && e.Key == Key.Z && Shell is { } undoShell)
        {
            undoShell.Undo();
            e.Handled = true;
            return;
        }

        if (control && e.Key == Key.Y && Shell is { } redoShell)
        {
            redoShell.Redo();
            e.Handled = true;
            return;
        }

        if (control && e.Key is Key.D1 or Key.NumPad1)
        {
            InspectorTabs.SelectedIndex = 0;
            e.Handled = true;
            return;
        }

        if (control && e.Key is Key.D2 or Key.NumPad2)
        {
            InspectorTabs.SelectedIndex = 1;
            e.Handled = true;
            return;
        }

        if (control && e.Key is Key.D3 or Key.NumPad3)
        {
            InspectorTabs.SelectedIndex = 2;
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && Shell is { } shell)
        {
            shell.Graph.ClearSelectionCommand.Execute(null);
            shell.Status = "Graph selection cleared.";
            e.Handled = true;
        }
    }

    private void SetZoom(double zoom)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        shell.Graph.Zoom = NarrativeGraphZoomPolicy.Clamp(
            zoom,
            shell.Graph.IsAccessibilityZoomEnabled);
        shell.Graph.Status = $"Zoom set to {shell.Graph.Zoom:P0}.";
    }

    private void EnterViewModeClicked(object? sender, RoutedEventArgs e) =>
        Shell?.EnterViewMode();

    private async void EnterEditModeClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        try
        {
            var gate = await shell.EnterEditModeAsync();
            if (gate.State == NarrativeWorkbench.PluginBench.PluginBenchAuthoringGateState.ImportRequired
                && shell.CanImportCurrentPlugin)
            {
                ImportPluginBenchClicked(sender, e);
            }
        }
        catch (Exception exception)
        {
            shell.Status = $"Could not enter Edit Mode: {exception.Message}";
        }
    }

    private void ApplyDraftChangesClicked(object? sender, RoutedEventArgs e) =>
        Shell?.ApplySelectedNodeDraft();

    private void UndoClicked(object? sender, RoutedEventArgs e) => Shell?.Undo();

    private void RedoClicked(object? sender, RoutedEventArgs e) => Shell?.Redo();

    private async void SaveDraftClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        try
        {
            await shell.SaveDraftAsync();
        }
        catch (Exception exception)
        {
            shell.Status = $"Draft save failed: {exception.Message}";
        }
    }

    private async void SaveDraftAsClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { CurrentProject: { } project } shell)
        {
            return;
        }

        var folder = await StorageProvider.TryGetFolderFromPathAsync(project.DraftsDirectory);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Narrative Workbench draft",
            DefaultExtension = "nwdraft",
            SuggestedStartLocation = folder,
            SuggestedFileName = $"{shell.SelectedQuest?.EditorId ?? "Quest"}.nwdraft",
            FileTypeChoices = [new FilePickerFileType("Narrative Workbench draft") { Patterns = ["*.nwdraft"] }],
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await shell.SaveDraftAsync(path);
        }
        catch (Exception exception)
        {
            shell.Status = $"Draft save failed: {exception.Message}";
        }
    }

    private async void OpenDraftClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Narrative Workbench draft",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Narrative Workbench draft") { Patterns = ["*.nwdraft"] }],
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await shell.OpenDraftAsync(path);
            Dispatcher.UIThread.Post(FrameGraph, DispatcherPriority.Loaded);
        }
        catch (Exception exception)
        {
            shell.Status = $"Draft open failed: {exception.Message}";
        }
    }

    private void FrameGraph()
    {
        if (Shell is not { } shell ||
            Editor.Bounds.Width <= 0d ||
            Editor.Bounds.Height <= 0d)
        {
            return;
        }

        var nodes = shell.Graph.Nodes.OfType<NarrativeGraphNodeViewModel>().ToArray();
        if (nodes.Length == 0)
        {
            return;
        }

        FrameGraphNodes(nodes, "complete graph");
    }

    private void FrameGraphNodes(
        IReadOnlyList<NarrativeGraphNodeViewModel> nodes,
        string description)
    {
        if (Shell is not { } shell
            || nodes.Count == 0
            || Editor.Bounds.Width <= 0d
            || Editor.Bounds.Height <= 0d)
        {
            return;
        }

        const double nodeWidth = 252d;
        const double nodeHeight = 132d;
        const double padding = 20d;
        var minX = nodes.Min(node => node.Location.X);
        var minY = nodes.Min(node => node.Location.Y);
        var graphWidth = nodes.Max(node => node.Location.X) - minX + nodeWidth;
        var graphHeight = nodes.Max(node => node.Location.Y) - minY + nodeHeight;
        var requestedZoom = Math.Min(
            (Editor.Bounds.Width - padding * 2d) / graphWidth,
            (Editor.Bounds.Height - padding * 2d) / graphHeight);
        var zoom = NarrativeGraphZoomPolicy.Clamp(
            requestedZoom,
            shell.Graph.IsAccessibilityZoomEnabled);

        Editor.ZoomCenter = new RelativePoint(0d, 0d, RelativeUnit.Absolute);
        Editor.Zoom = zoom;
        var offsetX = padding - minX * zoom;
        var offsetY = padding - minY * zoom;
        Editor.OffsetX = offsetX;
        Editor.OffsetY = offsetY;
        Editor.ViewTranslateTransform.X = offsetX;
        Editor.ViewTranslateTransform.Y = offsetY;
        shell.Graph.Zoom = zoom;
        shell.Graph.Status = requestedZoom < NarrativeGraphZoomPolicy.MinimumZoom
            ? $"{description} framed at the {NarrativeGraphZoomPolicy.MinimumZoom:P0} overview limit; pan to inspect the remaining extent."
            : $"Framed {description} at {zoom:P0}.";
    }

    private void CenterSelectedGraphNode()
    {
        if (Shell is not { } shell
            || shell.Graph.SelectedNodes.OfType<NarrativeGraphNodeViewModel>().LastOrDefault() is not { } node
            || Editor.Bounds.Width <= 0d
            || Editor.Bounds.Height <= 0d)
        {
            return;
        }

        const double nodeWidth = 252d;
        var nodeHeight = node.ShowDetailed
            ? 110d
            : node.ShowCompact
                ? 54d
                : 28d;
        var offsetX = Editor.Bounds.Width / 2d
            - (node.Location.X + nodeWidth / 2d) * Editor.Zoom;
        var offsetY = Editor.Bounds.Height / 2d
            - (node.Location.Y + nodeHeight / 2d) * Editor.Zoom;

        Editor.ZoomCenter = new RelativePoint(0d, 0d, RelativeUnit.Absolute);
        Editor.OffsetX = offsetX;
        Editor.OffsetY = offsetY;
        Editor.ViewTranslateTransform.X = offsetX;
        Editor.ViewTranslateTransform.Y = offsetY;
        shell.Graph.Status = $"Centered {node.Title}.";
    }

    private void ToggleDiagnosticsClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        shell.IsDiagnosticsExpanded = !shell.IsDiagnosticsExpanded;
        ApplyDiagnosticsLayout();
    }

    private void UndockDiagnosticsClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell || _diagnosticsWindow is not null)
        {
            return;
        }

        shell.IsDiagnosticsDocked = false;
        ApplyDiagnosticsLayout();
        _diagnosticsWindow = new DiagnosticsWindow
        {
            DataContext = shell,
        };
        _diagnosticsWindow.DockRequested += DiagnosticsWindowDockRequested;
        _diagnosticsWindow.Closed += DiagnosticsWindowClosed;
        _diagnosticsWindow.Show(this);
    }

    private void DiagnosticsWindowDockRequested(object? sender, EventArgs e)
    {
        if (Shell is { } shell)
        {
            shell.IsDiagnosticsDocked = true;
            shell.IsDiagnosticsExpanded = true;
            ApplyDiagnosticsLayout();
        }
    }

    private void DiagnosticsWindowClosed(object? sender, EventArgs e)
    {
        if (_diagnosticsWindow is not null)
        {
            _diagnosticsWindow.DockRequested -= DiagnosticsWindowDockRequested;
            _diagnosticsWindow.Closed -= DiagnosticsWindowClosed;
            _diagnosticsWindow = null;
        }

        if (Shell is { IsDiagnosticsDocked: false } shell)
        {
            shell.IsDiagnosticsDocked = true;
            shell.IsDiagnosticsExpanded = true;
            ApplyDiagnosticsLayout();
        }
    }

    private void ApplyDiagnosticsLayout()
    {
        if (Shell is not { } shell)
        {
            return;
        }

        var rows = ShellRoot.RowDefinitions;
        var diagnosticsRow = ShellRoot.RowDefinitions[3];
        if (diagnosticsRow.Height.IsAbsolute && diagnosticsRow.Height.Value > 42)
        {
            _expandedDiagnosticsHeight = diagnosticsRow.Height;
        }

        var isDocked = shell.IsDiagnosticsDocked;
        DiagnosticsPanel.IsVisible = isDocked;
        DiagnosticsSplitter.IsVisible = isDocked && shell.IsDiagnosticsExpanded;
        DockedDiagnosticsView.IsVisible = shell.IsDiagnosticsExpanded;
        rows[2].Height = isDocked && shell.IsDiagnosticsExpanded ? new GridLength(5) : new GridLength(0);
        rows[3].Height = !isDocked
            ? new GridLength(0)
            : shell.IsDiagnosticsExpanded
                ? _expandedDiagnosticsHeight
                : new GridLength(40);
    }

    private void InspectQuestContextClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is { SelectedQuest: { } quest } shell)
        {
            shell.Status = $"Inspecting {quest.EditorId} in the read-only Quest view.";
        }
    }

    private void QuestDataGridLoadingRow(object? sender, DataGridRowEventArgs e)
    {
        e.Row.Bind(
            DataGridRow.BackgroundProperty,
            new Binding(nameof(QuestListItem.HighlightBackground)));
    }

    private void HighlightQuestNpcsContextClicked(object? sender, RoutedEventArgs e)
    {
        if (Shell is { SelectedQuest: { } quest } shell)
        {
            shell.Status = $"Related NPC highlight requested for {quest.EditorId}.";
        }
    }

    private async void CopyQuestEditorIdContextClicked(object? sender, RoutedEventArgs e)
    {
        await CopyTextAsync(Shell?.SelectedQuest?.EditorId);
    }

    private async void CopyQuestSourceIdentityContextClicked(object? sender, RoutedEventArgs e)
    {
        await CopyTextAsync(Shell?.SelectedQuest?.SourceIdentity);
    }

    private void ViewNpcConnectionsContextClicked(object? sender, RoutedEventArgs e)
    {
        if (NpcConnectionsDataGrid.SelectedItem is SkyrimNpcQuestAssociation npc && Shell is { } shell)
        {
            shell.Status = $"Viewing narrative connections for {npc.DisplayName}.";
        }
    }

    private async void NpcConnectionsDataGridPointerPressed(
        object? sender,
        PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(NpcConnectionsDataGrid).Properties.IsLeftButtonPressed
            || e.Source is not Visual source
            || Shell is not { } shell)
        {
            return;
        }

        var row = source as DataGridRow
            ?? source.GetVisualAncestors().OfType<DataGridRow>().FirstOrDefault();
        if (row?.DataContext is not SkyrimNpcQuestAssociation npc)
        {
            return;
        }

        NpcConnectionsDataGrid.SelectedItem = npc;
        await shell.HighlightQuestsForActorAsync(npc.SourceIdentity);
    }

    private async void HighlightNpcQuestsContextClicked(object? sender, RoutedEventArgs e)
    {
        if (NpcConnectionsDataGrid.SelectedItem is SkyrimNpcQuestAssociation npc && Shell is { } shell)
        {
            await shell.HighlightQuestsForActorAsync(npc.SourceIdentity);
        }
    }

    private async void CopyNpcSourceIdentityContextClicked(object? sender, RoutedEventArgs e)
    {
        await CopyTextAsync(
            (NpcConnectionsDataGrid.SelectedItem as SkyrimNpcQuestAssociation)?.SourceIdentity);
    }

    private async Task CopyTextAsync(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Clipboard is null)
        {
            return;
        }

        await Clipboard.SetTextAsync(text);
        if (Shell is { } shell)
        {
            shell.Status = $"Copied {text}.";
        }
    }

    private void LoadLayoutSettings()
    {
        var settings = _layoutSettingsStore.Load();
        _preferredExplorerWidth = settings.ExplorerWidth;
        _preferredInspectorWidth = settings.InspectorWidth;
        WorkspaceGrid.ColumnDefinitions[0].Width = new GridLength(settings.ExplorerWidth);
        WorkspaceGrid.ColumnDefinitions[4].Width = new GridLength(settings.InspectorWidth);
        ShellRoot.RowDefinitions[3].Height = new GridLength(settings.DiagnosticsHeight);
        _expandedDiagnosticsHeight = ShellRoot.RowDefinitions[3].Height;
        _layoutIsInitialized = true;
        ApplyResponsiveSidebarWidths(Bounds.Width > 0 ? Bounds.Width : Width);
    }

    private void WindowSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (!_layoutIsInitialized)
        {
            return;
        }

        if (!_sidebarWidthsAreConstrained
            && WorkspaceGrid.ColumnDefinitions[0].ActualWidth > 0
            && WorkspaceGrid.ColumnDefinitions[4].ActualWidth > 0)
        {
            _preferredExplorerWidth = WorkspaceGrid.ColumnDefinitions[0].ActualWidth;
            _preferredInspectorWidth = WorkspaceGrid.ColumnDefinitions[4].ActualWidth;
        }

        ApplyResponsiveSidebarWidths(e.NewSize.Width);
        ApplyResponsiveDiagnosticsState(e.NewSize.Height);
    }

    private void ApplyResponsiveSidebarWidths(double windowWidth)
    {
        ApplyGraphToolbarResponsiveState(windowWidth);

        const double shellHorizontalMargin = 24d;
        const double splitterWidth = 10d;
        const double minimumCenterWidth = 350d;
        const double minimumExplorerWidth = 220d;
        const double minimumInspectorWidth = 280d;
        var sidebarBudget = Math.Max(
            minimumExplorerWidth + minimumInspectorWidth,
            windowWidth
                - shellHorizontalMargin
                - splitterWidth
                - minimumCenterWidth);
        var preferredTotal = _preferredExplorerWidth + _preferredInspectorWidth;
        if (preferredTotal <= sidebarBudget)
        {
            WorkspaceGrid.ColumnDefinitions[0].Width = new GridLength(_preferredExplorerWidth);
            WorkspaceGrid.ColumnDefinitions[4].Width = new GridLength(_preferredInspectorWidth);
            _sidebarWidthsAreConstrained = false;
            return;
        }

        var availableExtra = sidebarBudget
            - minimumExplorerWidth
            - minimumInspectorWidth;
        var explorerExtra = Math.Max(
            0d,
            _preferredExplorerWidth - minimumExplorerWidth);
        var inspectorExtra = Math.Max(
            0d,
            _preferredInspectorWidth - minimumInspectorWidth);
        var preferredExtra = explorerExtra + inspectorExtra;
        var explorerShare = preferredExtra <= 0d
            ? 0.5d
            : explorerExtra / preferredExtra;
        WorkspaceGrid.ColumnDefinitions[0].Width = new GridLength(
            minimumExplorerWidth + availableExtra * explorerShare);
        WorkspaceGrid.ColumnDefinitions[4].Width = new GridLength(
            minimumInspectorWidth + availableExtra * (1d - explorerShare));
        _sidebarWidthsAreConstrained = true;
    }

    private void ApplyGraphToolbarResponsiveState(double windowWidth)
    {
        var showOptionalGraphContext = windowWidth >= 1350d;
        GraphMetricsPanel.IsVisible = showOptionalGraphContext;
        GraphZoomPresetPanel.IsVisible = showOptionalGraphContext;
        GraphScenarioText.IsVisible = showOptionalGraphContext;
        ResetZoomToolbarButton.IsVisible = showOptionalGraphContext;
        MinimapToolbarToggle.IsVisible = showOptionalGraphContext;
        AccessibilityZoomCheckBox.IsVisible = showOptionalGraphContext;
        GraphMinimapHost.Width = showOptionalGraphContext ? 174d : 0d;
        GraphMinimapHost.Height = showOptionalGraphContext ? 106d : 0d;
        GraphMinimapHost.Opacity = showOptionalGraphContext ? 1d : 0d;
        GraphMinimapHost.IsHitTestVisible = showOptionalGraphContext;
    }

    private void ApplyResponsiveDiagnosticsState(double windowHeight)
    {
        if (Shell is not { IsDiagnosticsDocked: true } shell)
        {
            return;
        }

        if (windowHeight < 760d && !_diagnosticsCollapsedForConstrainedHeight)
        {
            _diagnosticsCollapsedForConstrainedHeight = true;
            _restoreDiagnosticsAfterConstrainedHeight = shell.IsDiagnosticsExpanded;
            if (shell.IsDiagnosticsExpanded)
            {
                shell.IsDiagnosticsExpanded = false;
                ApplyDiagnosticsLayout();
            }

            return;
        }

        if (windowHeight >= 760d && _diagnosticsCollapsedForConstrainedHeight)
        {
            _diagnosticsCollapsedForConstrainedHeight = false;
            if (_restoreDiagnosticsAfterConstrainedHeight)
            {
                shell.IsDiagnosticsExpanded = true;
                ApplyDiagnosticsLayout();
            }

            _restoreDiagnosticsAfterConstrainedHeight = false;
        }
    }

    private void WindowClosing(object? sender, WindowClosingEventArgs e)
    {
        var settings = new ShellLayoutSettings(
            _sidebarWidthsAreConstrained
                ? _preferredExplorerWidth
                : WorkspaceGrid.ColumnDefinitions[0].ActualWidth,
            _sidebarWidthsAreConstrained
                ? _preferredInspectorWidth
                : WorkspaceGrid.ColumnDefinitions[4].ActualWidth,
            _expandedDiagnosticsHeight.Value);
        try
        {
            _layoutSettingsStore.Save(settings);
        }
        catch (IOException)
        {
            // Layout persistence must never prevent application shutdown.
        }
        catch (UnauthorizedAccessException)
        {
            // Layout persistence must never prevent application shutdown.
        }
    }
}
