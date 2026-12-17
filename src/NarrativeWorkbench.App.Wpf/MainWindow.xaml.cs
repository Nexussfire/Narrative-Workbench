using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Core;
using NarrativeWorkbench.PluginBench;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.App.Wpf;

public partial class MainWindow : Window
{
    private readonly IReferenceLibrary _referenceLibrary;
    private readonly ReferenceContextService _referenceContextService;
    private readonly GameReferenceProfileSettingsStore
        _referenceProfileSettingsStore = new();
    private readonly Dictionary<string, NarrativeGraphViewData>
        _narrativeGraphs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ScriptMapViewData>
        _scriptMapViews = new(StringComparer.Ordinal);
    private readonly AuthoringSessionManager _authoringSessions = new();
    private AuthoringProjectSession? _authoringProjectSession;
    private readonly NarrativeAuthoringDocumentWriter _draftWriter = new();
    private readonly NarrativeAuthoringDocumentReader _draftReader = new();
    private readonly AuthoringDraftAttachmentService _attachmentService = new();
    private readonly AuthoringDraftPathResolver _draftPathResolver = new();
    private readonly PluginBenchWorkspacePathService _pluginBenchPaths;
    private readonly PluginBenchProjectService _pluginBenchProjects;
    private readonly PluginBenchImportService _pluginBenchImport;
    private readonly SkyrimPluginImportPolicy _skyrimImportPolicy = new();
    private readonly TimedQuestHighlightState _npcQuestHighlights = new();
    private readonly ReferenceBuilderLauncher _referenceBuilderLauncher =
        new();
    private readonly CodeSourceSettingsStore _codeSourceSettingsStore = new();
    private readonly CodeSourceDirectoryScanner _codeSourceDirectoryScanner =
        new();
    private SkyrimPapyrusSourceAnalysisService _papyrusAnalysisService;
    private CodeSourceSettings _codeSourceSettings;
    private readonly PapyrusKnowledgeRuntimeService _papyrusKnowledgeRuntime;
    private Task<PapyrusKnowledgeRuntimeLoadResult>? _papyrusKnowledgeLoad;
    private IPapyrusKnowledgeRuntime? _papyrusKnowledgeSession;
    private PapyrusLibraryWindow? _papyrusLibraryWindow;
    private bool _hasSuccessfulPluginLoad;
    private readonly ISkyrimActorCandidateProvider _actorCandidateProvider =
        new SkyrimNwrefActorSearchService();
    private readonly ISkyrimActorSourceContextLoader
        _actorSourceContextLoader;
    private readonly HashSet<string> _reviewedActorSourceContexts =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly InspectorLayoutSettingsStore _inspectorLayoutSettings;
    private CancellationTokenSource? _loadCancellation;
    private CancellationTokenSource? _npcAssociationCancellation;
    private SkyrimQuestReadResult? _currentResult;
    private SkyrimQuestTopology? _currentTopology;
    private WorkspaceSearchIndex? _searchIndex;
    private IReadOnlyList<QuestExplorerItem> _questExplorerItems = [];
    private IReadOnlyList<QuestAliasInspectorViewData> _questAliasItems = [];
    private GridLength _expandedDiagnosticsHeight = new(150);
    private DiagnosticsWindow? _diagnosticsWindow;
    private IReadOnlyList<QuestReadDiagnostic> _displayedDiagnostics = [];
    private bool _isUpdatingSearch;
    private IIdentityResolver _identityResolver =
        SkyrimCanonicalIdentityResolver.Wrap(NwrefIdentityResolver.Empty);
    private IReadOnlyList<QuestReadDiagnostic> _referenceDiagnostics = [];
    private IReadOnlyList<QuestReadDiagnostic> _draftCatalogDiagnostics = [];
    private PluginReferenceContext? _currentReferenceContext;
    private AuthoringSourceFingerprint? _currentPluginFingerprint;
    private string? _currentPluginPath;
    private PluginBenchProject? _currentPluginBenchProject;
    private PluginImportEligibilityResult? _currentImportEligibility;
    private SkyrimActorSearchSelection? _selectedActorSelection;
    private readonly WorkspaceModeTransitionCoordinator _workspaceMode =
        new();
    private bool _isProgrammaticQuestSelection;
    private bool _isResolvingClose;
    private bool _isCloseConfirmed;
    private int _npcHighlightActivationVersion;
    private bool _useEnhancedGraphConnections = true;
    private bool _isNarrativeGraphMinimapVisible;
    private bool _isSourceSelectionVisible = true;

    public MainWindow()
    {
        // Connector anchors are data-bound. Nodify's render-transform drag
        // optimization moves node visuals without moving those anchors.
        Nodify.NodifyEditor.EnableDraggingContainersOptimizations = false;
        Nodify.NodifyEditor.EnableSnappingCorrection = true;
        InitializeComponent();
        _codeSourceSettings = _codeSourceSettingsStore.Load();
        ScribeWorkspacePanel.DataContext = new ScribeWorkspaceViewData(
            _codeSourceSettings);
        _papyrusAnalysisService = new SkyrimPapyrusSourceAnalysisService(
            _codeSourceSettings.PapyrusCatalogPath);
        _papyrusKnowledgeRuntime = new PapyrusKnowledgeRuntimeService(
            _codeSourceSettings.PapyrusKnowledgeLibraryPath);
        UpdateCodeSourceMenuStatus();
        _inspectorLayoutSettings = new InspectorLayoutSettingsStore();
        var layout = _inspectorLayoutSettings.Load();
        InspectorColumn.Width = new GridLength(layout.InspectorWidth);
        SelectedGraphNodeInspector.ConfirmDraftNodeDeletion =
            layout.ConfirmDraftNodeDeletion;
        _useEnhancedGraphConnections = layout.UseEnhancedGraphConnections;
        _isNarrativeGraphMinimapVisible =
            layout.ShowNarrativeGraphMinimap;
        EnhancedGraphConnectionsToggleButton.IsChecked =
            _useEnhancedGraphConnections;
        _pluginBenchPaths = new PluginBenchWorkspacePathService(
            Environment.GetEnvironmentVariable(
                "NARRATIVE_WORKBENCH_DATA_ROOT"));
        _pluginBenchProjects =
            new PluginBenchProjectService(_pluginBenchPaths);
        _pluginBenchImport = new PluginBenchImportService(
            _pluginBenchPaths,
            new MutagenSkyrimPluginMetadataReader(),
            _skyrimImportPolicy,
            projectService: _pluginBenchProjects);
        var overridePath = Environment.GetEnvironmentVariable(
            "NARRATIVE_WORKBENCH_REFLIB");
        _referenceLibrary = new ReferenceLibrary(
            new ReferenceLibraryPathResolver(overridePath));
        _referenceContextService = new ReferenceContextService(
            _referenceLibrary);
        _actorSourceContextLoader =
            new MutagenSkyrimActorSourceContextLoader(
                () => new MutagenSkyrimQuestReader(_identityResolver));
        var referenceSettings = _referenceProfileSettingsStore.Load();
        WorkspaceHeader.DataDirectory = referenceSettings.DataDirectory ?? string.Empty;
        Loaded += MainWindow_Loaded;
        _npcQuestHighlights.Changed += NpcQuestHighlights_Changed;
        QuestDataGrid.RowStyle = CreateQuestHighlightRowStyle(
            (Color)FindResource("Color.Alias"));
        RefreshWorkspaceHeaderPresentation();
        UpdateWorkspaceModeControls();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= MainWindow_Loaded;
        try
        {
            var profile = SkyrimReferenceProfile.Create(
                WorkspaceHeader.DataDirectory,
                _referenceLibrary.LibraryPath);
            _currentReferenceContext =
                await _referenceContextService.EvaluateAsync(
                    profile,
                    null,
                    profile.BaselinePlugins,
                    includeSelectedPlugin: false);
            UpdateReferenceContextStatus();
        }
        catch (Exception exception)
        {
            _currentReferenceContext = null;
            _referenceDiagnostics =
            [
                new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    "Reference library initialization failed: "
                    + exception.Message,
                    _referenceLibrary.LibraryPath),
            ];
            UpdateReferenceContextStatus();
            ShowDiagnostics();
        }
    }

    private async void WorkspaceHeader_RequestRaised(
        object? sender,
        WorkspaceHeaderRequestEventArgs e)
    {
        switch (e.Request)
        {
            case WorkspaceHeaderBrowseRequest browse:
                if (browse.Kind == WorkspaceHeaderBrowseKind.Plugin)
                    BrowsePlugin_Click(this, new RoutedEventArgs());
                else
                    BrowseDataDirectory_Click(this, new RoutedEventArgs());
                break;
            case WorkspaceHeaderModeRequest mode:
                if (mode.Mode == GraphInteractionMode.Edit)
                    await EnterEditModeAsync();
                else
                    await EnterViewModeAsync();
                break;
            case WorkspaceHeaderSearchRequest when !_isUpdatingSearch:
                ApplySearch();
                break;
            case WorkspaceHeaderSearchNavigation navigation:
                NavigateToSearchResult(navigation);
                break;
            case WorkspaceHeaderToggleRequest toggle:
                if (toggle.Kind == WorkspaceHeaderToggleKind.SourceSelection)
                    SetSourceSelectionVisibility(toggle.RequestedValue);
                else
                    SetEnhancedGraphConnections(toggle.RequestedValue);
                break;
            case WorkspaceHeaderCommandRequest command:
                await HandleWorkspaceHeaderCommandAsync(command.Command);
                break;
        }
    }

    private async Task HandleWorkspaceHeaderCommandAsync(
        WorkspaceHeaderCommand command)
    {
        var args = new RoutedEventArgs();
        switch (command)
        {
            case WorkspaceHeaderCommand.ImportPluginBench:
                ImportPluginBench_Click(this, args);
                break;
            case WorkspaceHeaderCommand.OpenPluginBenchProject:
                OpenPluginBenchProject_Click(this, args);
                break;
            case WorkspaceHeaderCommand.OpenDraft:
                OpenDraft_Click(this, args);
                break;
            case WorkspaceHeaderCommand.SaveDraft:
                SaveDraft_Click(this, args);
                break;
            case WorkspaceHeaderCommand.Load:
                Load_Click(this, args);
                break;
            case WorkspaceHeaderCommand.Cancel:
                Cancel_Click(this, args);
                break;
            case WorkspaceHeaderCommand.ReferenceLibrary:
                ReferenceLibrary_Click(this, args);
                break;
            case WorkspaceHeaderCommand.ReferenceBuilder:
                ReferenceBuilder_Click(this, args);
                break;
            case WorkspaceHeaderCommand.ActorSearch:
                ActorSearch_Click(this, args);
                break;
            case WorkspaceHeaderCommand.ClearSelectedActor:
                ClearSelectedActor_Click(this, args);
                break;
            case WorkspaceHeaderCommand.LoadActorSourceContext:
                LoadActorSourceContext_Click(this, args);
                break;
            case WorkspaceHeaderCommand.OpenProjectFolder:
                OpenProjectFolder_Click(this, args);
                break;
            case WorkspaceHeaderCommand.OpenDraftsFolder:
                OpenDraftsFolder_Click(this, args);
                break;
            case WorkspaceHeaderCommand.OpenOutputFolder:
                OpenOutputFolder_Click(this, args);
                break;
            case WorkspaceHeaderCommand.ViewProjectDetails:
                ViewProjectDetails_Click(this, args);
                break;
            case WorkspaceHeaderCommand.Diagnostics:
                ShowDiagnosticsPanel_Click(this, args);
                break;
            case WorkspaceHeaderCommand.SetPapyrusCompiler:
                SetPapyrusCompiler_Click(this, args);
                break;
            case WorkspaceHeaderCommand.SetPapyrusKnowledgeLibrary:
                SetPapyrusKnowledgeLibrary_Click(this, args);
                break;
            case WorkspaceHeaderCommand.SetPapyrusLibraries:
                SetPapyrusLibraries_Click(this, args);
                break;
            case WorkspaceHeaderCommand.ScanCodeSourceDirectory:
                ScanCodeSourceDirectory_Click(this, args);
                break;
            case WorkspaceHeaderCommand.PapyrusLibrary:
                PapyrusLibrary_Click(this, args);
                break;
            case WorkspaceHeaderCommand.ClearSearch:
                ClearSearch_Click(this, args);
                break;
        }

        await Task.CompletedTask;
    }

    private void BrowsePlugin_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            CheckFileExists = true,
            Filter = "Skyrim plugins (*.esp;*.esm;*.esl)|*.esp;*.esm;*.esl|All files (*.*)|*.*",
            Title = "Select a Skyrim plugin",
        };

        if (dialog.ShowDialog(this) == true)
        {
            WorkspaceHeader.PluginPath = dialog.FileName;
        }
    }

    private void BrowseDataDirectory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Multiselect = false,
            Title = "Select the Skyrim Data directory",
        };

        if (dialog.ShowDialog(this) == true)
        {
            WorkspaceHeader.DataDirectory = dialog.FolderName;
        }
    }

    private async void ReferenceBuilder_Click(
        object sender,
        RoutedEventArgs e)
    {
        var operation = _referenceBuilderLauncher.LaunchTracked();
        if (!operation.Result.WasStarted)
        {
            MessageBox.Show(
                this,
                operation.Result.Message,
                "NWREF Builder",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        try
        {
            await operation.Completion;
            await RefreshReferenceContextAfterBuilderAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                "NWREF Builder closed, but Workbench could not refresh the "
                    + "reference context: " + exception.Message,
                "Reference Library",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private async void ActorSearch_Click(
        object sender,
        RoutedEventArgs e)
    {
        var selection = await SelectActorAsync(this);
        if (selection is not null)
        {
            SetSelectedActor(selection);
        }
    }

    private async Task<SkyrimActorSearchSelection?> SelectActorAsync(
        Window owner)
    {
        if (_currentResult is null || _currentPluginPath is null)
        {
            return null;
        }

        Mouse.OverrideCursor = Cursors.Wait;
        SkyrimActorSearchLoadResult? result = null;
        try
        {
            result = await _actorCandidateProvider.LoadAsync(
                _referenceLibrary.LibraryPath,
                Path.GetFileName(_currentPluginPath),
                _currentResult.RequiredMasterFilenames,
                selectedPluginActorRecords:
                    _currentResult.SelectedPluginActorRecords,
                selectedPluginActorIdentities:
                    _currentResult.SelectedPluginActorIdentities);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                owner,
                exception.Message,
                "Actor Search",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
            RefreshWorkspaceHeaderPresentation();
        }

        if (result is not null)
        {
            var window = new ActorSearchWindow(
                result,
                actor => ActorReferenceContextPresenter.Describe(
                    actor,
                    _currentResult))
            {
                Owner = owner,
            };
            return window.ShowDialog() == true
                ? window.Selection
                : null;
        }

        return null;
    }

    private void SetSelectedActor(SkyrimActorSearchSelection? selection)
    {
        _selectedActorSelection = selection;
        RefreshWorkspaceHeaderPresentation();
    }

    private void ClearSelectedActor_Click(
        object sender,
        RoutedEventArgs e) => SetSelectedActor(null);

    private async void LoadActorSourceContext_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_selectedActorSelection is not { } selection
            || !CanLoadActorSourceContext(selection))
        {
            MessageBox.Show(
                this,
                "Select a resolved actor from the loaded plugin or a declared master first.",
                "Participant Source Context",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        await ReviewActorSourceContextAsync(selection, this);
    }

    private bool CanLoadActorSourceContext(
        SkyrimActorSearchSelection? selection) =>
        selection is not null
        && selection.Kind is not SkyrimActorSelectionKind.PlayerIdentity
            and not SkyrimActorSelectionKind.UnresolvedIdentity
        && _currentResult is not null
        && _currentPluginPath is not null
        && !string.IsNullOrWhiteSpace(WorkspaceHeader.DataDirectory);

    private Task<bool> ReviewActorSourceContextAsync(
        SkyrimActorSearchSelection selection,
        Window owner)
    {
        var sourcePluginName = Path.GetFileName(selection.SourcePlugin);
        if (!string.Equals(
                sourcePluginName,
                selection.SourcePlugin,
                StringComparison.Ordinal)
            || sourcePluginName.Length == 0)
        {
            throw new InvalidDataException(
                "The selected actor has an invalid source-plugin identity: "
                + selection.SourcePlugin);
        }

        var sourcePluginPath = selection.SourceScope
                == SkyrimActorSourceScope.SelectedPlugin
            ? _currentPluginPath!
            : Path.Combine(
                WorkspaceHeader.DataDirectory.Trim(),
                sourcePluginName);
        var contextWindow = new ActorSourceContextWindow(
            _actorSourceContextLoader,
            new SkyrimActorSourceContextRequest(
                selection.SelectedIdentity,
                selection.ActorBaseIdentity,
                selection.DisplayName,
                sourcePluginPath,
                WorkspaceHeader.DataDirectory.Trim()))
        {
            Owner = owner,
        };
        var accepted = contextWindow.ShowDialog() == true;
        if (accepted)
        {
            _reviewedActorSourceContexts.Add(
                ActorSourceContextKey(selection));
            SetSelectedActor(selection);
        }

        return Task.FromResult(accepted);
    }

    private static string ActorSourceContextKey(
        SkyrimActorSearchSelection selection) =>
        $"{selection.SourcePlugin}|{selection.SelectedIdentity}|"
        + (selection.ActorBaseIdentity ?? string.Empty);

    private async void ImportPluginBench_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            CheckFileExists = true,
            Filter =
                "Skyrim plugins (*.esp;*.esm;*.esl)|*.esp;*.esm;*.esl",
            InitialDirectory = File.Exists(WorkspaceHeader.PluginPath)
                ? Path.GetDirectoryName(WorkspaceHeader.PluginPath)
                : null,
            Title = "Import Plugin to PluginBench",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        await ImportPluginToPluginBenchAsync(dialog.FileName);
    }

    private async Task<bool> ImportPluginToPluginBenchAsync(
        string sourcePath,
        string? questIdentity = null)
    {
        var projectName = Path.GetFileNameWithoutExtension(sourcePath);
        if (MessageBox.Show(
                this,
                $"Create PluginBench project '{projectName}'?"
                + Environment.NewLine
                + Environment.NewLine
                + "The original plugin will remain unchanged.",
                "Import Plugin to PluginBench",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return false;
        }

        try
        {
            SetLoadingState(true);
            _loadCancellation?.Dispose();
            _loadCancellation = new CancellationTokenSource();
            var result = await _pluginBenchImport.ImportAsync(
                new PluginBenchImportRequest(
                    sourcePath,
                    projectName,
                    SkyrimPluginImportPolicy.GameFolderId),
                _loadCancellation.Token);
            await ActivatePluginBenchProjectAsync(
                result.Project,
                _loadCancellation.Token,
                questIdentity);
            MessageBox.Show(
                this,
                $"PluginBench project created."
                + Environment.NewLine
                + result.Project.ProjectDirectory
                + Environment.NewLine
                + Environment.NewLine
                + "The original plugin was not modified.",
                "PluginBench Import Complete",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                $"PluginBench import failed: {exception.Message}",
                "PluginBench Import",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
        finally
        {
            SetLoadingState(false);
        }
    }

    private async void OpenPluginBenchProject_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!await ResolveDirtySessionsAsync(
                "Open PluginBench Project",
                "Unsaved drafts must be resolved before opening another "
                + "project."))
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            CheckFileExists = true,
            FileName = "project.json",
            Filter = "PluginBench projects (project.json)|project.json",
            InitialDirectory = _pluginBenchPaths.ResolvePluginBenchRoot(
                SkyrimPluginImportPolicy.GameFolderId),
            Title = "Open PluginBench Project",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            SetLoadingState(true);
            _loadCancellation?.Dispose();
            _loadCancellation = new CancellationTokenSource();
            var project = await _pluginBenchProjects.OpenAsync(
                dialog.FileName,
                _loadCancellation.Token);
            await ActivatePluginBenchProjectAsync(
                project,
                _loadCancellation.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                $"The PluginBench project could not be opened: "
                + exception.Message,
                "Open PluginBench Project",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            SetLoadingState(false);
        }
    }

    private async Task ActivatePluginBenchProjectAsync(
        PluginBenchProject project,
        CancellationToken cancellationToken,
        string? questIdentity = null)
    {
        if (!string.Equals(
                project.Manifest.AdapterId,
                SkyrimPluginImportPolicy.AdapterId,
                StringComparison.Ordinal))
        {
            throw new PluginBenchException(
                $"This Workbench supports PluginBench adapter "
                + $"'{SkyrimPluginImportPolicy.AdapterId}', not "
                + $"'{project.Manifest.AdapterId}'.");
        }

        if (project.BaselineStatus == PluginBenchBaselineStatus.Missing)
        {
            throw new PluginBenchException(
                "The immutable Source baseline is missing.");
        }

        if (project.BaselineStatus
            != PluginBenchBaselineStatus.Valid)
        {
            var acknowledgement = MessageBox.Show(
                this,
                $"The PluginBench baseline is {project.BaselineStatus}."
                + Environment.NewLine
                + "It may be opened for inspection, but Edit Mode will "
                + "remain disabled. Continue?",
                "PluginBench Baseline Warning",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (acknowledgement != MessageBoxResult.Yes)
            {
                throw new OperationCanceledException();
            }
        }

        var dataDirectory = Path.GetDirectoryName(
                project.Manifest.OriginalPluginPath)
            ?? throw new PluginBenchException(
                "The recorded original plugin has no Data directory.");
        if (!Directory.Exists(dataDirectory))
        {
            var locateData = new OpenFolderDialog
            {
                Multiselect = false,
                Title = "Locate the Skyrim Data directory for project masters",
            };
            if (locateData.ShowDialog(this) != true)
            {
                throw new OperationCanceledException();
            }

            dataDirectory = locateData.FolderName;
        }
        await LoadPluginForDraftAsync(
            new SkyrimPluginReadRequest(
                project.BaselinePath,
                dataDirectory),
            questIdentity,
            cancellationToken);
        _currentPluginBenchProject = project;
        _currentImportEligibility = project.Manifest.ImportEligibility;
        await RefreshScribeAsync(cancellationToken);
        await RefreshDraftCatalogAsync(cancellationToken);
        UpdatePluginBenchStatus();
    }

    private void OpenProjectFolder_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenFolder(_currentPluginBenchProject?.ProjectDirectory);

    private void OpenDraftsFolder_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenFolder(_currentPluginBenchProject?.DraftsDirectory);

    private void OpenOutputFolder_Click(
        object sender,
        RoutedEventArgs e) =>
        OpenFolder(_currentPluginBenchProject?.OutputDirectory);

    private void ViewProjectDetails_Click(
        object sender,
        RoutedEventArgs e)
    {
        var project = _currentPluginBenchProject;
        if (project is null)
        {
            MessageBox.Show(
                this,
                _currentImportEligibility?.Reason
                ?? "The selected plugin is open in read-only Inspection Mode.",
                "Inspection Mode",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        MessageBox.Show(
            this,
            $"Project: {project.Manifest.ProjectDisplayName}"
            + Environment.NewLine
            + $"Project ID: {project.Manifest.ProjectId}"
            + Environment.NewLine
            + $"Adapter: {project.Manifest.AdapterId}"
            + Environment.NewLine
            + $"Baseline: {project.BaselinePath}"
            + Environment.NewLine
            + $"Baseline status: {project.BaselineStatus}"
            + Environment.NewLine
            + $"Baseline recorded SHA-256: "
            + project.Manifest.BaselineFingerprint.Sha256
            + Environment.NewLine
            + $"Baseline current SHA-256: "
            + (project.CurrentBaselineFingerprint?.Sha256
                ?? "(unavailable)")
            + Environment.NewLine
            + $"Original: {project.Manifest.OriginalPluginPath}"
            + Environment.NewLine
            + $"Original status: {project.OriginalSourceStatus}"
            + Environment.NewLine
            + $"Original recorded size/hash: "
            + $"{project.Manifest.OriginalFingerprint.FileSize} / "
            + project.Manifest.OriginalFingerprint.Sha256
            + Environment.NewLine
            + $"Original current size/hash: "
            + (project.CurrentOriginalFingerprint is { } current
                ? $"{current.FileSize} / {current.Sha256}"
                : "(unavailable)")
            + Environment.NewLine
            + $"Drafts: {project.DraftsDirectory}"
            + Environment.NewLine
            + $"Output: {project.OutputDirectory}",
            "PluginBench Project Details",
            MessageBoxButton.OK,
            project.IsAuthoringAllowed
                ? MessageBoxImage.Information
                : MessageBoxImage.Warning);
    }

    private static void OpenFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)
            || !Directory.Exists(path))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true,
        });
    }

    private void UpdatePluginBenchStatus()
    {
        RefreshWorkspaceHeaderPresentation();
        UpdateNewQuestControls();
    }

    private void RefreshWorkspaceHeaderPresentation()
    {
        var project = _currentPluginBenchProject;
        var actor = _selectedActorSelection;
        var isLoading = _workspaceMode.IsLoading;
        var hasLoaded = _currentResult is not null;
        var referenceText = _currentReferenceContext?.State switch
        {
            ReferenceContextState.Ready => "Reference Context Ready",
            ReferenceContextState.StaleCache => "Stale Reference Cache",
            ReferenceContextState.CorruptCache
                or ReferenceContextState.UnsupportedCacheVersion =>
                "Reference Error",
            ReferenceContextState.PartialContext
                or ReferenceContextState.MissingRequiredCache
                or ReferenceContextState.SourceUnavailable =>
                "Partial Reference Context",
            _ => "Reference Setup Required",
        };
        var referenceToolTip = _currentReferenceContext is null
            ? "Configure the Skyrim Data folder and reference library."
            : $"{_currentReferenceContext.State}; "
                + $"{_currentReferenceContext.UsableIdentityCount:N0} usable identities. Click for details.";
        var queryHasValue = !string.IsNullOrWhiteSpace(WorkspaceHeader.SearchQuery);
        WorkspaceHeader.CommittedMode = _workspaceMode.Mode;
        WorkspaceHeader.EnhancedGraphConnectionsEnabled =
            _useEnhancedGraphConnections;
        WorkspaceHeader.IsSourceSelectionVisible = _isSourceSelectionVisible;
        WorkspaceHeader.Presentation = new WorkspaceHeaderPresentationState(
            isLoading,
            new WorkspaceHeaderCommandAvailability(
                CanLoad: !isLoading,
                CanCancel: isLoading,
                CanEnterView: _workspaceMode.CanInteract,
                CanEnterEdit: hasLoaded && _workspaceMode.CanInteract,
                CanReferenceLibrary: !isLoading,
                CanActorSearch: !isLoading && hasLoaded,
                CanClearActor: !isLoading && actor is not null,
                CanLoadActorSourceContext: !isLoading
                    && CanLoadActorSourceContext(actor),
                CanOpenPapyrusLibrary: _hasSuccessfulPluginLoad),
            new WorkspaceHeaderActorPresentation(
                actor?.DisplayName ?? string.Empty,
                actor is null
                    ? "No actor selected. Use Actor Search to select one."
                    : $"{actor.DisplayName}{Environment.NewLine}"
                        + $"{actor.SelectedIdentity}{Environment.NewLine}"
                        + $"{actor.SourcePlugin} | {actor.Representation}",
                actor is null ? "Actor Search" : "Actor Search (Selected)",
                actor is not null
                    && _reviewedActorSourceContexts.Contains(
                        ActorSourceContextKey(actor))
                    ? "View Source Context"
                    : "Load Source Context",
                actor is not null),
            new WorkspaceHeaderPluginBenchPresentation(
                project is null
                    ? "Inspection Mode"
                    : $"{project.Manifest.ProjectDisplayName} | PluginBench",
                project is null
                    ? (_currentImportEligibility?.Reason
                        ?? "Direct-open plugins are read-only. Import an eligible plugin to PluginBench to enable authoring.")
                    : $"{project.BaselineStatus} baseline | Original "
                        + $"{project.OriginalSourceStatus} | {project.BaselinePath}"),
            new WorkspaceHeaderReferencePresentation(referenceText, referenceToolTip),
            new WorkspaceHeaderCodeSourcePresentation(
                _hasSuccessfulPluginLoad,
                _hasSuccessfulPluginLoad
                    ? "Browse the session-cached Papyrus declaration and documentation library."
                    : "Available after a plugin has loaded successfully.",
                "Current Papyrus Knowledge Library: "
                    + _papyrusKnowledgeRuntime.LibraryPath,
                _codeSourceSettings.PapyrusCatalogPath is { } catalogPath
                    ? "Current Papyrus catalog: " + catalogPath
                    : "Select the external Skyrim Papyrus API catalog used for source analysis.",
                _codeSourceSettings.PapyrusSourceDirectories.Count == 0
                    ? "Recursively inventory loose Papyrus source and retain the directory as a source lookup location."
                    : $"Configured source locations: {_codeSourceSettings.PapyrusSourceDirectories.Count}. Last scan found {_codeSourceSettings.LastPapyrusSourceCount:N0} .psc file(s).",
                _codeSourceSettings.PapyrusCompilerPath is { } compiler
                    ? "Current Scribe compiler: " + compiler
                    : "Configure an existing Creation Kit PapyrusCompiler.exe for isolated Scribe verification."),
            new WorkspaceHeaderSearchPresentation(
                queryHasValue ? Visibility.Visible : Visibility.Collapsed),
            new WorkspaceHeaderModePresentation(
                _workspaceMode.Mode == GraphInteractionMode.Edit
                    ? "Exit authoring and return to read-only View Mode"
                    : "View Mode is the active workspace state",
                _workspaceMode.Mode == GraphInteractionMode.Edit
                    ? "Edit Mode is active in the protected PluginBench workspace"
                    : "Enter Edit Mode; an eligible direct-open plugin will be imported into PluginBench after confirmation"),
            new WorkspaceHeaderSourceSelectionPresentation(
                _isSourceSelectionVisible ? "Hide Paths" : "Show Paths",
                _isSourceSelectionVisible
                    ? "Hide Plugin and Data Paths"
                    : "Show Plugin and Data Paths"),
            new WorkspaceHeaderLoadingPresentation(
                isLoading ? Visibility.Visible : Visibility.Collapsed,
                isLoading ? Visibility.Visible : Visibility.Collapsed,
                isLoading ? Visibility.Visible : Visibility.Collapsed));
    }

    private void UpdateNewQuestControls()
    {
        if (NewQuestButton is null)
        {
            return;
        }

        var gate = PluginBenchAuthoringGate.Evaluate(
            _currentPluginBenchProject,
            _currentImportEligibility);
        var availability = NewQuestEntryAvailability.Evaluate(
            gate,
            _currentPluginPath,
            _currentResult?.Quests.Count ?? 0);
        NewQuestButton.IsEnabled = availability.IsAllowed
            && _workspaceMode.Mode == GraphInteractionMode.Edit;
        NewQuestButton.ToolTip = availability.IsAllowed
            && _workspaceMode.Mode != GraphInteractionMode.Edit
                ? "Enter workspace Edit Mode to create a draft-owned quest."
                : availability.Message;
        UndoQuestCreationButton.IsEnabled =
            _authoringProjectSession?.CanUndo == true;
        RedoQuestCreationButton.IsEnabled =
            _authoringProjectSession?.CanRedo == true;
    }

    private async void OpenDraft_Click(object sender, RoutedEventArgs e)
    {
        if (!await ResolveDirtySessionsAsync(
                "Open Draft",
                "Unsaved Workbench drafts must be resolved before another "
                + "draft is opened."))
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            CheckFileExists = true,
            DefaultExt = ".nwdraft",
            Filter = "Narrative Workbench drafts (*.nwdraft)|*.nwdraft",
            Title = "Open Workbench Draft",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            SetLoadingState(true);
            var draft = await _draftReader.ReadAsync(dialog.FileName);
            PluginBenchProject? draftProject = null;
            var sourcePath = draft.SourcePluginPath;
            if (draft.PluginBenchProjectId is not null)
            {
                if (string.IsNullOrWhiteSpace(
                        draft.PluginBenchManifestPath)
                    || !File.Exists(draft.PluginBenchManifestPath))
                {
                    throw new NarrativeAuthoringDraftException(
                        "This draft belongs to a PluginBench project, but "
                        + "its project.json manifest could not be found.");
                }

                draftProject = await _pluginBenchProjects.OpenAsync(
                    draft.PluginBenchManifestPath);
                if (!string.Equals(
                        draftProject.Manifest.AdapterId,
                        SkyrimPluginImportPolicy.AdapterId,
                        StringComparison.Ordinal))
                {
                    throw new NarrativeAuthoringDraftException(
                        "The PluginBench project uses a different game "
                        + "adapter.");
                }
                sourcePath = _pluginBenchProjects.ResolveAssociatedBaseline(
                    draftProject,
                    draft.PluginBenchProjectId,
                    draft.PluginBenchBaselineRelativePath
                    ?? throw new NarrativeAuthoringDraftException(
                        "The draft has no PluginBench baseline path."));
            }
            if (string.IsNullOrWhiteSpace(sourcePath)
                || !File.Exists(sourcePath))
            {
                var locate = new OpenFileDialog
                {
                    CheckFileExists = true,
                    FileName = draft.SourcePluginFilename,
                    Filter =
                        "Skyrim plugins (*.esp;*.esm;*.esl)|*.esp;*.esm;*.esl",
                    Title = $"Locate source plugin for {draft.SourceQuestIdentity}",
                };
                if (locate.ShowDialog(this) != true)
                {
                    MessageBox.Show(
                        this,
                        "The draft was preserved but not activated."
                        + Environment.NewLine
                        + $"Stored source: {draft.SourcePluginPath ?? "(none)"}"
                        + Environment.NewLine
                        + $"Plugin: {draft.SourcePluginFilename}"
                        + Environment.NewLine
                        + $"Quest: {draft.SourceQuestIdentity}",
                        "Source Plugin Required",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                sourcePath = locate.FileName;
            }

            if (!string.Equals(
                    Path.GetFileName(sourcePath),
                    draft.SourcePluginFilename,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new NarrativeAuthoringDraftException(
                    "The selected source plugin filename does not match the "
                    + $"draft ({draft.SourcePluginFilename}).");
            }

            _loadCancellation?.Dispose();
            _loadCancellation = new CancellationTokenSource();
            var dataDirectory = Path.GetDirectoryName(
                    draftProject?.Manifest.OriginalPluginPath ?? sourcePath)
                ?? throw new NarrativeAuthoringDraftException(
                    "The source plugin has no parent Data directory.");
            await LoadPluginForDraftAsync(
                new SkyrimPluginReadRequest(sourcePath, dataDirectory),
                draft.SourceQuestIdentity,
                _loadCancellation.Token);
            if (draftProject is not null)
            {
                _currentPluginBenchProject = draftProject;
                _currentImportEligibility =
                    draftProject.Manifest.ImportEligibility;
                await RefreshScribeAsync(_loadCancellation.Token);
                await RefreshDraftCatalogAsync(_loadCancellation.Token);
                UpdatePluginBenchStatus();
            }

            if (draft.Origin == AuthoringQuestOrigin.NewQuest)
            {
                var draftSession = _authoringSessions.Attach(
                    draft,
                    dialog.FileName);
                var item = _questExplorerItems.FirstOrDefault(candidate =>
                    candidate.AuthoringQuestId == draft.AuthoringQuestId)
                    ?? QuestExplorerItem.FromDraft(draft, dialog.FileName);
                if (!_questExplorerItems.Contains(item))
                {
                    _questExplorerItems =
                    [
                        .. _questExplorerItems,
                        item,
                    ];
                    QuestDataGrid.ItemsSource = _questExplorerItems;
                }

                QuestDataGrid.SelectedItem = item;
                var draftRestoredMode = draftProject?.IsAuthoringAllowed == true
                    && draft.WorkspaceState.Mode == GraphInteractionMode.Edit
                        ? GraphInteractionMode.Edit
                        : GraphInteractionMode.View;
                RestoreCommittedAuthoringMode(
                    draftSession,
                    draftRestoredMode);
                ShowDraftQuest(item);
                WorkspaceTabControl.SelectedItem = QuestIntentTab;

                MessageBox.Show(
                    this,
                    "Draft-owned quest opened from its PluginBench project."
                    + Environment.NewLine
                    + "It has no Bethesda source record.",
                    "Draft Opened",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (_currentResult is null
                || SelectedSourceQuest is not { } selectedQuest
                || selectedQuest.SourceIdentifier != draft.SourceQuestIdentity
                || !CurrentNarrativeGraph?.Projection.QuestSourceIdentifier
                    .Equals(
                        draft.SourceQuestIdentity,
                        StringComparison.Ordinal) == true)
            {
                throw new NarrativeAuthoringDraftException(
                    $"Source quest '{draft.SourceQuestIdentity}' was not found "
                    + "in the selected plugin.");
            }

            var graph = CurrentNarrativeGraph!;
            var fingerprint =
                await AuthoringSourceFingerprinter.CalculateAsync(
                    sourcePath,
                    _loadCancellation.Token);
            var attachment = _attachmentService.Evaluate(
                draft,
                SkyrimNarrativeAuthoringDocumentFactory.SourceAdapterId,
                Path.GetFileName(sourcePath),
                graph.Projection.QuestSourceIdentifier,
                fingerprint,
                graph.Projection.Nodes.Select(node =>
                    node.ProjectionIdentifier));
            if (!attachment.CanAttach)
            {
                throw new NarrativeAuthoringDraftException(
                    attachment.Message);
            }

            var openReadOnly = draftProject is null
                || !draftProject.IsAuthoringAllowed;
            if (attachment.Status
                == AuthoringDraftAttachmentStatus.SourceChanged)
            {
                var decision = MessageBox.Show(
                    this,
                    attachment.Message
                    + Environment.NewLine
                    + Environment.NewLine
                    + "Yes: Attempt attachment to this changed source"
                    + Environment.NewLine
                    + "No: Open the draft read-only"
                    + Environment.NewLine
                    + "Cancel: Leave the draft unopened",
                    "Source Plugin Changed",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning);
                if (decision == MessageBoxResult.Cancel)
                {
                    return;
                }

                openReadOnly = openReadOnly
                    || decision == MessageBoxResult.No;
            }

            _attachmentService.ApplyOrphanState(draft, attachment);
            var session = _authoringSessions.Attach(draft, dialog.FileName);
            graph.AttachAuthoringSession(session);
            graph.ViewportLocation = new Point(
                draft.WorkspaceState.ViewportLocation.X,
                draft.WorkspaceState.ViewportLocation.Y);
            graph.ViewportZoom = draft.WorkspaceState.ViewportZoom;
            graph.IsMinimapVisible = _isNarrativeGraphMinimapVisible;
            SelectedGraphNodeInspector.CommitFocusedBinding();
            graph.SelectSingleNode(
                draft.WorkspaceState.SelectedNodeId is { } id
                    ? graph.FindNode(id)
                    : null);
            var restoredMode = !openReadOnly
                && draft.WorkspaceState.Mode == GraphInteractionMode.Edit
                    ? GraphInteractionMode.Edit
                    : GraphInteractionMode.View;
            ApplyAuthoringGraphMode(graph, restoredMode);
            if (graph.AuthoringSession is { } restoredSession)
            {
                RestoreCommittedAuthoringMode(restoredSession, restoredMode);
            }
            else
            {
                _workspaceMode.SetCommittedMode(restoredMode);
            }

            MessageBox.Show(
                this,
                attachment.Message
                + Environment.NewLine
                + $"Draft: {dialog.FileName}"
                + (attachment.OrphanedNodeIds.Count > 0
                    ? Environment.NewLine
                        + $"Orphaned source links: "
                        + attachment.OrphanedNodeIds.Count
                    : string.Empty)
                + (draftProject is null
                    ? Environment.NewLine
                        + "This pre-PluginBench draft is open read-only. "
                        + "Import its source plugin to create an "
                        + "authoring-capable project."
                    : string.Empty),
                "Draft Opened",
                MessageBoxButton.OK,
                attachment.OrphanedNodeIds.Count > 0
                    ? MessageBoxImage.Warning
                    : MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                $"The draft could not be opened: {exception.Message}",
                "Open Draft",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            SetLoadingState(false);
        }
    }

    private async Task LoadPluginForDraftAsync(
        SkyrimPluginReadRequest request,
        string? questIdentity,
        CancellationToken cancellationToken)
    {
        ResetLoadedWorkspace();
        WorkspaceHeader.PluginPath = request.PluginPath;
        WorkspaceHeader.DataDirectory = request.DataDirectory;
        var metadata = await new MutagenSkyrimPluginMetadataReader().ReadAsync(
            request.PluginPath,
            cancellationToken);
        await AttachReferenceContextAsync(
            request,
            metadata,
            cancellationToken);
        var result = await new MutagenSkyrimQuestReader(_identityResolver)
            .ReadQuestsAsync(request, cancellationToken);
        _currentPluginPath = Path.GetFullPath(request.PluginPath);
        _currentResult = result;
        ShowDialogueAudit(result.DialogueAudit);
        RefreshWorkspaceHeaderPresentation();
        _referenceDiagnostics = BuildReferenceDiagnostics(
            _currentReferenceContext!);
        _searchIndex = new WorkspaceSearchIndex(result);
        SetQuestExplorerItems(result.Quests);
        var selectedItem = questIdentity is null
            ? _questExplorerItems.FirstOrDefault()
            : _questExplorerItems.FirstOrDefault(
                item => item.SourceQuest?.SourceIdentifier == questIdentity);
        if (selectedItem is null
            && questIdentity is not null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Quest '{questIdentity}' is not present in "
                + Path.GetFileName(request.PluginPath));
        }
        if (selectedItem is not null)
        {
            _isProgrammaticQuestSelection = true;
            try
            {
                QuestDataGrid.SelectedItem = selectedItem;
            }
            finally
            {
                _isProgrammaticQuestSelection = false;
            }

            if (!await LoadQuestSelectionAsync(
                    selectedItem,
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    $"Quest '{selectedItem.StableSelectionKey}' did not "
                    + "finish loading its inspection graph.");
            }
        }
        BeginNpcQuestAssociationLoad(result, cancellationToken);
        SetSourceSelectionVisibility(false);
    }

    private async void Load_Click(object sender, RoutedEventArgs e)
    {
        if (!await ResolveDirtySessionsAsync(
                "Open another plugin",
                "Unsaved Workbench drafts must be resolved before the "
                + "current workspace is replaced."))
        {
            return;
        }

        var previouslySelectedQuest =
            SelectedSourceQuest?.SourceIdentifier;
        _loadCancellation?.Dispose();
        _loadCancellation = new CancellationTokenSource();
        SetLoadingState(true);
        ResetLoadedWorkspace();

        try
        {
            var request = new SkyrimPluginReadRequest(
                WorkspaceHeader.PluginPath,
                WorkspaceHeader.DataDirectory);
            var metadata =
                await new MutagenSkyrimPluginMetadataReader().ReadAsync(
                    request.PluginPath,
                    _loadCancellation.Token);
            await AttachReferenceContextAsync(
                request,
                metadata,
                _loadCancellation.Token);
            var questReader = new MutagenSkyrimQuestReader(
                _identityResolver);
            var result = await questReader.ReadQuestsAsync(
                request,
                _loadCancellation.Token);

            _currentPluginPath = Path.GetFullPath(request.PluginPath);
            _currentImportEligibility =
                _skyrimImportPolicy.Evaluate(metadata);
            _currentPluginFingerprint = null;
            _currentResult = result;
            ShowDialogueAudit(result.DialogueAudit);
            RefreshWorkspaceHeaderPresentation();
            _referenceDiagnostics = BuildReferenceDiagnostics(
                _currentReferenceContext!);
            _searchIndex = new WorkspaceSearchIndex(result);
            SetQuestExplorerItems(result.Quests);
            if (result.Quests.Count > 0)
            {
                var selectedItem = _questExplorerItems.FirstOrDefault(
                    item => item.SourceQuest?.SourceIdentifier
                        == previouslySelectedQuest)
                    ?? _questExplorerItems[0];
                _isProgrammaticQuestSelection = true;
                try
                {
                    QuestDataGrid.SelectedItem = selectedItem;
                }
                finally
                {
                    _isProgrammaticQuestSelection = false;
                }

                if (!await LoadQuestSelectionAsync(
                        selectedItem,
                        _loadCancellation.Token))
                {
                    throw new InvalidOperationException(
                        $"Quest '{selectedItem.StableSelectionKey}' did not "
                        + "finish loading its inspection graph.");
                }
            }
            else
            {
                ShowDiagnostics();
            }
            BeginNpcQuestAssociationLoad(result, _loadCancellation.Token);
            SetSourceSelectionVisibility(false);
            UpdatePluginBenchStatus();
            var savedDataDirectory = string.IsNullOrWhiteSpace(
                    request.DataDirectory)
                || !Directory.Exists(request.DataDirectory)
                    ? null
                    : Path.GetFullPath(request.DataDirectory);
            await _referenceProfileSettingsStore.SaveAsync(
                new GameReferenceProfileSettings(
                    savedDataDirectory,
                    DateTimeOffset.UtcNow,
                    _currentReferenceContext?.State
                        == ReferenceContextState.Ready),
                _loadCancellation.Token);
            _hasSuccessfulPluginLoad = true;
            BeginPapyrusKnowledgeLoad();
            UpdateCodeSourceMenuStatus();
        }
        catch (OperationCanceledException)
        {
            SetDiagnostics(
                new[]
                {
                    new QuestReadDiagnostic(
                        QuestReadDiagnosticSeverity.Information,
                        "Plugin loading was canceled."),
                });
        }
        catch (Exception exception)
        {
            SetDiagnostics(
                new[]
                {
                    new QuestReadDiagnostic(
                        QuestReadDiagnosticSeverity.Error,
                        exception.Message,
                        WorkspaceHeader.PluginPath),
                });
        }
        finally
        {
            SetLoadingState(false);
        }
    }

    private void ResetLoadedWorkspace()
    {
        _npcHighlightActivationVersion++;
        _npcQuestHighlights.Clear();
        _npcAssociationCancellation?.Cancel();
        _npcAssociationCancellation = null;
        _currentResult?.Dispose();
        _currentResult = null;
        _currentTopology = null;
        _searchIndex = null;
        _narrativeGraphs.Clear();
        _scriptMapViews.Clear();
        _authoringSessions.Clear();
        _currentPluginFingerprint = null;
        _currentPluginPath = null;
        _currentPluginBenchProject = null;
        if (ScribeWorkspacePanel.DataContext is IDisposable scribe)
            scribe.Dispose();
        ScribeWorkspacePanel.DataContext = new ScribeWorkspaceViewData(
            _codeSourceSettings);
        _authoringProjectSession = null;
        _currentImportEligibility = null;
        _workspaceMode.ResetToView();
        _reviewedActorSourceContexts.Clear();
        SetSelectedActor(null);
        _referenceDiagnostics = [];
        _draftCatalogDiagnostics = [];
        _currentReferenceContext = null;
        _questExplorerItems = [];
        _questAliasItems = [];
        QuestDataGrid.ItemsSource = null;
        QuestAliasesDataGrid.ItemsSource = null;
        QuestAliasInspector.DataContext = null;
        QuestAliasInspector.Visibility = Visibility.Collapsed;
        DialogueAuditSummaryText.Text = string.Empty;
        DialogueAuditInfoGrid.ItemsSource = null;
        DialogueAuditSceneGrid.ItemsSource = null;
        NpcConnectionsDataGrid.ItemsSource = null;
        NpcConnectionsExpander.Header = "Plugin Persistent NPCs (0)";
        NpcConnectionsExpander.IsExpanded = false;
        InspectorPanel.DataContext = null;
        NarrativeGraphPanel.DataContext = null;
        SelectedGraphNodeInspector.DataContext = null;
        ScriptMapPanel.DataContext = null;
        ScriptMapNodeInspector.DataContext = null;
        ClearTopology();
        SetDiagnostics([]);
        _isUpdatingSearch = true;
        WorkspaceHeader.SearchQuery = string.Empty;
        _isUpdatingSearch = false;
        QuestExplorerSearchTextBox.Clear();
        WorkspaceHeader.SearchResults = [];
        UpdatePluginBenchStatus();
        UpdateReferenceContextStatus();
        UpdateWorkspaceModeControls();
    }

    private void ShowNpcQuestAssociations(SkyrimQuestReadResult result)
    {
        NpcConnectionsDataGrid.ItemsSource = result.NpcQuestAssociations;
        ApplyNpcSpeakerColorContext(result.NpcQuestAssociations);
        var unresolved = result.NpcQuestAssociations.Count(
            association => !association.IsIdentityResolved);
        NpcConnectionsExpander.Header = unresolved == 0
            ? $"Plugin Persistent NPCs ({result.NpcQuestAssociations.Count})"
            : $"Plugin Persistent NPCs ({result.NpcQuestAssociations.Count}; "
                + $"{unresolved} unresolved)";
    }

    private void ApplyNpcSpeakerColorContext(
        IEnumerable<SkyrimNpcQuestAssociation>? associations)
    {
        var values = (associations ?? []).ToArray();
        foreach (var graph in _narrativeGraphs.Values)
        {
            graph.ApplyNpcSpeakerColorContext(values);
        }

        CurrentDraftNarrativeGraph?.ApplyNpcSpeakerColorContext(values);
    }

    private void SetQuestExplorerItems(
        IEnumerable<Quest> quests,
        IEnumerable<PluginBenchDraftCatalogEntry>? drafts = null)
    {
        _questExplorerItems = QuestExplorerMerge.Merge(quests, drafts);
        ApplyQuestExplorerFilters();
    }

    private void QuestExplorerSearchTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        if (IsInitialized)
        {
            ApplyQuestExplorerFilters();
        }
    }

    private void ApplyQuestExplorerFilters(
        IReadOnlySet<string>? workspaceMatchKeys = null)
    {
        var selectedKey = (QuestDataGrid.SelectedItem
            as QuestExplorerItem)?.StableSelectionKey;
        IEnumerable<QuestExplorerItem> candidates = _questExplorerItems;
        var workspaceQuery = WorkspaceHeader.SearchQuery;
        if (!string.IsNullOrWhiteSpace(workspaceQuery))
        {
            candidates = candidates.Where(item => item.SourceQuest is { } quest
                ? workspaceMatchKeys is not null
                    ? workspaceMatchKeys.Contains(quest.SourceIdentifier)
                    : _searchIndex?.QuestMatches(quest, workspaceQuery) == true
                : item.DisplayName.Contains(
                    workspaceQuery,
                    StringComparison.OrdinalIgnoreCase));
        }

        var filtered = QuestExplorerFilter.Apply(
            candidates,
            QuestExplorerSearchTextBox.Text);
        var wasProgrammaticSelection = _isProgrammaticQuestSelection;
        _isProgrammaticQuestSelection = true;
        try
        {
            QuestDataGrid.ItemsSource = filtered;
            QuestExplorerFilterCountTextBlock.Text = filtered.Count
                == _questExplorerItems.Count
                    ? filtered.Count.ToString("N0")
                    : $"{filtered.Count:N0}/{_questExplorerItems.Count:N0}";
            if (selectedKey is not null)
            {
                QuestDataGrid.SelectedItem = filtered.FirstOrDefault(item =>
                    item.StableSelectionKey == selectedKey);
            }
        }
        finally
        {
            _isProgrammaticQuestSelection = wasProgrammaticSelection;
        }
    }

    private async Task RefreshDraftCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        if (_currentResult is null
            || _currentPluginBenchProject is not { } project)
        {
            return;
        }

        var selectedKey = (QuestDataGrid.SelectedItem
            as QuestExplorerItem)?.StableSelectionKey;
        var catalog = await new PluginBenchDraftCatalog().LoadAsync(
            project.DraftsDirectory,
            project.Manifest.ProjectId.Value,
            cancellationToken);
        if (_authoringProjectSession is null
            || !string.Equals(
                _authoringProjectSession.Catalog.PluginBenchProjectId,
                project.Manifest.ProjectId.Value,
                StringComparison.OrdinalIgnoreCase))
        {
            _authoringProjectSession = new AuthoringProjectSession(
                project.Manifest.ProjectId.Value,
                catalog.Entries.Select(entry =>
                    new AuthoringProjectCatalogEntry(
                        entry.Document,
                        entry.DraftPath)));
        }
        else
        {
            foreach (var entry in catalog.Entries)
            {
                var projectEntry = new AuthoringProjectCatalogEntry(
                    entry.Document,
                    entry.DraftPath);
                if (_authoringProjectSession.Catalog.Contains(
                        entry.Document.AuthoringQuestId))
                {
                    _authoringProjectSession.Catalog.Replace(projectEntry);
                }
                else
                {
                    _authoringProjectSession.Catalog.Add(projectEntry);
                }
            }
        }

        RefreshQuestExplorerFromProjectCatalog();
        QuestDataGrid.SelectedItem = selectedKey is null
            ? _questExplorerItems.FirstOrDefault()
            : _questExplorerItems.FirstOrDefault(item =>
                item.StableSelectionKey == selectedKey)
                ?? _questExplorerItems.FirstOrDefault();
        _draftCatalogDiagnostics = catalog.Diagnostics.Select(diagnostic =>
            new QuestReadDiagnostic(
                diagnostic.Severity >= AuthoringDiagnosticSeverity.Warning
                    ? QuestReadDiagnosticSeverity.Warning
                    : QuestReadDiagnosticSeverity.Information,
                diagnostic.Message,
                diagnostic.SourcePath)).ToArray();
        UpdateNewQuestControls();
    }

    private void RefreshQuestExplorerFromProjectCatalog()
    {
        if (_currentResult is null)
        {
            return;
        }

        var drafts = _authoringProjectSession?.Catalog.Entries.Select(entry =>
            new PluginBenchDraftCatalogEntry(
                entry.DraftPath,
                entry.Document));
        SetQuestExplorerItems(_currentResult.Quests, drafts);
    }

    private Quest? SelectedSourceQuest =>
        (QuestDataGrid.SelectedItem as QuestExplorerItem)?.SourceQuest;

    private void NpcConnectionsDataGrid_PreviewMouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        var row = ItemsControl.ContainerFromElement(
            NpcConnectionsDataGrid,
            e.OriginalSource as DependencyObject) as DataGridRow;
        if (row?.Item is not SkyrimNpcQuestAssociation association)
        {
            return;
        }

        var associations = NpcConnectionsDataGrid.Items
            .OfType<SkyrimNpcQuestAssociation>()
            .ToArray();
        var index = Array.FindIndex(
            associations,
            candidate => string.Equals(
                candidate.SourceIdentity,
                association.SourceIdentity,
                StringComparison.OrdinalIgnoreCase));
        var highlightColor = NpcQuestHighlightPalette.ColorFor(
            Math.Max(0, index),
            associations.Length);

        ResetQuestHighlightRows();
        QuestDataGrid.RowStyle = CreateQuestHighlightRowStyle(
            highlightColor);
        var questIdentifiers = association.Quests.Select(
                quest => quest.QuestSourceIdentifier)
            .ToArray();
        var activationVersion = ++_npcHighlightActivationVersion;
        _ = Dispatcher.BeginInvoke(
            DispatcherPriority.Render,
            () =>
            {
                if (activationVersion != _npcHighlightActivationVersion)
                {
                    return;
                }

                _npcQuestHighlights.Activate(questIdentifiers);
            });
    }

    private void QuestDataGrid_LoadingRow(
        object sender,
        DataGridRowEventArgs e)
    {
        e.Row.Tag = e.Row.Item is QuestExplorerItem
        { SourceQuest: { } quest }
            && _npcQuestHighlights.IsHighlighted(
                quest.SourceIdentifier);
        e.Row.InvalidateProperty(Control.BackgroundProperty);
        e.Row.InvalidateVisual();
    }

    private void NpcQuestHighlights_Changed(
        object? sender,
        EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(RefreshQuestHighlightRows);
            return;
        }

        RefreshQuestHighlightRows();
    }

    private void RefreshQuestHighlightRows()
    {
        foreach (var item in QuestDataGrid.Items)
        {
            if (QuestDataGrid.ItemContainerGenerator.ContainerFromItem(item)
                is not DataGridRow row)
            {
                continue;
            }

            row.Tag = item is QuestExplorerItem
            { SourceQuest: { } quest }
                && _npcQuestHighlights.IsHighlighted(
                    quest.SourceIdentifier);
            row.InvalidateProperty(Control.BackgroundProperty);
            row.InvalidateVisual();
        }
    }

    private void ResetQuestHighlightRows()
    {
        foreach (var item in QuestDataGrid.Items)
        {
            if (QuestDataGrid.ItemContainerGenerator.ContainerFromItem(item)
                is DataGridRow row)
            {
                row.Tag = false;
                row.InvalidateProperty(Control.BackgroundProperty);
                row.InvalidateVisual();
            }
        }
    }

    private Style CreateQuestHighlightRowStyle(Color highlightColor)
    {
        var panelColor = (Color)FindResource("Color.PanelBackground");
        var selectionBrush = (Brush)FindResource("Brush.Selection");
        var style = new Style(
            typeof(DataGridRow),
            (Style)FindResource(typeof(DataGridRow)));
        style.Setters.Add(new Setter(
            Control.BackgroundProperty,
            new SolidColorBrush(panelColor)));

        var highlight = new DataTrigger
        {
            Binding = new Binding
            {
                RelativeSource = new RelativeSource(
                    RelativeSourceMode.Self),
                Path = new PropertyPath(FrameworkElement.TagProperty),
            },
            Value = true,
        };
        var storyboard = new Storyboard();
        var animation = new ColorAnimation(
            highlightColor,
            panelColor,
            new Duration(TimedQuestHighlightState.DefaultDuration));
        Storyboard.SetTargetProperty(
            animation,
            new PropertyPath(
                "(Panel.Background).(SolidColorBrush.Color)"));
        storyboard.Children.Add(animation);
        highlight.EnterActions.Add(new BeginStoryboard
        {
            Storyboard = storyboard,
        });
        style.Triggers.Add(highlight);

        var selected = new Trigger
        {
            Property = DataGridRow.IsSelectedProperty,
            Value = true,
        };
        selected.Setters.Add(new Setter(
            Control.BackgroundProperty,
            selectionBrush));
        style.Triggers.Add(selected);
        return style;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _loadCancellation?.Cancel();
    }

    private void ToggleSourceSelection_Click(
        object sender,
        RoutedEventArgs e)
    {
        SetSourceSelectionVisibility(!_isSourceSelectionVisible);
    }

    private void SetSourceSelectionVisibility(bool isVisible)
    {
        _isSourceSelectionVisible = isVisible;
        RefreshWorkspaceHeaderPresentation();
    }

    private void GraphConnectionStyle_Click(
        object sender,
        RoutedEventArgs e)
    {
        var requested = sender switch
        {
            MenuItem menuItem => menuItem.IsChecked,
            ToggleButton toggleButton => toggleButton.IsChecked == true,
            _ => _useEnhancedGraphConnections,
        };
        SetEnhancedGraphConnections(requested);
    }

    private void SetEnhancedGraphConnections(bool value)
    {
        _useEnhancedGraphConnections = value;
        EnhancedGraphConnectionsToggleButton.IsChecked =
            _useEnhancedGraphConnections;
        foreach (var graph in _narrativeGraphs.Values)
        {
            graph.UseEnhancedConnections = _useEnhancedGraphConnections;
        }
        if (NarrativeGraphPanel.DataContext is NarrativeGraphViewData current)
        {
            current.UseEnhancedConnections = _useEnhancedGraphConnections;
        }
        else if (NarrativeGraphPanel.DataContext is DraftNarrativeGraphViewData draft)
        {
            draft.UseEnhancedConnections = _useEnhancedGraphConnections;
        }
        RefreshWorkspaceHeaderPresentation();
    }

    private void NarrativeGraphMinimap_Click(
        object sender,
        RoutedEventArgs e)
    {
        _isNarrativeGraphMinimapVisible = sender is ToggleButton
            { IsChecked: true };
        foreach (var graph in _narrativeGraphs.Values)
        {
            graph.IsMinimapVisible = _isNarrativeGraphMinimapVisible;
        }
        if (CurrentDraftNarrativeGraph is { } draft)
        {
            draft.IsMinimapVisible = _isNarrativeGraphMinimapVisible;
        }
    }

    private void ChoicePreview_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentNarrativeGraph is { } graph)
        {
            if (graph.IsChoicePreviewMode) graph.EndChoicePreview();
            else graph.BeginChoicePreview();
        }
        else if (CurrentDraftNarrativeGraph is { } draft)
        {
            if (draft.IsChoicePreviewMode) draft.EndChoicePreview();
            else draft.BeginChoicePreview();
        }
    }

    private void PreviewState_Click(object sender, RoutedEventArgs e)
    {
        var sourceGraph = CurrentNarrativeGraph;
        var draftGraph = CurrentDraftNarrativeGraph;
        if (sourceGraph is null && draftGraph is null)
        {
            return;
        }

        var dialog = new SkyrimPreviewStateWindow
        {
            Owner = this,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var state = dialog.ClearRequested ? null : dialog.PreviewState;
        sourceGraph?.SetPreviewState(state);
        draftGraph?.SetPreviewState(state);
    }

    private void ResetChoicePreview_Click(object sender, RoutedEventArgs e)
    {
        CurrentNarrativeGraph?.ResetChoicePreview();
        CurrentDraftNarrativeGraph?.ResetChoicePreview();
    }

    private void NarrativeGraphSurface_MenuChoiceRequested(
        object? sender,
        NarrativeGraphMenuChoiceRequestedEventArgs e)
    {
        SelectDialogueMenuChoice(e.Choice);
        e.Handled = true;
    }

    private void SelectDialogueMenuChoice(
        NarrativeGraphMenuChoiceViewData choice)
    {
        SelectedGraphNodeInspector.CommitFocusedBinding();
        if (CurrentNarrativeGraph is { } graph)
        {
            graph.SelectSingleNode(choice.Node);
            graph.PreviewChoice(choice.Node.ProjectionIdentifier);
        }
        else if (CurrentDraftNarrativeGraph is { } draft)
        {
            draft.SelectedNode = choice.Node;
            draft.PreviewChoice(choice.Node.ProjectionIdentifier);
        }
    }

    private void ShowDiagnosticsPanel_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_diagnosticsWindow is not null)
        {
            _diagnosticsWindow.Activate();
            return;
        }

        DiagnosticsPanel.Visibility = Visibility.Visible;
        DiagnosticsContentRow.Height = new GridLength(1, GridUnitType.Star);
        DiagnosticsRow.Height = _expandedDiagnosticsHeight.Value > 80
            ? _expandedDiagnosticsHeight
            : new GridLength(150);
        DiagnosticsSplitterRow.Height = new GridLength(5);
        DiagnosticsGridSplitter.Visibility = Visibility.Visible;
        ToggleDiagnosticsButton.Content = "Collapse";
        ToggleDiagnosticsButton.ToolTip = "Collapse diagnostics";
    }

    private async void QuestDataGrid_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_isProgrammaticQuestSelection
            || _currentResult is null
            || _workspaceMode.IsTransitionRunning
            || _workspaceMode.IsLoading
            || QuestDataGrid.SelectedItem is not QuestExplorerItem item)
        {
            return;
        }

        SetLoadingState(true);
        var loaded = false;
        try
        {
            loaded = await LoadQuestSelectionAsync(
                item,
                _loadCancellation?.Token ?? CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            var sourceContext = item.SourceQuest?.SourceIdentifier
                ?? item.StableSelectionKey;
            _referenceDiagnostics = _referenceDiagnostics.Append(
                new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Error,
                    "Quest inspection failed: " + exception.Message,
                    sourceContext)).ToArray();
            ShowDiagnostics();
        }
        finally
        {
            SetLoadingState(false);
        }

        if (loaded
            && _workspaceMode.Mode == GraphInteractionMode.Edit
            && !_workspaceMode.IsTransitionRunning)
        {
            await EnterEditModeAsync();
        }
    }

    private async Task<bool> LoadQuestSelectionAsync(
        QuestExplorerItem item,
        CancellationToken cancellationToken)
    {
        if (_currentResult is not { } result)
        {
            return false;
        }

        if (item.SourceQuest is not { } quest)
        {
            ShowDraftQuest(item);
            return true;
        }

        await result.LoadQuestInspectionAsync(quest, cancellationToken);
        if (!ReferenceEquals(result, _currentResult)
            || (QuestDataGrid.SelectedItem as QuestExplorerItem)
                ?.StableSelectionKey != item.StableSelectionKey)
        {
            return false;
        }
        ShowDialogueAudit(result.DialogueAudit);
        _searchIndex = new WorkspaceSearchIndex(result);

        if (!result.TryGetQuestDetails(quest, out var details)
            || !result.TryGetQuestTopology(quest, out var topology)
            || !result.TryGetNarrativeProjection(
                quest,
                out var projection))
        {
            InspectorPanel.DataContext = null;
            ClearTopology();
            NarrativeGraphPanel.DataContext = null;
            SelectedGraphNodeInspector.DataContext = null;
            ScriptMapPanel.DataContext = null;
            ScriptMapNodeInspector.DataContext = null;
            ShowDiagnostics();
            return false;
        }

        InspectorPanel.DataContext = new QuestInspectorViewData(quest, details);
        QuestIntentPanel.LoadSession(null);
        QuestProgressPanel.Load(
            null,
            result.TryGetQuestProgress(quest, out var progress)
                ? progress
                : null);
        ShowTopology(topology);
        ShowNarrativeGraph(projection, topology);
        ShowQuestAliases(topology);
        if (result.TryGetScriptMap(quest, out var scriptMap))
        {
            ShowScriptMap(scriptMap);
        }
        else
        {
            ScriptMapPanel.DataContext = null;
            ScriptMapNodeInspector.DataContext = null;
        }
        ShowDiagnostics(details, topology, projection, scriptMap, progress);
        return true;
    }

    private async void NewQuest_Click(object sender, RoutedEventArgs e)
    {
        var gate = PluginBenchAuthoringGate.Evaluate(
            _currentPluginBenchProject,
            _currentImportEligibility);
        var availability = NewQuestEntryAvailability.Evaluate(
            gate,
            _currentPluginPath,
            _currentResult?.Quests.Count ?? 0);
        if (!availability.IsAllowed
            || _currentPluginBenchProject is not { } project
            || _currentPluginPath is null
            || _workspaceMode.Mode != GraphInteractionMode.Edit)
        {
            MessageBox.Show(
                this,
                _workspaceMode.Mode != GraphInteractionMode.Edit
                    ? "Enter workspace Edit Mode before creating a new quest."
                    : availability.Message,
                "New Quest Unavailable",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        try
        {
            project = await _pluginBenchProjects.OpenAsync(
                project.ManifestPath);
            _currentPluginBenchProject = project;
            await RefreshScribeAsync();
            gate = PluginBenchAuthoringGate.Evaluate(
                project,
                project.Manifest.ImportEligibility);
            if (!gate.IsAllowed)
            {
                UpdatePluginBenchStatus();
                MessageBox.Show(
                    this,
                    gate.Message,
                    "New Quest Unavailable",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            PluginBenchAuthoringGate.RequireActiveBaseline(
                project,
                _currentPluginPath);
            NewQuestWindow? dialog = null;
            dialog = new NewQuestWindow(
                _selectedActorSelection,
                async () =>
                {
                    var selection = await SelectActorAsync(dialog!);
                    if (selection is not null)
                    {
                        SetSelectedActor(selection);
                    }

                    return selection;
                })
            {
                Owner = this,
            };
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            if (dialog.InitialParticipant is not null
                && dialog.SelectedActor is { } selectedActor
                && RequiresExternalSourceContext(selectedActor)
                && !_reviewedActorSourceContexts.Contains(
                    ActorSourceContextKey(selectedActor)))
            {
                if (!await ReviewActorSourceContextAsync(
                        selectedActor,
                        this))
                {
                    return;
                }
            }

            _currentPluginFingerprint ??=
                await AuthoringSourceFingerprinter.CalculateAsync(
                    _currentPluginPath);
            _authoringProjectSession ??= new AuthoringProjectSession(
                project.Manifest.ProjectId.Value);
            var document = _authoringProjectSession.CreateQuest(
                new AuthoringQuestCreationRequest(
                    project.Manifest.ProjectId.Value,
                    project.ManifestPath,
                    project.Manifest.BaselineRelativePath,
                    SkyrimNarrativeAuthoringDocumentFactory.SourceAdapterId,
                    Path.GetFileName(project.BaselinePath),
                    project.BaselinePath,
                    _currentPluginFingerprint,
                    dialog.AuthoringKey,
                    dialog.DisplayTitle,
                    dialog.InitialParticipant));
            var authoringSession = _authoringSessions.AttachNew(document);
            RestoreCommittedAuthoringMode(
                authoringSession,
                GraphInteractionMode.Edit);
            UpdateWorkspaceModeControls();
            RefreshQuestExplorerFromProjectCatalog();
            var item = _questExplorerItems.First(value =>
                value.AuthoringQuestId == document.AuthoringQuestId);
            QuestDataGrid.SelectedItem = item;
            QuestDataGrid.ScrollIntoView(item);
            ShowDraftQuest(item);
            WorkspaceTabControl.SelectedItem = QuestIntentTab;
            UpdateNewQuestControls();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                exception.Message,
                "New Quest",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static bool RequiresExternalSourceContext(
        SkyrimActorSearchSelection selection) =>
        selection.Kind != SkyrimActorSelectionKind.PlayerIdentity
        && selection.SourceScope == SkyrimActorSourceScope.DeclaredMaster;

    private void UndoQuestCreation_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_authoringProjectSession?.Undo() is not { } removedQuestId)
            {
                return;
            }

            _authoringSessions.Remove(removedQuestId);
            RefreshQuestExplorerFromProjectCatalog();
            QuestDataGrid.SelectedItem = _questExplorerItems.FirstOrDefault();
            UpdateNewQuestControls();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Undo New Quest",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RedoQuestCreation_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_authoringProjectSession?.Redo() is not { } document)
            {
                return;
            }

            var authoringSession = _authoringSessions.AttachNew(document);
            RestoreCommittedAuthoringMode(
                authoringSession,
                GraphInteractionMode.Edit);
            RefreshQuestExplorerFromProjectCatalog();
            var item = _questExplorerItems.First(value =>
                value.AuthoringQuestId == document.AuthoringQuestId);
            QuestDataGrid.SelectedItem = item;
            QuestDataGrid.ScrollIntoView(item);
            ShowDraftQuest(item);
            WorkspaceTabControl.SelectedItem = QuestIntentTab;
            UpdateNewQuestControls();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Redo New Quest",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BeginNpcQuestAssociationLoad(
        SkyrimQuestReadResult result,
        CancellationToken cancellationToken)
    {
        if (result.AreNpcQuestAssociationsLoaded)
        {
            ShowNpcQuestAssociations(result);
            return;
        }

        _npcAssociationCancellation?.Cancel();
        var linkedCancellation = CancellationTokenSource
            .CreateLinkedTokenSource(cancellationToken);
        _npcAssociationCancellation = linkedCancellation;
        NpcConnectionsExpander.Header =
            "Plugin Persistent NPCs (loading...)";
        _ = LoadNpcQuestAssociationsAsync(result, linkedCancellation);
    }

    private async Task LoadNpcQuestAssociationsAsync(
        SkyrimQuestReadResult result,
        CancellationTokenSource cancellation)
    {
        try
        {
            await result.LoadNpcQuestAssociationsAsync(
                cancellation.Token,
                _identityResolver);
            if (ReferenceEquals(result, _currentResult))
            {
                ShowNpcQuestAssociations(result);
                if (!_workspaceMode.IsTransitionRunning
                    && QuestDataGrid.SelectedItem
                        is QuestExplorerItem { SourceQuest: not null } item)
                {
                    // The first quest projection may have been created before
                    // the cross-quest NPC layer finished loading. Rebind the
                    // displayed source graph so its speaker evidence reflects
                    // the newly available contextual resolution.
                    _narrativeGraphs.Remove(item.SourceQuest.SourceIdentifier);
                    await LoadQuestSelectionAsync(item, cancellation.Token);
                }
            }
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(result, _currentResult))
            {
                NpcConnectionsExpander.Header =
                    "Plugin Persistent NPCs (not loaded)";
            }
        }
        catch (Exception exception)
        {
            if (ReferenceEquals(result, _currentResult))
            {
                _referenceDiagnostics = _referenceDiagnostics.Append(
                    new QuestReadDiagnostic(
                        QuestReadDiagnosticSeverity.Warning,
                        "Plugin-persistent NPC indexing failed: "
                            + exception.Message,
                        _currentPluginPath)).ToArray();
                NpcConnectionsExpander.Header =
                    "Plugin Persistent NPCs (unavailable)";
                ShowDiagnostics();
            }
        }
        finally
        {
            if (ReferenceEquals(_npcAssociationCancellation, cancellation))
            {
                _npcAssociationCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private void OpenQuestProgress_Click(object sender, RoutedEventArgs e) =>
        WorkspaceTabControl.SelectedItem = QuestProgressTab;

    private bool SelectQuestStage(int stageNumber)
    {
        if (CurrentNarrativeGraph is not { } graph)
        {
            return false;
        }

        var option = graph.QuestStageFocusOptions.FirstOrDefault(candidate =>
            candidate.StageNumber == stageNumber);
        if (option is null)
        {
            return false;
        }

        graph.SelectedQuestStageFocus = option;
        return true;
    }

    private void ShowDraftQuest(QuestExplorerItem item)
    {
        var document = item.DraftDocument;
        if (document is null)
        {
            return;
        }

        IAuthoringSession? session = null;
        if (!_authoringSessions.TryGet(
                document.AuthoringQuestId,
                out session)
            && item.DraftPath is { } path)
        {
            session = _authoringSessions.Attach(document, path);
        }

        InspectorPanel.DataContext = new DraftQuestInspectorViewData(
            session?.Document ?? document);
        QuestIntentPanel.LoadSession(session);
        QuestProgressPanel.Load(session, null);
        ClearTopology();
        SkyrimNarrativeConversationContext? sourceConversationContext = null;
        SkyrimNarrativeStageClusterContext? sourceStageClusterContext = null;
        if (document.SourceQuestIdentity is { } sourceQuestIdentity
            && _narrativeGraphs.TryGetValue(sourceQuestIdentity,
                out var sourceGraph))
        {
            sourceConversationContext = sourceGraph.ConversationContext;
            sourceStageClusterContext = sourceGraph.StageClusterContext;
        }
        var draftGraph = new DraftNarrativeGraphViewData(
            session?.Document ?? document,
            session,
            sourceConversationContext,
            sourceStageClusterContext)
        {
            UseEnhancedConnections = _useEnhancedGraphConnections,
            IsMinimapVisible = _isNarrativeGraphMinimapVisible,
        };
        draftGraph.ApplyNpcSpeakerColorContext(
            _currentResult?.NpcQuestAssociations);
        draftGraph.PropertyChanged += ActiveNarrativeGraph_PropertyChanged;
        ApplyAuthoringGraphMode(draftGraph, _workspaceMode.Mode);
        SelectedGraphNodeInspector.CommitFocusedBinding();
        NarrativeGraphPanel.DataContext = draftGraph;
        SelectedGraphNodeInspector.DataContext = draftGraph;
        ScriptMapPanel.DataContext = null;
        ScriptMapNodeInspector.DataContext = null;
        ShowQuestAliasSlots(
            session?.Document.BindingSlots ?? document.BindingSlots,
            session,
            []);
        ShowDiagnostics();
    }

    private void ShowQuestAliases(SkyrimQuestTopology topology)
    {
        var pluginFilename = Path.GetFileName(_currentPluginPath)
            ?? "Unknown.plugin";
        var questId = AuthoringQuestId.FromSource(
            SkyrimNarrativeAuthoringDocumentFactory.SourceAdapterId,
            pluginFilename,
            topology.QuestSourceIdentifier);
        var sources = SkyrimSourceAliasProjector.Project(topology, questId);
        _authoringSessions.TryGet(
            topology.QuestSourceIdentifier,
            out var session);
        var slots = session?.Document.BindingSlots.Count > 0
            ? session.Document.BindingSlots
            : SkyrimSourceAliasProjector.CreatePlans(topology, questId)
                .Select(plan => plan.BindingSlot)
                .ToArray();
        ShowQuestAliasSlots(slots, session, sources);
    }

    private void ShowQuestAliasSlots(
        IEnumerable<NarrativeBindingSlot> slots,
        IAuthoringSession? session,
        IReadOnlyList<SourceAliasProjection> sources)
    {
        _questAliasItems = slots
            .OrderBy(slot => slot.AliasName, StringComparer.OrdinalIgnoreCase)
            .Select(slot => new QuestAliasInspectorViewData(
                slot,
                session,
                sources.FirstOrDefault(source =>
                    source.Reference.NumericAliasId
                        == slot.SourceAlias?.NumericAliasId)))
            .ToArray();
        QuestAliasesDataGrid.ItemsSource = _questAliasItems;
        QuestAliasesDataGrid.SelectedItem = _questAliasItems.FirstOrDefault();
    }

    private void QuestAliasesDataGrid_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        QuestAliasInspector.DataContext =
            QuestAliasesDataGrid.SelectedItem;
        QuestAliasInspector.Visibility =
            QuestAliasesDataGrid.SelectedItem is null
                ? Visibility.Collapsed
                : Visibility.Visible;
    }

    private void AddQuestAlias_Click(object sender, RoutedEventArgs e)
    {
        var selected = QuestDataGrid.SelectedItem as QuestExplorerItem;
        IAuthoringSession? session = null;
        if (selected?.SourceQuest is { } sourceQuest)
        {
            _authoringSessions.TryGet(
                sourceQuest.SourceIdentifier,
                out session);
        }
        else if (selected?.DraftDocument is { } draft)
        {
            _authoringSessions.TryGet(draft.AuthoringQuestId, out session);
        }

        if (_currentPluginBenchProject?.IsAuthoringAllowed != true
            || session?.Mode != GraphInteractionMode.Edit)
        {
            MessageBox.Show(
                this,
                "Quest Aliases can be added only in Edit Mode within a "
                    + "valid PluginBench project.",
                "Add Quest Alias",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var suffix = 1;
        string aliasName;
        do
        {
            aliasName = $"Quest Alias {suffix++}";
        }
        while (session.Document.BindingSlots.Any(slot =>
            string.Equals(
                slot.AliasName,
                aliasName,
                StringComparison.OrdinalIgnoreCase)));

        var slot = new NarrativeBindingSlot(
            AuthoringAliasId.Create(),
            session.Document.AuthoringQuestId,
            aliasName,
            NarrativeBindingTargetKind.Actor,
            NarrativeBindingIntent.Unspecified,
            [NarrativeAliasPurpose.GeneralReference],
            NarrativeBindingOwnership.DraftOwned);
        session.AddBindingSlot(slot);
        if (selected?.SourceQuest is not null
            && _currentTopology is not null)
        {
            ShowQuestAliases(_currentTopology);
        }
        else
        {
            ShowQuestAliasSlots(
                session.Document.BindingSlots,
                session,
                []);
        }

        QuestAliasesDataGrid.SelectedItem = _questAliasItems.FirstOrDefault(
            item => item.AliasId == slot.AliasId);
    }

    private void ShowScriptMap(SkyrimScriptMap scriptMap)
    {
        if (!_scriptMapViews.TryGetValue(
                scriptMap.QuestSourceIdentifier,
                out var view))
        {
            view = new ScriptMapViewData(scriptMap);
            _scriptMapViews.Add(scriptMap.QuestSourceIdentifier, view);
        }

        view.SetKnowledgeRuntime(_papyrusKnowledgeSession);

        ScriptMapPanel.DataContext = view;
        ScriptMapNodeInspector.DataContext = view;
        if (_authoringSessions.TryGet(
                scriptMap.QuestSourceIdentifier,
                out var session)
            && session is not null)
        {
            foreach (var edit in session.Document.ScriptEdits)
            {
                view.MarkSourceState(
                    edit.ScriptName,
                    SkyrimScriptSourceState.DraftModified);
            }
        }
    }

    private void WorkspaceTabControl_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, WorkspaceTabControl))
        {
            return;
        }

        var isScriptMap = ReferenceEquals(
            WorkspaceTabControl.SelectedItem,
            ScriptMapTab);
        SelectedGraphNodeInspector.Visibility = isScriptMap
            ? Visibility.Collapsed
            : Visibility.Visible;
        ScriptMapNodeInspector.Visibility = isScriptMap
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void FitScriptMap_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentScriptMap?.Nodes.Count > 0)
        {
            ScriptMapEditor.FitToScreen();
        }
    }

    private async void ScriptMapEditor_PreviewMouseDoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        await OpenSelectedScriptSourceAsync();
        e.Handled = CurrentScriptMap?.CanOpenSource == true;
    }

    private async void OpenSelectedScriptSource_Click(
        object sender,
        RoutedEventArgs e)
    {
        await OpenSelectedScriptSourceAsync();
    }

    private async Task OpenSelectedScriptSourceAsync()
    {
        var scriptMap = CurrentScriptMap;
        var node = scriptMap?.SelectedNode?.Node;
        if (scriptMap is null
            || node?.ScriptName is not { } scriptName)
        {
            return;
        }

        var scriptIdentity = node.Kind == SkyrimScriptMapNodeKind.Script
            ? node.Identifier
            : scriptMap.Map.GetIncoming(node.Identifier)
                .FirstOrDefault(relationship =>
                    relationship.Kind
                        == SkyrimScriptMapRelationshipKind.OwnsFragment)
                ?.SourceIdentifier;
        if (string.IsNullOrWhiteSpace(scriptIdentity))
        {
            MessageBox.Show(
                this,
                "The selected fragment has no mapped owning script.",
                "Papyrus Source",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        _authoringSessions.TryGet(
            scriptMap.Map.QuestSourceIdentifier,
            out var session);
        var existingEdit = session?.Document.FindScriptEdit(scriptIdentity);
        var preferredDirectories = _codeSourceSettings.PapyrusSourceDirectories
            .Concat(_currentPluginBenchProject is null
                ? Array.Empty<string>()
                : [Path.Combine(
                    _currentPluginBenchProject.ProjectDirectory,
                    "ScriptSources")])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var resolver = new SkyrimPapyrusSourceResolver();
        SkyrimPapyrusSourceResolution resolution;
        try
        {
            resolution = await resolver.ResolveAsync(
                scriptName,
                WorkspaceHeader.DataDirectory,
                preferredDirectories);
            scriptMap.MarkSourceState(scriptName, resolution.State);
            if (resolution.State is not SkyrimScriptSourceState.SourceResolved)
            {
                var locate = MessageBox.Show(
                    this,
                    (resolution.Diagnostic
                        ?? "Papyrus source was not found.")
                    + Environment.NewLine
                    + Environment.NewLine
                    + "Locate the matching .psc source file?",
                    "Papyrus Source",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);
                if (locate == MessageBoxResult.Yes)
                {
                    var dialog = new OpenFileDialog
                    {
                        CheckFileExists = true,
                        Filter = "Papyrus source (*.psc)|*.psc",
                        FileName = scriptName + ".psc",
                        Title = $"Locate source for {scriptName}",
                    };
                    if (dialog.ShowDialog(this) == true)
                    {
                        resolution = await resolver.ReadExplicitAsync(
                            scriptName,
                            dialog.FileName);
                        scriptMap.MarkSourceState(
                            scriptName,
                            resolution.State);
                    }
                }
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                $"Could not read Papyrus source: {exception.Message}",
                "Papyrus Source",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }

        if (resolution.State != SkyrimScriptSourceState.SourceResolved
            || resolution.Content is null
            || resolution.SourcePath is null
            || resolution.Sha256 is null)
        {
            if (existingEdit is null)
            {
                MessageBox.Show(
                    this,
                    resolution.Diagnostic
                        ?? "Editable Papyrus source is unavailable.",
                    "Papyrus Source",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var draftWindow = new ScriptSourceWindow(
                scriptName,
                existingEdit.SourcePath,
                existingEdit.EditedText,
                canEdit: false,
                SkyrimPapyrusFragmentLocator.FindLine(
                    existingEdit.EditedText,
                    node.FragmentName),
                "Draft text shown read-only because the original source "
                    + "cannot be verified.",
                PapyrusAnalysisFactory(
                    scriptName,
                    existingEdit.EditedText,
                    node.FragmentName,
                    isDraftText: true))
            {
                Owner = this,
            };
            draftWindow.ShowDialog();
            if (draftWindow.Analysis is { } draftAnalysis)
            {
                scriptMap.SetSourceAnalysis(draftAnalysis);
            }
            return;
        }

        var sourceChanged = existingEdit is not null
            && !string.Equals(
                existingEdit.OriginalSha256,
                resolution.Sha256,
                StringComparison.OrdinalIgnoreCase);
        var canEdit = _workspaceMode.Mode == GraphInteractionMode.Edit
            && CurrentNarrativeGraph?.IsEditMode == true
            && session is not null
            && _currentPluginBenchProject?.BaselineStatus
                == PluginBenchBaselineStatus.Valid
            && !sourceChanged;
        var displayText = existingEdit?.EditedText ?? resolution.Content;
        var status = sourceChanged
            ? "The source hash changed after this draft edit. Editing is "
                + "disabled until the change is reconciled."
            : existingEdit is not null
                ? "PluginBench draft edit; source file unchanged"
                : canEdit
                    ? "PluginBench draft edit"
                    : "Read-only source view";
        var window = new ScriptSourceWindow(
            scriptName,
            resolution.SourcePath,
            displayText,
            canEdit,
            SkyrimPapyrusFragmentLocator.FindLine(
                displayText,
                node.FragmentName),
            status,
            PapyrusAnalysisFactory(
                scriptName,
                displayText,
                node.FragmentName,
                existingEdit is not null))
        {
            Owner = this,
        };
        var dialogResult = window.ShowDialog();
        if (window.Analysis is { } analysis)
        {
            scriptMap.SetSourceAnalysis(analysis);
        }
        if (dialogResult != true
            || !window.SaveRequested
            || session is null)
        {
            return;
        }

        session.SetScriptEdit(new AuthoringScriptEdit(
            scriptIdentity,
            scriptName,
            resolution.SourcePath,
            resolution.Sha256,
            window.SourceText,
            resolution.EncodingName ?? "utf-8",
            DateTimeOffset.UtcNow));
        scriptMap.MarkSourceState(
            scriptName,
            SkyrimScriptSourceState.DraftModified);
    }

    private Func<CancellationToken, Task<SkyrimPapyrusSourceAnalysis>>
        PapyrusAnalysisFactory(
            string scriptName,
            string sourceText,
            string? fragmentName,
            bool isDraftText)
    {
        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(sourceText)));
        return cancellationToken => _papyrusAnalysisService.AnalyzeAsync(
            scriptName,
            sourceText,
            hash,
            fragmentName,
            isDraftText,
            cancellationToken);
    }

    private async void SetPapyrusLibraries_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            CheckFileExists = true,
            Filter = "Papyrus API catalog (*.json)|*.json|All files (*.*)|*.*",
            Title = "Select Skyrim Papyrus API catalog",
            FileName = _codeSourceSettings.PapyrusCatalogPath is { } current
                ? Path.GetFileName(current)
                : "skyrim_functions.json",
            InitialDirectory = _codeSourceSettings.PapyrusCatalogPath is { } path
                ? Path.GetDirectoryName(path)
                : null,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        PapyrusCatalogLoadResult validation;
        try
        {
            validation = await new PapyrusCatalogLoader().LoadAsync(
                dialog.FileName);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                "The Papyrus catalog could not be validated: "
                    + exception.Message,
                "Code Source",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }

        if (!validation.IsAvailable)
        {
            MessageBox.Show(
                this,
                validation.Diagnostic
                    ?? "The selected file is not a supported Papyrus catalog.",
                "Code Source",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        _codeSourceSettings = new CodeSourceSettings(
            dialog.FileName,
            _codeSourceSettings.PapyrusSourceDirectories,
            _codeSourceSettings.LastScanUtc,
            _codeSourceSettings.LastPapyrusSourceCount,
            _codeSourceSettings.PapyrusKnowledgeLibraryPath,
            _codeSourceSettings.PapyrusCompilerPath,
            _codeSourceSettings.PapyrusFlagsPath,
            _codeSourceSettings.PapyrusCompilerImportDirectories,
            _codeSourceSettings.PapyrusCompilerTimeoutSeconds);
        await _codeSourceSettingsStore.SaveAsync(_codeSourceSettings);
        _papyrusAnalysisService = new SkyrimPapyrusSourceAnalysisService(
            _codeSourceSettings.PapyrusCatalogPath);
        UpdateCodeSourceMenuStatus();
        MessageBox.Show(
            this,
            $"Papyrus catalog configured.\n\n"
                + $"Scripts indexed: {validation.Catalog!.Scripts.Count:N0}\n"
                + $"Path: {validation.CatalogPath}",
            "Code Source",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private async void ScanCodeSourceDirectory_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Scan code-source directory",
            Multiselect = false,
            InitialDirectory = _codeSourceSettings.PapyrusSourceDirectories
                .LastOrDefault() ?? WorkspaceHeader.DataDirectory,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        CodeSourceDirectoryScanResult result;
        try
        {
            result = await _codeSourceDirectoryScanner.ScanAsync(
                dialog.FolderName);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                "The code-source directory could not be scanned: "
                    + exception.Message,
                "Code Source",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }

        _codeSourceSettings = new CodeSourceSettings(
            _codeSourceSettings.PapyrusCatalogPath,
            new[] { result.DirectoryPath }
                .Concat(_codeSourceSettings.PapyrusSourceDirectories)
                .ToArray(),
            DateTimeOffset.UtcNow,
            result.PapyrusSourceCount,
            _codeSourceSettings.PapyrusKnowledgeLibraryPath,
            _codeSourceSettings.PapyrusCompilerPath,
            _codeSourceSettings.PapyrusFlagsPath,
            _codeSourceSettings.PapyrusCompilerImportDirectories,
            _codeSourceSettings.PapyrusCompilerTimeoutSeconds);
        await _codeSourceSettingsStore.SaveAsync(_codeSourceSettings);
        UpdateCodeSourceMenuStatus();
        MessageBox.Show(
            this,
            $"Directory scan complete.\n\n"
                + $"Papyrus source files: {result.PapyrusSourceCount:N0}\n"
                + $"Elapsed: {result.Duration.TotalMilliseconds:N0} ms\n"
                + $"Location retained for source lookup:\n{result.DirectoryPath}",
            "Code Source",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void UpdateCodeSourceMenuStatus()
    {
        RefreshWorkspaceHeaderPresentation();
    }

    private async void SetPapyrusCompiler_Click(
        object sender,
        RoutedEventArgs e)
    {
        var compilerDialog = new OpenFileDialog
        {
            CheckFileExists = true,
            Filter = "Papyrus compiler (PapyrusCompiler.exe)|PapyrusCompiler.exe|Executable (*.exe)|*.exe",
            Title = "Select Creation Kit Papyrus Compiler",
            FileName = _codeSourceSettings.PapyrusCompilerPath is { } current
                ? Path.GetFileName(current)
                : "PapyrusCompiler.exe",
            InitialDirectory = _codeSourceSettings.PapyrusCompilerPath is { } path
                ? Path.GetDirectoryName(path)
                : null,
        };
        if (compilerDialog.ShowDialog(this) != true) return;

        string? flagsPath = _codeSourceSettings.PapyrusFlagsPath;
        if (MessageBox.Show(this,
                "Select the TESV Papyrus flags file now?",
                "Papyrus Compiler", MessageBoxButton.YesNo,
                MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            var flagsDialog = new OpenFileDialog
            {
                CheckFileExists = true,
                Filter = "Papyrus flags (*.flg)|*.flg|All files (*.*)|*.*",
                Title = "Select Papyrus Flags File",
                FileName = flagsPath is null
                    ? "TESV_Papyrus_Flags.flg" : Path.GetFileName(flagsPath),
                InitialDirectory = flagsPath is null
                    ? Path.GetDirectoryName(compilerDialog.FileName)
                    : Path.GetDirectoryName(flagsPath),
            };
            if (flagsDialog.ShowDialog(this) == true)
                flagsPath = flagsDialog.FileName;
        }

        _codeSourceSettings = new CodeSourceSettings(
            _codeSourceSettings.PapyrusCatalogPath,
            _codeSourceSettings.PapyrusSourceDirectories,
            _codeSourceSettings.LastScanUtc,
            _codeSourceSettings.LastPapyrusSourceCount,
            _codeSourceSettings.PapyrusKnowledgeLibraryPath,
            compilerDialog.FileName,
            flagsPath,
            _codeSourceSettings.PapyrusSourceDirectories,
            _codeSourceSettings.PapyrusCompilerTimeoutSeconds);
        await _codeSourceSettingsStore.SaveAsync(_codeSourceSettings);
        await RefreshScribeAsync();
        UpdateCodeSourceMenuStatus();
    }

    private async Task RefreshScribeAsync(
        CancellationToken cancellationToken = default)
    {
        PapyrusCatalog? catalog = null;
        try
        {
            var path = new PapyrusCatalogPathResolver().Resolve(
                _codeSourceSettings.PapyrusCatalogPath);
            var loaded = await new PapyrusCatalogLoader().LoadAsync(
                path, cancellationToken);
            catalog = loaded.Catalog;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException or InvalidDataException)
        {
            // Scribe remains available with parser-only diagnostics.
        }

        if (ScribeWorkspacePanel.DataContext is IDisposable previous)
            previous.Dispose();
        var viewData = new ScribeWorkspaceViewData(
            _codeSourceSettings, catalog, _papyrusKnowledgeSession);
        ScribeWorkspacePanel.DataContext = viewData;
        await viewData.AttachProjectAsync(
            _currentPluginBenchProject, cancellationToken);
    }

    private async void SetPapyrusKnowledgeLibrary_Click(
        object sender,
        RoutedEventArgs e)
    {
        var current = _codeSourceSettings.PapyrusKnowledgeLibraryPath;
        var dialog = new OpenFileDialog
        {
            CheckFileExists = true,
            Filter = "Papyrus Knowledge Library (*.json.gz)|*.json.gz|All files (*.*)|*.*",
            Title = "Select Papyrus Knowledge Library",
            FileName = current is null ? "skyrimse-papyrus-knowledge-v3.json.gz" : Path.GetFileName(current),
            InitialDirectory = current is null ? null : Path.GetDirectoryName(current),
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        _codeSourceSettings = new CodeSourceSettings(
            _codeSourceSettings.PapyrusCatalogPath,
            _codeSourceSettings.PapyrusSourceDirectories,
            _codeSourceSettings.LastScanUtc,
            _codeSourceSettings.LastPapyrusSourceCount,
            dialog.FileName,
            _codeSourceSettings.PapyrusCompilerPath,
            _codeSourceSettings.PapyrusFlagsPath,
            _codeSourceSettings.PapyrusCompilerImportDirectories,
            _codeSourceSettings.PapyrusCompilerTimeoutSeconds);
        await _codeSourceSettingsStore.SaveAsync(_codeSourceSettings);
        _papyrusKnowledgeRuntime.Configure(dialog.FileName);
        _papyrusKnowledgeSession = null;
        if (_hasSuccessfulPluginLoad)
            BeginPapyrusKnowledgeLoad();
        else
            _papyrusKnowledgeLoad = null;
        UpdateCodeSourceMenuStatus();
    }

    private void BeginPapyrusKnowledgeLoad()
    {
        var load = _papyrusKnowledgeRuntime.LoadAsync();
        _papyrusKnowledgeLoad = load;
        _ = AttachPapyrusKnowledgeAsync(load);
    }

    private async Task AttachPapyrusKnowledgeAsync(
        Task<PapyrusKnowledgeRuntimeLoadResult> load)
    {
        var result = await load;
        if (!ReferenceEquals(_papyrusKnowledgeLoad, load)) return;
        _papyrusKnowledgeSession = result.IsReady ? result.Runtime : null;
        foreach (var view in _scriptMapViews.Values)
            view.SetKnowledgeRuntime(_papyrusKnowledgeSession);
    }

    private void PapyrusLibrary_Click(object sender, RoutedEventArgs e)
    {
        if (!_hasSuccessfulPluginLoad)
        {
            return;
        }
        if (_papyrusLibraryWindow is { IsVisible: true })
        {
            _papyrusLibraryWindow.Activate();
            return;
        }

        _papyrusLibraryWindow = new PapyrusLibraryWindow(
            _papyrusKnowledgeRuntime,
            _papyrusKnowledgeLoad)
        {
            Owner = this,
        };
        _papyrusLibraryWindow.Closed += (_, _) =>
            _papyrusLibraryWindow = null;
        _papyrusLibraryWindow.Show();
    }

    private void ShowNarrativeGraph(
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology topology)
    {
        if (!_narrativeGraphs.TryGetValue(
            projection.QuestSourceIdentifier,
            out var graph))
        {
            graph = new NarrativeGraphViewData(
                projection,
                topology,
                _identityResolver,
                quest: SelectedSourceQuest,
                dialogueAudit: _currentResult?.DialogueAudit)
            {
                UseEnhancedConnections = _useEnhancedGraphConnections,
                IsMinimapVisible = _isNarrativeGraphMinimapVisible,
            };
            graph.PropertyChanged += ActiveNarrativeGraph_PropertyChanged;
            _narrativeGraphs.Add(projection.QuestSourceIdentifier, graph);
        }

        if (_authoringSessions.TryGet(
            projection.QuestSourceIdentifier,
            out var authoringSession)
            && authoringSession is not null)
        {
            graph.AttachAuthoringSession(authoringSession);
        }

        graph.ApplyNpcSpeakerColorContext(
            _currentResult?.NpcQuestAssociations);

        ApplyAuthoringGraphMode(graph, _workspaceMode.Mode);

        graph.ApplySearch(WorkspaceHeader.SearchQuery);
        graph.UseEnhancedConnections = _useEnhancedGraphConnections;
        graph.IsMinimapVisible = _isNarrativeGraphMinimapVisible;
        SelectedGraphNodeInspector.CommitFocusedBinding();
        NarrativeGraphPanel.DataContext = graph;
        SelectedGraphNodeInspector.DataContext = graph;
    }

    private void ShowTopology(SkyrimQuestTopology topology)
    {
        _currentTopology = topology;
        TopologyScopeText.Text =
            $"{topology.Completeness.RelationshipScope}{Environment.NewLine}"
            + string.Join(
                Environment.NewLine,
                topology.Completeness.Limitations.Select(
                    limitation => $"- {limitation}"));

        TopologyTree.ItemsSource = topology.Elements
            .GroupBy(element => element.Kind)
            .OrderBy(group => group.Key)
            .Select(group => new TopologyTreeNode(
                $"{VisualSemantics.ForTopologyElement(group.Key).Title} ({group.Count()})",
                null,
                group
                    .OrderBy(element => element.DisplayLabel)
                    .Select(element => new TopologyTreeNode(
                        element.DisplayLabel,
                        element,
                        []))
                    .ToArray()))
            .ToArray();
        TopologyRelationshipGrid.ItemsSource = topology.Relationships
            .Select(relationship => new TopologyRelationshipRow(
                topology.FindElement(relationship.SourceIdentifier)
                    ?.DisplayLabel
                    ?? relationship.SourceIdentifier,
                relationship.Kind,
                topology.FindElement(relationship.TargetIdentifier)
                    ?.DisplayLabel
                    ?? relationship.TargetIdentifier))
            .ToArray();
    }

    private void QuestProgressPanel_TopologyNavigationRequested(
        object? sender,
        string sourceIdentifier)
    {
        if (_currentTopology?.FindElement(sourceIdentifier) is not { } element)
        {
            return;
        }

        var incoming = _currentTopology.GetIncoming(sourceIdentifier)
            .Select(DescribeRelationship)
            .ToArray();
        var outgoing = _currentTopology.GetOutgoing(sourceIdentifier)
            .Select(DescribeRelationship)
            .ToArray();
        TopologyElementInspector.DataContext = new TopologyElementViewData(
            element,
            incoming,
            outgoing);
        TopologyElementInspector.IsExpanded = true;
        WorkspaceTabControl.SelectedItem = TopologyTab;
    }

    private void ShowDialogueAudit(SkyrimPluginDialogueAudit audit)
    {
        ArgumentNullException.ThrowIfNull(audit);
        DialogueAuditSummaryText.Text =
            $"{audit.Infos.Count:N0} selected-plugin INFO record(s) and "
            + $"{audit.Scenes.Count:N0} Scene record(s) accounted for. "
            + "Outgoing topics are preserved without inferred priority; "
            + "Scenes are read-only relationship containers.";
        DialogueAuditInfoGrid.ItemsSource = audit.Infos;
        DialogueAuditSceneGrid.ItemsSource = audit.Scenes;
        DialogueAuditInfoGrid.SelectedItem = audit.Infos.FirstOrDefault();
        DialogueAuditSceneGrid.SelectedItem = audit.Scenes.FirstOrDefault();
    }

    private void DialogueAuditInfoGrid_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (DialogueAuditInfoGrid.SelectedItem
            is SkyrimInfoInterpretation info
            && info.Diagnostics.Count > 0)
        {
            DialogueAuditInfoGrid.ScrollIntoView(info);
        }
    }

    private async void TopicInfoShowGraph_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (DialogueAuditInfoGrid.SelectedItem
                is not SkyrimInfoInterpretation info
            || !await EnsureTopicInfoQuestSelectedAsync(info))
        {
            return;
        }

        if (CurrentNarrativeGraph?.FindNodeBySourceIdentity(
                info.SourceIdentity) is not { } node)
        {
            ShowTopicInfoNavigationUnavailable(
                "This INFO is accounted for by the audit but is not part of the current quest-local narrative graph.");
            return;
        }

        SelectedGraphNodeInspector.CommitFocusedBinding();
        CurrentNarrativeGraph.SelectSingleNode(node);
        WorkspaceTabControl.SelectedItem = NarrativeGraphTab;
        CenterSelectedGraphNode();
    }

    private async void TopicInfoShowTopology_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (DialogueAuditInfoGrid.SelectedItem
                is not SkyrimInfoInterpretation info
            || !await EnsureTopicInfoQuestSelectedAsync(info))
        {
            return;
        }

        if (_currentTopology?.FindElement(info.SourceIdentity)
                is not { } element)
        {
            ShowTopicInfoNavigationUnavailable(
                "This INFO has no element in the current quest-local topology.");
            return;
        }

        ShowTopologyElement(element);
        WorkspaceTabControl.SelectedItem = TopologyTab;
    }

    private async void TopicInfoShowScriptMap_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (DialogueAuditInfoGrid.SelectedItem
                is not SkyrimInfoInterpretation info
            || !await EnsureTopicInfoQuestSelectedAsync(info))
        {
            return;
        }

        if (ScriptMapPanel.DataContext is not ScriptMapViewData scriptMap
            || scriptMap.FindOwnerBySourceIdentity(info.SourceIdentity)
                is not { } owner)
        {
            ShowTopicInfoNavigationUnavailable(
                "This INFO has no attached script or fragment represented in Script Map.");
            return;
        }

        scriptMap.SelectedNode = owner;
        WorkspaceTabControl.SelectedItem = ScriptMapTab;
    }

    private void OpenTopicInfo(SkyrimInfoInterpretation info)
    {
        DialogueAuditInfoGrid.SelectedItem = info;
        DialogueAuditInfoGrid.ScrollIntoView(info);
        WorkspaceTabControl.SelectedItem = DialogueAuditTab;
    }

    private async Task<bool> EnsureTopicInfoQuestSelectedAsync(
        SkyrimInfoInterpretation info)
    {
        if (string.IsNullOrWhiteSpace(info.QuestIdentity))
        {
            ShowTopicInfoNavigationUnavailable(
                "This INFO has no proven quest-local owner. Its source evidence remains available in Topic Info.");
            return false;
        }

        var selected = QuestDataGrid.SelectedItem as QuestExplorerItem;
        if (selected?.SourceQuest?.SourceIdentifier == info.QuestIdentity)
        {
            return true;
        }

        var item = _questExplorerItems.FirstOrDefault(candidate =>
            candidate.SourceQuest?.SourceIdentifier == info.QuestIdentity);
        if (item is null)
        {
            ShowTopicInfoNavigationUnavailable(
                "The owning quest is not available in the current Quest Explorer.");
            return false;
        }

        _isProgrammaticQuestSelection = true;
        try
        {
            QuestDataGrid.SelectedItem = item;
            QuestDataGrid.ScrollIntoView(item);
        }
        finally
        {
            _isProgrammaticQuestSelection = false;
        }

        return await LoadQuestSelectionAsync(
            item,
            _loadCancellation?.Token ?? CancellationToken.None);
    }

    private void ShowTopicInfoNavigationUnavailable(string message) =>
        MessageBox.Show(
            this,
            message,
            "Topic Info Navigation",
            MessageBoxButton.OK,
            MessageBoxImage.Information);

    private void ClearTopology()
    {
        _currentTopology = null;
        TopologyScopeText.Text = string.Empty;
        TopologyTree.ItemsSource = null;
        TopologyRelationshipGrid.ItemsSource = null;
        TopologyElementInspector.DataContext = null;
    }

    private void TopologyTree_SelectedItemChanged(
        object sender,
        RoutedPropertyChangedEventArgs<object> e)
    {
        if (_currentTopology is null
            || e.NewValue is not TopologyTreeNode { Element: { } element })
        {
            return;
        }

        ShowTopologyElement(element);
    }

    private void ShowTopologyElement(SkyrimTopologyElement element)
    {
        if (_currentTopology is null)
        {
            return;
        }

        var incoming = _currentTopology.GetIncoming(element.SourceIdentifier)
            .Select(DescribeRelationship)
            .ToArray();
        var outgoing = _currentTopology.GetOutgoing(element.SourceIdentifier)
            .Select(DescribeRelationship)
            .ToArray();
        TopologyElementInspector.DataContext = new TopologyElementViewData(
            element,
            incoming,
            outgoing);
        TopologyElementInspector.IsExpanded = true;
    }

    private string DescribeRelationship(
        SkyrimTopologyRelationship relationship)
    {
        var source = _currentTopology?.FindElement(
            relationship.SourceIdentifier)?.DisplayLabel
            ?? relationship.SourceIdentifier;
        var target = _currentTopology?.FindElement(
            relationship.TargetIdentifier)?.DisplayLabel
            ?? relationship.TargetIdentifier;
        return $"{source} {relationship.Kind} {target}";
    }

    private void ApplySearch()
    {
        var query = WorkspaceHeader.SearchQuery;
        var hasQuery = !string.IsNullOrWhiteSpace(query);

        foreach (var graph in _narrativeGraphs.Values)
        {
            graph.ApplySearch(query);
        }

        if (_currentResult is null || _searchIndex is null)
        {
            WorkspaceHeader.SearchResults = [];
            RefreshWorkspaceHeaderPresentation();
            return;
        }

        IReadOnlyList<WorkspaceSearchResult> searchResults = hasQuery
            ? _searchIndex.Search(query, int.MaxValue)
            : [];
        var workspaceMatchKeys = hasQuery
            ? searchResults
                .Select(result => result.Quest.SourceIdentifier)
                .ToHashSet(StringComparer.Ordinal)
            : null;
        ApplyQuestExplorerFilters(workspaceMatchKeys);

        _isUpdatingSearch = true;
        WorkspaceHeader.SearchResults = hasQuery
            ? searchResults.Take(100).ToArray()
            : [];
        _isUpdatingSearch = false;
        RefreshWorkspaceHeaderPresentation();
    }

    private void NavigateToSearchResult(WorkspaceHeaderSearchNavigation result)
    {
        if (!string.IsNullOrWhiteSpace(QuestExplorerSearchTextBox.Text))
            QuestExplorerSearchTextBox.Clear();

        QuestDataGrid.SelectedItem = QuestDataGrid.Items
            .Cast<QuestExplorerItem>()
            .FirstOrDefault(item =>
                item.SourceQuest?.SourceIdentifier
                    == result.QuestSourceIdentifier);
        if (QuestDataGrid.SelectedItem is { } selectedItem)
        {
            QuestDataGrid.ScrollIntoView(selectedItem);
        }

        if (result.NarrativeNodeIdentifier is { } nodeId
            && _narrativeGraphs.TryGetValue(
                result.QuestSourceIdentifier,
                out var graph))
        {
            WorkspaceTabControl.SelectedItem = NarrativeGraphTab;
            SelectedGraphNodeInspector.CommitFocusedBinding();
            graph.SelectSingleNode(graph.FindNode(nodeId));
        }
        else if (result.TopologyElementIdentifier is not null)
        {
            WorkspaceTabControl.SelectedIndex = 1;
        }
        else
        {
            WorkspaceTabControl.SelectedIndex = 0;
        }
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        _isUpdatingSearch = true;
        WorkspaceHeader.SearchQuery = string.Empty;
        WorkspaceHeader.SearchResults = [];
        _isUpdatingSearch = false;
        WorkspaceHeader.FocusSearch();
        ApplySearch();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.O
            && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OpenDraft_Click(sender, e);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.S
            && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SaveDraft_Click(sender, e);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape
            && CurrentNarrativeGraph is { } escapeGraph)
        {
            escapeGraph.CancelPlacement();
            escapeGraph.CancelPendingConnection();
            e.Handled = true;
            return;
        }

        if (Keyboard.FocusedElement is not TextBoxBase
            && Keyboard.FocusedElement is not PasswordBox
            && Keyboard.Modifiers == ModifierKeys.Control
            && e.Key is Key.D1 or Key.D2 or Key.D3
            && WorkspaceTabControl.SelectedItem == NarrativeGraphTab
            && CurrentNarrativeGraph is { } inspectorGraph)
        {
            SelectedGraphNodeInspector.CommitFocusedBinding();
            var tab = e.Key switch
            {
                Key.D1 => InspectorTabKind.Details,
                Key.D2 => InspectorTabKind.Draft,
                _ => InspectorTabKind.Source,
            };
            inspectorGraph.Inspector.SelectTab(
                tab,
                SelectedGraphNodeInspector.CurrentScrollOffset);
            e.Handled = true;
            return;
        }

        if (Keyboard.FocusedElement is not TextBoxBase
            && Keyboard.FocusedElement is not PasswordBox
            && Keyboard.FocusedElement is not ComboBox
            && WorkspaceTabControl.SelectedItem == NarrativeGraphTab
            && CurrentNarrativeGraph is { } historyGraph
            && ((e.Key == Key.Z
                    && Keyboard.Modifiers == ModifierKeys.Control)
                || (e.Key == Key.Y
                    && Keyboard.Modifiers == ModifierKeys.Control)
                || (e.Key == Key.Z
                    && Keyboard.Modifiers
                        == (ModifierKeys.Control | ModifierKeys.Shift))))
        {
            if (e.Key == Key.Z
                && Keyboard.Modifiers == ModifierKeys.Control)
            {
                historyGraph.Undo();
            }
            else
            {
                historyGraph.Redo();
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.E
            && Keyboard.Modifiers == ModifierKeys.Control
            && Keyboard.FocusedElement is not TextBoxBase
            && Keyboard.FocusedElement is not PasswordBox
            && WorkspaceTabControl.SelectedItem == NarrativeGraphTab)
        {
            _ = ToggleGraphInteractionModeAsync();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F
            && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            WorkspaceHeader.FocusSearch(selectAll: true);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete
            && Keyboard.Modifiers == ModifierKeys.None
            && WorkspaceTabControl.SelectedItem == NarrativeGraphTab
            && CurrentNarrativeGraph is
            { IsEditMode: true, CanDeleteSelectedNode: true }
            && Keyboard.FocusedElement is not TextBoxBase
            && Keyboard.FocusedElement is not PasswordBox
            && Keyboard.FocusedElement is not ComboBox)
        {
            _ = TryDeleteSelectedDraftNode();
            e.Handled = true;
            return;
        }

        if (WorkspaceTabControl.SelectedItem != NarrativeGraphTab
            || Keyboard.Modifiers != ModifierKeys.None
            || Keyboard.FocusedElement is TextBoxBase
            || Keyboard.FocusedElement is PasswordBox)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.F:
                FitGraph();
                e.Handled = true;
                break;
            case Key.Home:
                CenterSelectedGraphNode();
                e.Handled = true;
                break;
            case Key.D0:
            case Key.NumPad0:
                ResetGraphZoom();
                e.Handled = true;
                break;
        }
    }

    private NarrativeGraphViewData? CurrentNarrativeGraph =>
        NarrativeGraphPanel.DataContext as NarrativeGraphViewData;

    private DraftNarrativeGraphViewData? CurrentDraftNarrativeGraph =>
        NarrativeGraphPanel.DataContext as DraftNarrativeGraphViewData;

    private ScriptMapViewData? CurrentScriptMap =>
        ScriptMapPanel.DataContext as ScriptMapViewData;

    private IAuthoringSession? CurrentActiveAuthoringSession =>
        CurrentDraftNarrativeGraph?.AuthoringSession
        ?? CurrentNarrativeGraph?.AuthoringSession;

    private async void EnterViewMode_Click(
        object sender,
        RoutedEventArgs e)
    {
        await EnterViewModeAsync();
    }

    private async void EnterEditMode_Click(
        object sender,
        RoutedEventArgs e)
    {
        await EnterEditModeAsync();
    }

    private async Task ToggleGraphInteractionModeAsync()
    {
        if (_workspaceMode.Mode == GraphInteractionMode.Edit
            || CurrentNarrativeGraph?.IsEditMode == true
            || CurrentDraftNarrativeGraph?.IsEditMode == true)
        {
            await EnterViewModeAsync();
        }
        else
        {
            await EnterEditModeAsync();
        }
    }

    private async Task EnterEditModeAsync()
    {
        if (_currentPluginPath is null || !_workspaceMode.TryBegin())
        {
            return;
        }

        var committed = false;
        UpdateWorkspaceModeControls();
        try
        {
            var selectedQuest = QuestDataGrid.SelectedItem as QuestExplorerItem;
            var questIdentity = selectedQuest?.SourceQuest?.SourceIdentifier
                ?? CurrentNarrativeGraph?.Projection.QuestSourceIdentifier;
            if (_currentPluginBenchProject is null)
            {
                var lookup = await _pluginBenchProjects.FindForPluginAsync(
                    SkyrimPluginImportPolicy.GameFolderId,
                    _currentPluginPath);
                if (lookup.Project is { } existingProject)
                {
                    await ActivatePluginBenchProjectAsync(
                        existingProject,
                        CancellationToken.None,
                        questIdentity);
                }
            }

            var authoringGate = PluginBenchAuthoringGate.Evaluate(
                _currentPluginBenchProject,
                _currentImportEligibility);
            if (authoringGate.State
                == PluginBenchAuthoringGateState.ReferenceOnly)
            {
                MessageBox.Show(
                    this,
                    authoringGate.Message,
                    "Official Master Is Reference-Only",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (authoringGate.State
                == PluginBenchAuthoringGateState.ImportRequired)
            {
                var import = MessageBox.Show(
                    this,
                    authoringGate.Message
                    + Environment.NewLine
                    + Environment.NewLine
                    + "Import this plugin to PluginBench now?",
                    "PluginBench Required",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);
                if (import != MessageBoxResult.Yes
                    || !await ImportPluginToPluginBenchAsync(
                        _currentPluginPath,
                        questIdentity))
                {
                    return;
                }
                authoringGate = PluginBenchAuthoringGate.Evaluate(
                    _currentPluginBenchProject,
                    _currentImportEligibility);
            }

            if (!authoringGate.IsAllowed)
            {
                MessageBox.Show(
                    this,
                    authoringGate.Message,
                    "PluginBench Baseline Is Not Valid",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            var activeProject = _currentPluginBenchProject!;

            PluginBenchAuthoringGate.RequireActiveBaseline(
                activeProject,
                _currentPluginPath);
            if (CurrentDraftNarrativeGraph is { } draftGraph)
            {
                if (draftGraph.AuthoringSession is null)
                {
                    throw new InvalidOperationException(
                        "The selected draft graph has no attached authoring session.");
                }

                draftGraph.EnterEditMode();
                RequireActiveGraphMode(GraphInteractionMode.Edit);
                CommitWorkspaceEditMode();
                committed = true;
                return;
            }

            if (questIdentity is null)
            {
                // An empty PluginBench plugin has no source graph yet, but it
                // must still enter workspace Edit Mode so its first quest can
                // be created.
                CommitWorkspaceEditMode();
                committed = true;
                return;
            }

            var graph = EditModeTransitionReadiness.RequireGraph(
                questIdentity,
                QuestDataGrid.SelectedItem as QuestExplorerItem,
                CurrentNarrativeGraph);
            if (!_authoringSessions.TryGet(
                    graph.Projection.QuestSourceIdentifier,
                    out var session)
                || session is null)
            {
                Mouse.OverrideCursor = Cursors.Wait;
                _currentPluginFingerprint ??=
                    await AuthoringSourceFingerprinter.CalculateAsync(
                        _currentPluginPath);
                var positions = graph.Nodes.ToDictionary(
                    node => node.ProjectionIdentifier,
                    node => new AuthoringPoint(
                        node.Location.X,
                        node.Location.Y),
                    StringComparer.Ordinal);
                session = _authoringSessions.GetOrCreate(
                    graph.Projection.QuestSourceIdentifier,
                    () => new SkyrimNarrativeAuthoringDocumentFactory()
                        .Create(
                            graph.Projection,
                            Path.GetFileName(_currentPluginPath),
                            _currentPluginPath,
                            _currentPluginFingerprint,
                            positions,
                            pluginBenchProjectId:
                                activeProject.Manifest.ProjectId
                                    .Value,
                            pluginBenchManifestPath:
                                activeProject.ManifestPath,
                            pluginBenchBaselineRelativePath:
                                activeProject.Manifest
                                    .BaselineRelativePath,
                            topology: graph.Topology));
            }

            EditModeTransitionReadiness.RequireSession(
                graph,
                session,
                activeProject);
            graph.AttachAuthoringSession(session);
            graph.EnterEditMode();
            RequireActiveGraphMode(GraphInteractionMode.Edit);
            CommitWorkspaceEditMode();
            committed = true;
            ShowQuestAliases(graph.Topology);
        }
        catch (OperationCanceledException)
        {
            RestoreAuthoringGraphMode(_workspaceMode.PreviousMode);
            _workspaceMode.Rollback();
        }
        catch (Exception exception)
        {
            RestoreAuthoringGraphMode(_workspaceMode.PreviousMode);
            _workspaceMode.Rollback();
            MessageBox.Show(
                this,
                $"Could not enter Edit Mode: {exception.Message}",
                "Edit Mode",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            if (!committed && _workspaceMode.IsTransitionRunning)
            {
                RestoreAuthoringGraphMode(_workspaceMode.PreviousMode);
                _workspaceMode.Rollback();
            }
            Mouse.OverrideCursor = null;
            _workspaceMode.Finish();
            UpdateWorkspaceModeControls();
            UpdateNewQuestControls();
        }
    }

    private void CommitWorkspaceEditMode()
    {
        _workspaceMode.Commit(GraphInteractionMode.Edit);
        UpdateWorkspaceModeControls();
        UpdateNewQuestControls();
    }

    private async Task EnterViewModeAsync()
    {
        if (!_workspaceMode.TryBegin())
        {
            return;
        }

        var committed = false;
        UpdateWorkspaceModeControls();
        try
        {
            if (CurrentDraftNarrativeGraph is { } draftGraph)
            {
                if (draftGraph.IsEditMode && draftGraph.IsAuthoringDocumentDirty)
                {
                    var decision = MessageBox.Show(this,
                        "This Workbench draft has unsaved narrative changes.\n\n"
                        + "Yes: Save Draft and exit Edit Mode\n"
                        + "No: Keep the draft in memory and exit Edit Mode\n"
                        + "Cancel: Keep editing",
                        "Exit Edit Mode", MessageBoxButton.YesNoCancel,
                        MessageBoxImage.Question);
                    if (decision == MessageBoxResult.Cancel)
                    {
                        return;
                    }
                    if (decision == MessageBoxResult.Yes
                        && !await SaveDraft_ClickForSelectedSessionAsync())
                    {
                        return;
                    }
                }

                if (draftGraph.IsEditMode)
                {
                    draftGraph.EnterViewMode();
                }
                RequireActiveGraphMode(GraphInteractionMode.View);
                _workspaceMode.Commit(GraphInteractionMode.View);
                committed = true;
                return;
            }

            if (CurrentNarrativeGraph is { } graph)
            {
                if (graph.IsAuthoringDocumentDirty)
                {
                    var decision = MessageBox.Show(
                        this,
                        "This Workbench draft has unsaved layout changes."
                        + Environment.NewLine
                        + Environment.NewLine
                        + "Yes: Save Draft and exit Edit Mode"
                        + Environment.NewLine
                        + "No: Discard changes and exit Edit Mode"
                        + Environment.NewLine
                        + "Cancel: Keep editing",
                        "Exit Edit Mode",
                        MessageBoxButton.YesNoCancel,
                        MessageBoxImage.Question);
                    if (decision == MessageBoxResult.Cancel)
                    {
                        return;
                    }

                    if (decision == MessageBoxResult.Yes
                        && !await SaveDraftAsync(graph, choosePath: false))
                    {
                        return;
                    }

                    if (decision == MessageBoxResult.No)
                    {
                        DiscardDraft(graph, requireConfirmation: false);
                    }
                }

                if (graph.IsEditMode)
                {
                    graph.EnterViewMode();
                }
                RequireActiveGraphMode(GraphInteractionMode.View);
            }

            _workspaceMode.Commit(GraphInteractionMode.View);
            committed = true;
        }
        catch (OperationCanceledException)
        {
            RestoreAuthoringGraphMode(_workspaceMode.PreviousMode);
            _workspaceMode.Rollback();
        }
        catch (Exception exception)
        {
            RestoreAuthoringGraphMode(_workspaceMode.PreviousMode);
            _workspaceMode.Rollback();
            MessageBox.Show(
                this,
                $"Could not enter View Mode: {exception.Message}",
                "View Mode",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            if (!committed && _workspaceMode.IsTransitionRunning)
            {
                RestoreAuthoringGraphMode(_workspaceMode.PreviousMode);
                _workspaceMode.Rollback();
            }
            _workspaceMode.Finish();
            UpdateWorkspaceModeControls();
            UpdateNewQuestControls();
        }
    }

    private void RestoreAuthoringGraphMode(GraphInteractionMode mode)
    {
        if (CurrentDraftNarrativeGraph is { } draftGraph)
        {
            ApplyAuthoringGraphMode(draftGraph, mode);
            return;
        }

        if (CurrentNarrativeGraph is { } graph)
        {
            ApplyAuthoringGraphMode(graph, mode);
        }
    }

    private void RequireActiveGraphMode(GraphInteractionMode expected)
    {
        if (CurrentDraftNarrativeGraph is { } draftGraph)
        {
            if (draftGraph.InteractionMode != expected
                || (draftGraph.AuthoringSession is { } draftSession
                    && draftSession.Mode != expected)
                || (expected == GraphInteractionMode.Edit
                    && draftGraph.AuthoringSession is null))
            {
                throw new InvalidOperationException(
                    $"The active draft graph and authoring session did not finish entering {expected} Mode.");
            }

            return;
        }

        if (CurrentNarrativeGraph is { } sourceGraph)
        {
            if (sourceGraph.InteractionMode != expected
                || (sourceGraph.AuthoringSession is { } sourceSession
                    && sourceSession.Mode != expected)
                || (expected == GraphInteractionMode.Edit
                    && sourceGraph.AuthoringSession is null))
            {
                throw new InvalidOperationException(
                    $"The active source graph and authoring session did not finish entering {expected} Mode.");
            }
        }
    }

    private static void ApplyAuthoringGraphMode(
        DraftNarrativeGraphViewData graph,
        GraphInteractionMode mode)
    {
        if (mode == GraphInteractionMode.Edit)
        {
            graph.EnterEditMode();
        }
        else
        {
            graph.EnterViewMode();
        }
    }

    private static void ApplyAuthoringGraphMode(
        NarrativeGraphViewData graph,
        GraphInteractionMode mode)
    {
        if (mode == GraphInteractionMode.Edit)
        {
            graph.EnterEditMode();
        }
        else
        {
            graph.EnterViewMode();
        }
    }

    private void RestoreCommittedAuthoringMode(
        IAuthoringSession session,
        GraphInteractionMode mode)
    {
        if (mode == GraphInteractionMode.Edit)
        {
            session.EnterEditMode();
        }
        else
        {
            session.EnterViewMode();
        }

        _workspaceMode.SetCommittedMode(mode);
        UpdateWorkspaceModeControls();
        UpdateNewQuestControls();
    }

    private async void SaveDraft_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentActiveAuthoringSession is { } activeSession)
        {
            await SaveDraftSessionAsync(
                activeSession,
                CurrentNarrativeGraph,
                choosePath: true);
            return;
        }

        if (CurrentNarrativeGraph is { } graph)
        {
            await SaveDraftAsync(graph, choosePath: true);
            return;
        }

        if (QuestDataGrid.SelectedItem is QuestExplorerItem item
            && _authoringSessions.TryGet(
                item.AuthoringQuestId,
                out var session)
            && session is not null)
        {
            await SaveDraftSessionAsync(session, null, choosePath: true);
        }
    }

    private async Task<bool> SaveDraft_ClickForSelectedSessionAsync()
    {
        if (CurrentActiveAuthoringSession is { } activeSession)
        {
            return await SaveDraftSessionAsync(
                activeSession,
                CurrentNarrativeGraph,
                choosePath: false);
        }

        if (QuestDataGrid.SelectedItem is not QuestExplorerItem item
            || !_authoringSessions.TryGet(item.AuthoringQuestId, out var session)
            || session is null)
        {
            return false;
        }

        return await SaveDraftSessionAsync(session, null, choosePath: false);
    }

    private void SelectCreationTool_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string kindText }
            || !Enum.TryParse<AuthoringNodeKind>(kindText, out var kind))
        {
            return;
        }

        if (CurrentNarrativeGraph is { IsEditMode: true } graph)
        {
            graph.SelectPlacementTool(kind);
        }
        else
        {
            CurrentDraftNarrativeGraph?.SelectPlacementTool(kind);
        }
    }

    private void OpenNarrativeFlowEditor_Click(object sender, RoutedEventArgs e)
    {
        IAuthoringSession? session = CurrentActiveAuthoringSession;
        if (QuestDataGrid.SelectedItem is QuestExplorerItem item)
        {
            _authoringSessions.TryGet(item.AuthoringQuestId, out var selectedSession);
            session ??= selectedSession;
        }
        if (session is null && CurrentNarrativeGraph is { } sourceGraph)
        {
            _authoringSessions.TryGet(
                sourceGraph.Projection.QuestSourceIdentifier, out session);
        }
        if (session is null
            || session.Mode != GraphInteractionMode.Edit)
        {
            MessageBox.Show(this,
                "Enter Edit Mode on an authored quest before editing conversations.",
                "Narrative Flow", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        new NarrativeFlowEditorWindow(session) { Owner = this }.ShowDialog();
    }

    private void OpenGuidedNarrativeFlow_Click(object sender, RoutedEventArgs e)
    {
        IAuthoringSession? session = CurrentActiveAuthoringSession;
        if (QuestDataGrid.SelectedItem is QuestExplorerItem item)
        {
            _authoringSessions.TryGet(item.AuthoringQuestId, out var selectedSession);
            session ??= selectedSession;
        }
        if (session is null && CurrentNarrativeGraph is { } sourceGraph)
        {
            _authoringSessions.TryGet(
                sourceGraph.Projection.QuestSourceIdentifier, out session);
        }
        if (session is null || session.Mode != GraphInteractionMode.Edit)
        {
            MessageBox.Show(
                this,
                "Select an authored quest in a verified PluginBench project and enter Edit Mode before starting guided narrative flow.",
                "Guided Narrative Flow",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        GuidedNarrativeFlowWindow? dialog = null;
        var initialActor = _selectedActorSelection;
        if (initialActor is not null
            && RequiresExternalSourceContext(initialActor)
            && !_reviewedActorSourceContexts.Contains(
                ActorSourceContextKey(initialActor)))
        {
            initialActor = null;
        }
        dialog = new GuidedNarrativeFlowWindow(
            session,
            initialActor,
            async () =>
            {
                var selection = await SelectActorAsync(dialog!);
                if (selection is null)
                {
                    return null;
                }
                if (RequiresExternalSourceContext(selection)
                    && !_reviewedActorSourceContexts.Contains(
                        ActorSourceContextKey(selection))
                    && !await ReviewActorSourceContextAsync(selection, dialog!))
                {
                    return null;
                }

                SetSelectedActor(selection);
                return selection;
            })
        {
            Owner = this,
        };
        if (dialog.ShowDialog() == true)
        {
            WorkspaceTabControl.SelectedItem = NarrativeGraphTab;
        }
    }

    private void CancelCreationTool_Click(
        object sender,
        RoutedEventArgs e)
    {
        CurrentNarrativeGraph?.CancelPlacement();
        CurrentDraftNarrativeGraph?.CancelPlacement();
    }

    private void NarrativeGraphSurface_GraphPointerPressed(
        object? sender,
        NarrativeGraphPointerPressedEventArgs e)
    {
        SelectedGraphNodeInspector.CommitFocusedBinding();
        var sourceGraph = CurrentNarrativeGraph as object
            ?? CurrentDraftNarrativeGraph;
        if (sourceGraph is null
            || sourceGraph is NarrativeGraphViewData { IsPlacementActive: false }
            || sourceGraph is DraftNarrativeGraphViewData { IsPlacementActive: false })
        {
            EnsureActiveGraphEditMode();
            return;
        }

        if (e.IsNodeOrConnector)
        {
            EnsureActiveGraphEditMode();
            return;
        }

        EnsureActiveGraphEditMode();
        if (sourceGraph is NarrativeGraphViewData { IsEditMode: false }
            || sourceGraph is DraftNarrativeGraphViewData { IsEditMode: false })
        {
            return;
        }

        if (sourceGraph is NarrativeGraphViewData graph)
        {
            graph.PlaceNode(e.GraphLocation);
        }
        else
        {
            ((DraftNarrativeGraphViewData)sourceGraph).PlaceNode(
                e.GraphLocation);
        }
        e.Handled = true;
    }

    private void ActiveNarrativeGraph_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(NarrativeGraphViewData.SelectedNode)
            || !ReferenceEquals(sender, NarrativeGraphPanel.DataContext))
        {
            return;
        }

        EnsureActiveGraphEditMode();
    }

    private void EnsureActiveGraphEditMode()
    {
        if (_workspaceMode.Mode != GraphInteractionMode.Edit
            || _workspaceMode.IsTransitionRunning
            || _workspaceMode.IsLoading)
        {
            return;
        }

        if (CurrentDraftNarrativeGraph is { } draftGraph
            && draftGraph.AuthoringSession is { } draftSession)
        {
            if (draftSession.Mode != GraphInteractionMode.Edit)
            {
                draftSession.EnterEditMode();
            }
            draftGraph.EnterEditMode();
            if (draftGraph.IsEditMode)
            {
                UpdateWorkspaceModeControls();
            }
            return;
        }

        if (CurrentNarrativeGraph is { } graph
            && graph.AuthoringSession is { } sourceSession)
        {
            if (sourceSession.Mode != GraphInteractionMode.Edit)
            {
                sourceSession.EnterEditMode();
            }
            graph.EnterEditMode();
            UpdateWorkspaceModeControls();
        }
    }

    private void UndoDraft_Click(object sender, RoutedEventArgs e) =>
        _ = CurrentNarrativeGraph?.Undo()
            ?? CurrentDraftNarrativeGraph?.Undo();

    private void RedoDraft_Click(object sender, RoutedEventArgs e) =>
        _ = CurrentNarrativeGraph?.Redo()
            ?? CurrentDraftNarrativeGraph?.Redo();

    private void ApplyNarrativeGraphLayout_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CurrentDraftNarrativeGraph is { } draftGraph)
        {
            if (draftGraph.ApplySelectedLayout())
            {
                Dispatcher.BeginInvoke(FitGraph);
            }
            return;
        }

        if (CurrentNarrativeGraph is not { } graph)
        {
            return;
        }

        if (graph.HasManualLayoutChanges
            && MessageBox.Show(
                this,
                "Re-layout will replace the current manual node positions. "
                + "You can undo it as one graph action.",
                "Re-layout Narrative Graph",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Warning) != MessageBoxResult.OK)
        {
            return;
        }

        if (graph.ApplySelectedLayout())
        {
            Dispatcher.BeginInvoke(FitGraph);
        }
    }

    private void ValidateDraft_Click(object sender, RoutedEventArgs e)
    {
        var issues = CurrentNarrativeGraph?.ValidateDraft()
            ?? CurrentDraftNarrativeGraph?.ValidateDraft();
        if (issues is null)
        {
            return;
        }
        SetDiagnostics(issues.Select(issue =>
            new QuestReadDiagnostic(
                issue.Severity == AuthoringDiagnosticSeverity.Error
                    ? QuestReadDiagnosticSeverity.Error
                    : issue.Severity == AuthoringDiagnosticSeverity.Warning
                        ? QuestReadDiagnosticSeverity.Warning
                        : QuestReadDiagnosticSeverity.Information,
                $"[{issue.Code}] {issue.Message}",
                issue.ElementId)).ToArray());
    }

    private bool TryDeleteSelectedDraftNode()
    {
        var canDelete = CurrentNarrativeGraph?.CanDeleteSelectedNode == true
            || CurrentDraftNarrativeGraph?.CanDeleteSelectedNode == true;
        if (!canDelete)
        {
            return false;
        }

        if (SelectedGraphNodeInspector.ConfirmDraftNodeDeletion
            && MessageBox.Show(
                this,
                "Delete this draft node and its draft connections?"
                    + Environment.NewLine
                    + "The source plugin will remain unchanged."
                    + Environment.NewLine
                    + "You can undo this draft operation with Ctrl+Z.",
                "Delete Draft Node",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return false;
        }

        if (CurrentNarrativeGraph is { } graph) graph.DeleteSelectedNode();
        else CurrentDraftNarrativeGraph?.DeleteSelectedNode();
        return true;
    }

    private void NarrativeGraphInspector_ActionRequested(
        object? sender,
        NarrativeGraphInspectorActionEventArgs e)
    {
        switch (e.Kind)
        {
            case NarrativeGraphInspectorActionKind.ModifySelectedNode:
                CurrentNarrativeGraph?.ModifySelectedNode();
                break;
            case NarrativeGraphInspectorActionKind.RevertSelectedNode:
                CurrentNarrativeGraph?.RevertSelectedNode();
                break;
            case NarrativeGraphInspectorActionKind.DeleteSelectedNode:
                TryDeleteSelectedDraftNode();
                break;
            case NarrativeGraphInspectorActionKind.MoveSelectedChoiceUp:
                if (CurrentNarrativeGraph is { } sourceMoveUp)
                    sourceMoveUp.MoveSelectedChoiceUp();
                else
                    CurrentDraftNarrativeGraph?.MoveSelectedChoiceUp();
                break;
            case NarrativeGraphInspectorActionKind.MoveSelectedChoiceDown:
                if (CurrentNarrativeGraph is { } sourceMoveDown)
                    sourceMoveDown.MoveSelectedChoiceDown();
                else
                    CurrentDraftNarrativeGraph?.MoveSelectedChoiceDown();
                break;
            case NarrativeGraphInspectorActionKind.SelectDialogueMenuChoice:
                if (e.Choice is not null)
                    SelectDialogueMenuChoice(e.Choice);
                break;
            case NarrativeGraphInspectorActionKind.DeleteDraftConnection:
                if (e.ConnectionId is not null)
                    ConfirmAndDeleteDraftConnection(e.ConnectionId);
                break;
            case NarrativeGraphInspectorActionKind.OpenSelectedTopicInfo:
                if (CurrentNarrativeGraph?.SelectedTopicInfo is { } info)
                    OpenTopicInfo(info);
                break;
            case NarrativeGraphInspectorActionKind.PreferenceChanged:
                SaveUiSettings();
                break;
        }
    }

    private void ConfirmAndDeleteDraftConnection(string connectionId)
    {
        if (MessageBox.Show(
                this,
                "Delete this draft connection?"
                    + Environment.NewLine
                    + "The source plugin will remain unchanged.",
                "Delete Draft Connection",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            if (CurrentNarrativeGraph is { } graph)
                graph.DeleteDraftConnection(connectionId);
            else
                CurrentDraftNarrativeGraph?.DeleteDraftConnection(connectionId);
        }
    }

    private async Task<bool> SaveDraftAsync(
        NarrativeGraphViewData graph,
        bool choosePath)
    {
        if (!_authoringSessions.TryGet(
                graph.Projection.QuestSourceIdentifier,
                out var session)
            || session is null)
        {
            return false;
        }

        return await SaveDraftSessionAsync(session, graph, choosePath);
    }

    private async Task<bool> SaveDraftSessionAsync(
        IAuthoringSession session,
        NarrativeGraphViewData? graph,
        bool choosePath)
    {
        var path = session.DraftPath;
        if (choosePath || string.IsNullOrWhiteSpace(path))
        {
            var suggested = _draftPathResolver.SuggestPath(
                session.Document.SourcePluginFilename,
                session.Document.AuthoringKey
                    ?? session.Document.SourceQuestIdentity
                    ?? session.Document.AuthoringQuestId.Value);
            if (_currentPluginBenchProject is { } project
                && session.Document.PluginBenchProjectId
                    == project.Manifest.ProjectId.Value)
            {
                suggested = Path.Combine(
                    project.DraftsDirectory,
                    Path.GetFileName(suggested));
            }
            var dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = ".nwdraft",
                Filter =
                    "Narrative Workbench drafts (*.nwdraft)|*.nwdraft",
                FileName = Path.GetFileName(suggested),
                InitialDirectory = Path.GetDirectoryName(suggested),
                OverwritePrompt = true,
                Title = "Save Workbench Draft",
            };
            if (dialog.ShowDialog(this) != true)
            {
                return false;
            }

            path = dialog.FileName;
        }

        try
        {
            if (graph is not null)
            {
                session.Document.SetWorkspaceState(new AuthoringWorkspaceState(
                    graph.SelectedNode?.ProjectionIdentifier,
                    new AuthoringPoint(
                        graph.ViewportLocation.X,
                        graph.ViewportLocation.Y),
                    graph.ViewportZoom,
                    graph.IsMinimapVisible,
                    graph.InteractionMode));
            }
            var validation = session.Validate();
            var errorCount = validation.Count(issue =>
                issue.Severity == AuthoringDiagnosticSeverity.Error);
            if (errorCount > 0
                && MessageBox.Show(
                    this,
                    $"Validation found {errorCount} error(s). Save this "
                    + "inspection draft anyway?"
                    + Environment.NewLine
                    + "Plugin export remains disabled.",
                    "Draft Validation Errors",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return false;
            }

            Mouse.OverrideCursor = Cursors.Wait;
            var verified = await _draftWriter.WriteAsync(
                session.Document,
                path);
            session.ReplaceWithSavedDocument(verified, path);
            if (_authoringProjectSession?.Catalog.Contains(
                    verified.AuthoringQuestId) == true)
            {
                _authoringProjectSession.Catalog.Replace(
                    new AuthoringProjectCatalogEntry(verified, path));
            }
            graph?.RefreshAuthoringState();
            if (_currentPluginBenchProject is not null)
            {
                await RefreshDraftCatalogAsync();
            }
            MessageBox.Show(
                this,
                $"Workbench draft saved and verified."
                + Environment.NewLine
                + path
                + Environment.NewLine
                + Environment.NewLine
                + "The source plugin was not modified.",
                "Save Draft",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return true;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                $"The Workbench draft was not saved: {exception.Message}",
                "Save Draft",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    private void DiscardDraft_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentNarrativeGraph is { } graph)
        {
            DiscardDraft(graph, requireConfirmation: true);
        }
    }

    private bool DiscardDraft(
        NarrativeGraphViewData graph,
        bool requireConfirmation)
    {
        if (!_authoringSessions.TryGet(
                graph.Projection.QuestSourceIdentifier,
                out var session)
            || session is null
            || !session.IsDirty)
        {
            return true;
        }

        if (requireConfirmation
            && MessageBox.Show(
                this,
                "Discard unsaved Workbench draft changes and restore the "
                + "last saved or source-derived layout?",
                "Discard Draft Changes",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return false;
        }

        session.DiscardChanges();
        graph.RefreshAuthoringState();
        return true;
    }

    private void FitGraph_Click(object sender, RoutedEventArgs e)
    {
        FitGraph();
    }

    private void FitGraph()
    {
        var graph = NarrativeGraphPanel.DataContext
            as INarrativeGraphViewportRealization;
        if ((CurrentNarrativeGraph?.CanFitGraph == true
             || CurrentDraftNarrativeGraph?.CanFitGraph == true)
            && graph is not null
            && !graph.LogicalGraphBounds.IsEmpty)
        {
            NarrativeGraphSurface.FitToScreen(graph.LogicalGraphBounds);
        }
    }

    private void CenterSelectedGraphNode_Click(
        object sender,
        RoutedEventArgs e)
    {
        CenterSelectedGraphNode();
    }

    private void StageNarrativeSummary_StageFocusChanged(
        object? sender,
        QuestStageFocusChangedEventArgs e)
    {
        if (e.StageNumber is { } stageNumber)
        {
            QuestProgressPanel.SelectSourceStage(stageNumber);
        }

        if (sender is StageNarrativeSummaryView summary)
        {
            summary.ResetListScrollPositions();
        }
    }

    private void QuestStageFocus_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (sender is ComboBox
            {
                SelectedItem: QuestStageFocusOption option,
            })
        {
            QuestProgressPanel.SelectSourceStage(option.StageNumber);
        }

        NarrativeGraphStageSummary.ResetListScrollPositions();
        StageNarrativeSummary.ResetListScrollPositions();
    }

    private void StageNarrativeSummary_ItemActivated(
        object? sender,
        StageNarrativeItemActivatedEventArgs e)
    {
        if (CurrentNarrativeGraph?.NavigateToStageSummaryItem(e.Item) == true)
        {
            WorkspaceTabControl.SelectedItem = NarrativeGraphTab;
            CenterSelectedGraphNode();
        }
    }

    private void CenterSelectedGraphNode()
    {
        var node = CurrentNarrativeGraph?.SelectedNode
            ?? CurrentDraftNarrativeGraph?.SelectedNode;
        if (node is null)
        {
            return;
        }

        if (NarrativeGraphPanel.DataContext
            is INarrativeGraphViewportRealization realization)
        {
            realization.EnsureNodeRealized(node);
            NarrativeGraphSurface.UpdateEditorLayout();
        }

        NarrativeGraphSurface.BringGraphPointIntoView(
            new Point(
                node.Location.X + 115,
                node.Location.Y + (node.MinimapHeight / 2)),
            animated: false);
    }

    private void ResetGraphZoom_Click(object sender, RoutedEventArgs e)
    {
        ResetGraphZoom();
    }

    private void ResetGraphZoom()
    {
        if (CurrentNarrativeGraph is not { CanFitGraph: true }
            && CurrentDraftNarrativeGraph is not { CanFitGraph: true })
        {
            return;
        }

        if (CurrentNarrativeGraph is { } graph)
        {
            graph.ViewportZoom = 1;
        }
        else if (CurrentDraftNarrativeGraph is { } draftGraph)
        {
            draftGraph.ViewportZoom = 1;
        }
        NarrativeGraphSurface.ResetZoom();
    }

    private void FocusGraphEntries_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentNarrativeGraph is { } graph)
        {
            FocusGraphNodes(graph.EntryNodes);
        }
        else if (CurrentDraftNarrativeGraph is { } draftGraph)
        {
            FocusGraphNodes(draftGraph.EntryNodes);
        }
    }

    private void FocusGraphTerminals_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentNarrativeGraph is { } graph)
        {
            FocusGraphNodes(graph.TerminalNodes);
        }
        else if (CurrentDraftNarrativeGraph is { } draftGraph)
        {
            FocusGraphNodes(draftGraph.TerminalNodes);
        }
    }

    private void FocusGraphNodes(
        IReadOnlyList<NarrativeGraphNodeViewData> nodes)
    {
        if (nodes.Count == 0)
        {
            return;
        }

        if (nodes.Count == 1)
        {
            var node = nodes[0];
            if (NarrativeGraphPanel.DataContext
                is INarrativeGraphViewportRealization realization)
            {
                realization.EnsureNodeRealized(node);
                NarrativeGraphSurface.UpdateEditorLayout();
            }
            NarrativeGraphSurface.BringGraphPointIntoView(
                new Point(
                    node.Location.X + 115,
                    node.Location.Y + (node.MinimapHeight / 2)),
                animated: false);
            return;
        }

        var bounds = new Rect(
            nodes[0].Location,
            new Size(230, nodes[0].MinimapHeight));
        foreach (var node in nodes.Skip(1))
        {
            bounds.Union(new Rect(
                node.Location,
                new Size(230, node.MinimapHeight)));
        }

        NarrativeGraphSurface.FitToScreen(bounds);
    }

    private void GraphLegendCategory_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CurrentNarrativeGraph is { } graph
            && sender is Button
            {
                Tag: NarrativeGraphCategory category,
            })
        {
            graph.ToggleLegendFocus(category);
        }
        else if (CurrentDraftNarrativeGraph is { } draftGraph
            && sender is Button
            {
                Tag: NarrativeGraphCategory draftCategory,
            })
        {
            draftGraph.ToggleLegendFocus(draftCategory);
        }
    }

    private void ShowAllGraphCategories_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (CurrentNarrativeGraph is { } graph)
        {
            graph.ClearLegendFocus();
        }
        else
        {
            CurrentDraftNarrativeGraph?.ClearLegendFocus();
        }
    }

    private void ToggleDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
        {
            return;
        }

        if (DiagnosticsContentRow.Height.Value > 0)
        {
            _expandedDiagnosticsHeight = DiagnosticsRow.Height;
            DiagnosticsContentRow.Height = new GridLength(0);
            DiagnosticsRow.Height = GridLength.Auto;
            DiagnosticsSplitterRow.Height = new GridLength(0);
            DiagnosticsGridSplitter.Visibility = Visibility.Collapsed;
            button.Content = "Expand";
            button.ToolTip = "Expand diagnostics";
        }
        else
        {
            DiagnosticsContentRow.Height = new GridLength(1, GridUnitType.Star);
            DiagnosticsRow.Height = _expandedDiagnosticsHeight.Value > 80
                ? _expandedDiagnosticsHeight
                : new GridLength(150);
            DiagnosticsSplitterRow.Height = new GridLength(5);
            DiagnosticsGridSplitter.Visibility = Visibility.Visible;
            button.Content = "Collapse";
            button.ToolTip = "Collapse diagnostics";
        }
    }

    private void UndockDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (_diagnosticsWindow is not null)
        {
            _diagnosticsWindow.Activate();
            return;
        }

        if (DiagnosticsRow.Height.Value > 80)
        {
            _expandedDiagnosticsHeight = DiagnosticsRow.Height;
        }

        DiagnosticsPanel.Visibility = Visibility.Collapsed;
        DiagnosticsGridSplitter.Visibility = Visibility.Collapsed;
        DiagnosticsSplitterRow.Height = new GridLength(0);
        DiagnosticsRow.Height = new GridLength(0);

        var window = new DiagnosticsWindow
        {
            Owner = this,
        };
        window.SetDiagnostics(_displayedDiagnostics);
        window.DockRequested += DiagnosticsWindow_DockRequested;
        window.DiagnosticSelected += DiagnosticsWindow_DiagnosticSelected;
        window.Closed += DiagnosticsWindow_Closed;
        _diagnosticsWindow = window;
        window.Show();
    }

    private void DiagnosticsWindow_DockRequested(
        object? sender,
        EventArgs e)
    {
        _diagnosticsWindow?.Close();
    }

    private void DiagnosticsWindow_Closed(object? sender, EventArgs e)
    {
        if (sender is DiagnosticsWindow window)
        {
            window.DockRequested -= DiagnosticsWindow_DockRequested;
            window.DiagnosticSelected -= DiagnosticsWindow_DiagnosticSelected;
            window.Closed -= DiagnosticsWindow_Closed;
        }

        _diagnosticsWindow = null;
        if (_isCloseConfirmed)
        {
            return;
        }

        DiagnosticsPanel.Visibility = Visibility.Visible;
        DiagnosticsContentRow.Height = new GridLength(1, GridUnitType.Star);
        DiagnosticsRow.Height = _expandedDiagnosticsHeight.Value > 80
            ? _expandedDiagnosticsHeight
            : new GridLength(150);
        DiagnosticsSplitterRow.Height = new GridLength(5);
        DiagnosticsGridSplitter.Visibility = Visibility.Visible;
        ToggleDiagnosticsButton.Content = "Collapse";
        ToggleDiagnosticsButton.ToolTip = "Collapse diagnostics";
    }

    private void SetDiagnostics(
        IEnumerable<QuestReadDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        _displayedDiagnostics = Array.AsReadOnly(diagnostics.ToArray());
        DiagnosticsListBox.ItemsSource = _displayedDiagnostics;
        _diagnosticsWindow?.SetDiagnostics(_displayedDiagnostics);
    }

    private void DiagnosticsListBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (DiagnosticsListBox.SelectedItem is QuestReadDiagnostic diagnostic)
        {
            NavigateToDiagnostic(diagnostic);
        }
    }

    private void DiagnosticsWindow_DiagnosticSelected(
        object? sender,
        DiagnosticSelectedEventArgs e) =>
        NavigateToDiagnostic(e.Diagnostic);

    private void NavigateToDiagnostic(QuestReadDiagnostic diagnostic)
    {
        if (diagnostic.SourceContext is not { } sourceIdentifier)
        {
            return;
        }

        if (_currentResult?.DialogueAudit.TryGetInfo(
                sourceIdentifier,
                out var info) == true
            && info is not null)
        {
            DialogueAuditInfoGrid.SelectedItem = info;
            DialogueAuditInfoGrid.ScrollIntoView(info);
            WorkspaceTabControl.SelectedItem = DialogueAuditTab;
            return;
        }
        if (_currentResult?.DialogueAudit.TryGetScene(
                sourceIdentifier,
                out var scene) == true
            && scene is not null)
        {
            DialogueAuditSceneGrid.SelectedItem = scene;
            DialogueAuditSceneGrid.ScrollIntoView(scene);
            WorkspaceTabControl.SelectedItem = DialogueAuditTab;
            return;
        }
        if (CurrentNarrativeGraph is not { } graph
            || graph.FindNode(sourceIdentifier) is not { } node)
        {
            return;
        }

        SelectedGraphNodeInspector.CommitFocusedBinding();
        graph.SelectSingleNode(node);
        graph.Inspector.OpenSource(
            InspectorSourceSectionKind.Diagnostics);
    }

    private void ShowDiagnostics(
        SkyrimQuestDetails? details = null,
        SkyrimQuestTopology? topology = null,
        SkyrimNarrativeProjection? projection = null,
        SkyrimScriptMap? scriptMap = null,
        SkyrimQuestProgress? progress = null)
    {
        var diagnostics = _currentResult?.Diagnostics
            ?? Array.Empty<QuestReadDiagnostic>();
        SetDiagnostics(diagnostics
            .Concat(_referenceDiagnostics)
            .Concat(_draftCatalogDiagnostics)
            .Concat(details?.Diagnostics ?? [])
            .Concat(progress?.Diagnostics ?? [])
            .Concat(topology?.Diagnostics ?? [])
            .Concat(scriptMap?.Diagnostics ?? [])
            .Concat((projection?.Diagnostics ?? []).Select(
                diagnostic => new QuestReadDiagnostic(
                    diagnostic.Severity,
                    diagnostic.Message,
                    diagnostic.NodeIdentifier)))
            .ToArray());
    }

    private async Task AttachReferenceContextAsync(
        SkyrimPluginReadRequest request,
        PluginBenchPluginMetadata metadata,
        CancellationToken cancellationToken)
    {
        var profile = SkyrimReferenceProfile.Create(
            request.DataDirectory,
            _referenceLibrary.LibraryPath);
        _currentReferenceContext =
            await _referenceContextService.EvaluateAsync(
                profile,
                metadata.PluginFilename,
                metadata.DeclaredMasters,
                includeSelectedPlugin: true,
                cancellationToken);
        _identityResolver = SkyrimCanonicalIdentityResolver.Wrap(
            _referenceLibrary.CreateResolver(
                _currentReferenceContext.Requirements.Select(
                    requirement => requirement.SourcePluginName)));
        UpdateReferenceContextStatus();
    }

    private async Task RefreshReferenceContextAfterBuilderAsync()
    {
        if (_currentReferenceContext is null)
        {
            return;
        }

        var profile = SkyrimReferenceProfile.Create(
            WorkspaceHeader.DataDirectory,
            _referenceLibrary.LibraryPath);
        _currentReferenceContext =
            await _referenceContextService.EvaluateAsync(
                profile,
                _currentReferenceContext.SourcePluginName,
                _currentReferenceContext.DeclaredMasters,
                includeSelectedPlugin:
                    _currentReferenceContext.SourcePluginName is not null);
        ApplyReferenceContextToLoadedResult();
    }

    private void ApplyReferenceContextToLoadedResult()
    {
        if (_currentReferenceContext is null)
        {
            return;
        }

        _identityResolver = SkyrimCanonicalIdentityResolver.Wrap(
            _referenceLibrary.CreateResolver(
                _currentReferenceContext.Requirements.Select(
                    requirement => requirement.SourcePluginName)));
        _referenceDiagnostics = BuildReferenceDiagnostics(
            _currentReferenceContext);
        UpdateReferenceContextStatus();
        if (_currentResult is not { } loaded)
        {
            ShowDiagnostics();
            return;
        }

        var selected = QuestDataGrid.SelectedItem;
        _currentResult =
            new SkyrimReferenceResolutionRefreshService().Refresh(
                loaded,
                _identityResolver);
        _narrativeGraphs.Clear();
        ShowNpcQuestAssociations(_currentResult);
        QuestDataGrid.SelectedItem = null;
        QuestDataGrid.SelectedItem = selected;
        ShowDiagnostics();
    }

    private static IReadOnlyList<QuestReadDiagnostic>
        BuildReferenceDiagnostics(PluginReferenceContext context)
    {
        var diagnostics = new List<QuestReadDiagnostic>
        {
            new(
                QuestReadDiagnosticSeverity.Information,
                $"Reference context is {context.State}: "
                + $"{context.UsableIdentityCount:N0} usable identities from "
                + $"{context.Requirements.Count} scoped cache requirement(s) "
                + $"in {context.LoadTime.TotalSeconds:F2} seconds.",
                context.Profile.ReferenceLibraryPath),
        };
        diagnostics.AddRange(context.Diagnostics.Select(diagnostic =>
            new QuestReadDiagnostic(
                diagnostic.Severity switch
                {
                    ReferenceContextDiagnosticSeverity.Error =>
                        QuestReadDiagnosticSeverity.Error,
                    ReferenceContextDiagnosticSeverity.Warning =>
                        QuestReadDiagnosticSeverity.Warning,
                    _ => QuestReadDiagnosticSeverity.Information,
                },
                diagnostic.Message,
                diagnostic.SourceContext)));
        return diagnostics;
    }

    private void UpdateReferenceContextStatus()
    {
        RefreshWorkspaceHeaderPresentation();
    }

    private async void ReferenceLibrary_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            if (_currentReferenceContext is null)
            {
                var profile = SkyrimReferenceProfile.Create(
                    WorkspaceHeader.DataDirectory,
                    _referenceLibrary.LibraryPath);
                _currentReferenceContext =
                    await _referenceContextService.EvaluateAsync(
                        profile,
                        null,
                        profile.BaselinePlugins,
                        includeSelectedPlugin: false);
                UpdateReferenceContextStatus();
            }
            var dialog = new ReferenceLibraryWindow(
                _referenceLibrary,
                () => WorkspaceHeader.DataDirectory,
                _currentReferenceContext,
                _referenceBuilderLauncher)
            {
                Owner = this,
            };
            dialog.ShowDialog();
            _currentReferenceContext = dialog.Context;
            ApplyReferenceContextToLoadedResult();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                exception.Message,
                "Reference Library",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void SetLoadingState(bool isLoading)
    {
        _workspaceMode.SetLoading(isLoading);
        UpdateWorkspaceModeControls();
    }

    private void UpdateWorkspaceModeControls()
    {
        if (NarrativeGraphViewModeButton is null
            || NarrativeGraphEditModeButton is null
            || ScriptMapViewModeButton is null
            || ScriptMapEditModeButton is null)
        {
            return;
        }

        var selection = (Brush)FindResource("Brush.Selection");
        var border = (Brush)FindResource("Brush.Border");
        var isEdit = _workspaceMode.Mode
            == GraphInteractionMode.Edit;
        NarrativeGraphViewModeButton.BorderBrush = isEdit ? border : selection;
        NarrativeGraphViewModeButton.BorderThickness = isEdit
            ? new Thickness(1)
            : new Thickness(2);
        NarrativeGraphEditModeButton.BorderBrush = isEdit ? selection : border;
        NarrativeGraphEditModeButton.BorderThickness = isEdit
            ? new Thickness(2)
            : new Thickness(1);
        ScriptMapViewModeButton.BorderBrush = isEdit ? border : selection;
        ScriptMapViewModeButton.BorderThickness = isEdit
            ? new Thickness(1)
            : new Thickness(2);
        ScriptMapEditModeButton.BorderBrush = isEdit ? selection : border;
        ScriptMapEditModeButton.BorderThickness = isEdit
            ? new Thickness(2)
            : new Thickness(1);
        var canInteract = _workspaceMode.CanInteract;
        var hasLoadedPlugin = _currentResult is not null;
        NarrativeGraphViewModeButton.IsEnabled = hasLoadedPlugin && canInteract;
        NarrativeGraphEditModeButton.IsEnabled = hasLoadedPlugin && canInteract;
        ScriptMapViewModeButton.IsEnabled = hasLoadedPlugin && canInteract;
        ScriptMapEditModeButton.IsEnabled = hasLoadedPlugin && canInteract;
        WorkspaceHeader.CommittedMode = _workspaceMode.Mode;
        RefreshWorkspaceHeaderPresentation();
    }

    private async Task<bool> ResolveDirtySessionsAsync(
        string title,
        string reason)
    {
        foreach (var session in _authoringSessions.Sessions
            .Where(candidate => candidate.IsDirty)
            .ToArray())
        {
            NarrativeGraphViewData? graph = null;
            if (session.Document.SourceQuestIdentity is { } sourceQuest)
            {
                _narrativeGraphs.TryGetValue(sourceQuest, out graph);
            }

            var decision = MessageBox.Show(
                this,
                reason
                + Environment.NewLine
                + Environment.NewLine
                + $"Quest: {session.Document.SourceQuestIdentity
                    ?? session.Document.AuthoringQuestId.Value}"
                + Environment.NewLine
                + "Yes: Save Draft"
                + Environment.NewLine
                + "No: Discard draft changes"
                + Environment.NewLine
                + "Cancel: Return to the application",
                title,
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (decision == MessageBoxResult.Cancel)
            {
                return false;
            }

            if (decision == MessageBoxResult.Yes
                && !await SaveDraftSessionAsync(
                    session,
                    graph,
                    choosePath: false))
            {
                return false;
            }

            if (decision == MessageBoxResult.No && graph is not null
                && !DiscardDraft(graph, requireConfirmation: false))
            {
                return false;
            }
            else if (decision == MessageBoxResult.No && graph is null)
            {
                session.DiscardChanges();
            }
        }

        return true;
    }

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_isCloseConfirmed)
        {
            return;
        }

        var scribe = ScribeWorkspacePanel.DataContext
            as ScribeWorkspaceViewData;
        if (_authoringSessions.Sessions.All(session => !session.IsDirty)
            && scribe?.HasDirtyDocuments != true)
        {
            _isCloseConfirmed = true;
            return;
        }

        e.Cancel = true;
        if (_isResolvingClose)
        {
            return;
        }

        _isResolvingClose = true;
        try
        {
            if (scribe?.HasDirtyDocuments == true)
            {
                var choice = MessageBox.Show(
                    this,
                    "Scribe has unsaved scratch scripts. Save them before closing? Recovery copies remain available if you choose No.",
                    "Close Narrative Workbench",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning);
                if (choice == MessageBoxResult.Cancel) return;
                if (choice == MessageBoxResult.Yes)
                {
                    try { await scribe.SaveAllAsync(); }
                    catch (Exception exception) when (exception is IOException
                        or UnauthorizedAccessException or PluginBenchException)
                    {
                        MessageBox.Show(this,
                            "Scribe scripts could not be saved: " + exception.Message,
                            "Close Narrative Workbench",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                        return;
                    }
                }
            }

            if (!await ResolveDirtySessionsAsync(
                    "Close Narrative Workbench",
                    "Narrative Workbench is closing. Resolve this unsaved "
                    + "Workbench draft first."))
            {
                return;
            }

            _isCloseConfirmed = true;
            _ = Dispatcher.BeginInvoke(
                new Action(Close),
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        finally
        {
            _isResolvingClose = false;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        SaveUiSettings();

        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        _npcAssociationCancellation?.Cancel();
        _npcAssociationCancellation = null;
        _npcQuestHighlights.Changed -= NpcQuestHighlights_Changed;
        _npcQuestHighlights.Dispose();
        if (ScribeWorkspacePanel.DataContext is IDisposable scribe)
            scribe.Dispose();
        _diagnosticsWindow?.Close();
        base.OnClosed(e);
    }

    private void SaveUiSettings()
    {
        try
        {
            var width = InspectorColumn.Width.IsAbsolute
                ? InspectorColumn.Width.Value
                : InspectorColumn.ActualWidth;
            _inspectorLayoutSettings.Save(
                new InspectorLayoutSettings(
                    width,
                    SelectedGraphNodeInspector.ConfirmDraftNodeDeletion,
                    _useEnhancedGraphConnections,
                    _isNarrativeGraphMinimapVisible));
        }
        catch (IOException)
        {
            // UI layout persistence must not prevent application shutdown.
        }
        catch (UnauthorizedAccessException)
        {
            // UI layout persistence must not prevent application shutdown.
        }
    }

    private sealed record QuestInspectorViewData(
        Quest Quest,
        SkyrimQuestDetails Details)
    {
        public string EventType => Details.EventType ?? "(none)";

        public string VmadStatus => Details.HasVirtualMachineAdapter
            ? "Present"
            : "Absent";
    }
}
