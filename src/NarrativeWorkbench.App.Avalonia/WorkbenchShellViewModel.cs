using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.PluginBench;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.App.Avalonia;

public sealed partial class WorkbenchShellViewModel : ObservableObject
{
    private readonly ISkyrimQuestReader? _reader;
    private readonly IReferenceLibrary? _referenceLibrary;
    private readonly ReferenceContextService? _referenceContextService;
    private readonly IPluginMetadataReader? _metadataReader;
    private readonly Func<IIdentityResolver, ISkyrimQuestReader>? _readerFactory;
    private IReadOnlyList<QuestListItem> _allQuests = [];
    private SkyrimQuestReadResult? _currentResult;
    private CancellationTokenSource? _loadCancellation;
    private PluginBenchPluginMetadata? _pluginMetadata;
    private PluginReferenceContext? _referenceContext;
    private CancellationTokenSource? _questHighlightCancellation;
    private readonly PluginBenchProjectService? _pluginBenchProjects;
    private readonly PluginBenchImportService? _pluginBenchImport;
    private readonly SkyrimPluginImportPolicy _pluginImportPolicy = new();
    private PluginBenchProject? _currentProject;
    private PluginImportEligibilityResult? _currentEligibility;
    private readonly AuthoringSessionManager _authoringSessions = new();
    private readonly NarrativeAuthoringDocumentReader _draftReader = new();
    private readonly NarrativeAuthoringDocumentWriter _draftWriter = new();
    private IAuthoringSession? _activeAuthoringSession;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanImportCurrentPlugin))]
    private string _pluginPath = string.Empty;

    [ObservableProperty]
    private string _dataDirectory = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceSelectionToggleLabel))]
    private bool _isSourceSelectionExpanded = true;

    [ObservableProperty]
    private string _questFilterText = string.Empty;

    [ObservableProperty]
    private QuestListItem? _selectedQuest;

    [ObservableProperty]
    private TopologyElementInspectionItem? _selectedTopologyElement;

    [ObservableProperty]
    private DialogueAuditInspectionItem? _selectedDialogueAuditRecord;

    [ObservableProperty]
    private StageInspectionItem? _selectedStage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiagnosticsToggleLabel))]
    private bool _isDiagnosticsExpanded = true;

    [ObservableProperty]
    private bool _isDiagnosticsDocked = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLoad))]
    [NotifyPropertyChangedFor(nameof(CanRefreshReferenceLibrary))]
    [NotifyPropertyChangedFor(nameof(CanImportCurrentPlugin))]
    private bool _isLoading;

    [ObservableProperty]
    private string _status = "Select a Skyrim plugin and its Data directory.";

    [ObservableProperty]
    private string _topologyCompleteness = "No quest topology selected.";

    [ObservableProperty]
    private string _referenceContextSummary = "Reference library not evaluated.";

    [ObservableProperty]
    private string _draftDialogueText = string.Empty;

    [ObservableProperty]
    private string _draftAuthorNote = string.Empty;

    [ObservableProperty]
    private string _draftEditorMessage = "Enter Edit Mode to modify a PluginBench-owned draft.";

    public WorkbenchShellViewModel(ISkyrimQuestReader reader)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        Graph = new NarrativeGraphViewModel();

        Graph.PropertyChanged += GraphPropertyChanged;
    }

    public WorkbenchShellViewModel(
        IReferenceLibrary referenceLibrary,
        IPluginMetadataReader metadataReader,
        Func<IIdentityResolver, ISkyrimQuestReader> readerFactory)
    {
        _referenceLibrary = referenceLibrary
            ?? throw new ArgumentNullException(nameof(referenceLibrary));
        _referenceContextService = new ReferenceContextService(referenceLibrary);
        _metadataReader = metadataReader
            ?? throw new ArgumentNullException(nameof(metadataReader));
        _readerFactory = readerFactory
            ?? throw new ArgumentNullException(nameof(readerFactory));
        var workspacePaths = new PluginBenchWorkspacePathService(
            Environment.GetEnvironmentVariable("NARRATIVE_WORKBENCH_DATA_ROOT"));
        _pluginBenchProjects = new PluginBenchProjectService(workspacePaths);
        _pluginBenchImport = new PluginBenchImportService(
            workspacePaths,
            metadataReader,
            _pluginImportPolicy,
            projectService: _pluginBenchProjects);
        Graph = new NarrativeGraphViewModel();

        Graph.PropertyChanged += GraphPropertyChanged;
    }

    public NarrativeGraphViewModel Graph { get; }

    public ObservableCollection<QuestListItem> FilteredQuests { get; } = [];

    public ObservableCollection<SkyrimNpcQuestAssociation> NpcConnections { get; } = [];

    public ObservableCollection<DiagnosticInspectionItem> Diagnostics { get; } = [];

    public ObservableCollection<TopologyElementInspectionItem> TopologyElements { get; } = [];

    public ObservableCollection<TopologyRelationshipInspectionItem> TopologyRelationships { get; } = [];

    public ObservableCollection<DialogueAuditInspectionItem> DialogueAuditRecords { get; } = [];

    public ObservableCollection<ScriptInspectionItem> ScriptRecords { get; } = [];

    public ObservableCollection<StageInspectionItem> Stages { get; } = [];

    public ObservableCollection<StageNarrativeInspectionItem> StageNarrativeItems { get; } = [];

    public ObservableCollection<ReferenceRequirementInspectionItem> ReferenceRequirements { get; } = [];

    public ObservableCollection<ReferenceDiagnosticInspectionItem> ReferenceDiagnostics { get; } = [];

    public int TotalQuestCount => _allQuests.Count;

    public int FilteredQuestCount => FilteredQuests.Count;

    public string DiagnosticsToggleLabel => IsDiagnosticsExpanded ? "Collapse" : "Expand";

    public string SourceSelectionToggleLabel => IsSourceSelectionExpanded
        ? "Hide Paths"
        : "Show Paths";

    public bool CanLoad => !IsLoading;

    public bool CanRefreshReferenceLibrary => !IsLoading && _referenceLibrary is not null;

    public string ReferenceLibraryPath => _referenceLibrary?.LibraryPath
        ?? "Reference library unavailable in this test session.";

    public PluginBenchProject? CurrentProject => _currentProject;

    public string ProjectModeTitle => _currentProject is null
        ? "Inspection Mode"
        : $"{_currentProject.Manifest.ProjectDisplayName} | PluginBench";

    public string ProjectStatus => _currentProject?.StatusMessage
        ?? (_currentEligibility?.Reason
            ?? "Direct-open plugins are read-only. Import an eligible plugin to enable authoring.");

    public bool HasOpenProject => _currentProject is not null;

    public bool CanImportCurrentPlugin => !IsLoading
        && _pluginBenchImport is not null
        && _currentEligibility?.IsImportable == true
        && File.Exists(PluginPath);

    public PluginBenchAuthoringGateResult AuthoringGate =>
        PluginBenchAuthoringGate.Evaluate(_currentProject, _currentEligibility);

    public bool IsEditMode => _activeAuthoringSession?.Mode == GraphInteractionMode.Edit;

    public bool CanUndo => _activeAuthoringSession?.CanUndo == true;

    public bool CanRedo => _activeAuthoringSession?.CanRedo == true;

    public bool IsSelectedNodeEditable => IsEditMode
        && CurrentAuthoringNode?.IsEditableInDraft == true;

    public bool HasActiveDraft => _activeAuthoringSession is not null;

    public string DraftPath => _activeAuthoringSession?.DraftPath
        ?? "Draft has not been saved.";

    private NarrativeAuthoringNode? CurrentAuthoringNode =>
        Graph.SelectedNodeId is { } nodeId
            ? _activeAuthoringSession?.Document.FindNode(nodeId)
            : null;

    public bool CanSearchActors => _currentResult is not null
        && _pluginMetadata is not null
        && _referenceLibrary is not null;

    public async Task<SkyrimActorSearchLoadResult> LoadActorSearchAsync(
        CancellationToken cancellationToken = default)
    {
        if (_currentResult is null || _pluginMetadata is null || _referenceLibrary is null)
        {
            throw new InvalidOperationException(
                "Load a plugin before opening Actor Search.");
        }

        Status = "Loading actor identities on demand...";
        var result = await new SkyrimNwrefActorSearchService().LoadAsync(
            _referenceLibrary.LibraryPath,
            _pluginMetadata.PluginFilename,
            _pluginMetadata.DeclaredMasters,
            cancellationToken,
            _currentResult.SelectedPluginActorRecords,
            _currentResult.SelectedPluginActorIdentities);
        Status = $"Actor Search loaded {result.Index.Records.Count:N0} candidates.";
        return result;
    }

    public async Task HighlightQuestsForActorAsync(
        string actorIdentity,
        TimeSpan? duration = null)
    {
        if (_currentResult is null)
        {
            return;
        }

        _questHighlightCancellation?.Cancel();
        _questHighlightCancellation?.Dispose();
        _questHighlightCancellation = new CancellationTokenSource();
        var token = _questHighlightCancellation.Token;
        var questIds = _currentResult.NpcQuestAssociations
            .Where(value => string.Equals(
                value.SourceIdentity,
                actorIdentity,
                StringComparison.OrdinalIgnoreCase))
            .SelectMany(value => value.Quests)
            .Select(value => value.QuestSourceIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var quest in _allQuests)
        {
            quest.IsNpcHighlighted = questIds.Contains(quest.SourceIdentity);
        }

        Status = questIds.Count == 0
            ? "The selected actor has no mapped quest connections."
            : $"Highlighted {questIds.Count:N0} related quest(s) for five seconds.";
        try
        {
            await Task.Delay(duration ?? TimeSpan.FromSeconds(5), token);
            foreach (var quest in _allQuests)
            {
                quest.IsNpcHighlighted = false;
            }
        }
        catch (OperationCanceledException)
        {
            // A new selection refreshes the highlight timeout.
        }
    }

    public Task LoadAsync()
    {
        ResetAuthoringSessions();
        SetCurrentProject(null);
        return LoadCoreAsync();
    }

    private async Task LoadCoreAsync()
    {
        if (IsLoading)
        {
            return;
        }

        _loadCancellation = new CancellationTokenSource();
        IsLoading = true;
        Status = $"Loading {Path.GetFileName(PluginPath)} read-only...";
        try
        {
            var reader = _reader ?? await PrepareReferenceAwareReaderAsync(
                _loadCancellation.Token);
            var result = await reader.ReadQuestsAsync(
                new SkyrimPluginReadRequest(PluginPath, DataDirectory),
                _loadCancellation.Token);
            ApplyResult(result);
            IsSourceSelectionExpanded = false;
            Status = result.Quests.Count == 0
                ? "The plugin loaded, but no originating quests were found."
                : $"Loaded {result.Quests.Count} quests from {Path.GetFileName(PluginPath)} read-only.";
        }
        catch (OperationCanceledException)
        {
            Status = "Plugin loading cancelled.";
        }
        catch (Exception exception)
        {
            ClearLoadedData();
            Diagnostics.Add(new DiagnosticInspectionItem(
                "Error",
                exception.Message,
                exception.ToString(),
                "#E26D76"));
            Status = $"Plugin loading failed: {exception.Message}";
        }
        finally
        {
            IsLoading = false;
            _loadCancellation.Dispose();
            _loadCancellation = null;
        }
    }

    public async Task<PluginBenchProject> ImportCurrentPluginAsync(
        string projectName,
        CancellationToken cancellationToken = default)
    {
        if (_pluginBenchImport is null)
        {
            throw new InvalidOperationException("PluginBench is unavailable in this session.");
        }

        var imported = await _pluginBenchImport.ImportAsync(
            new PluginBenchImportRequest(
                PluginPath,
                projectName,
                SkyrimPluginImportPolicy.GameFolderId),
            cancellationToken);
        await OpenProjectAsync(imported.Project.ManifestPath, cancellationToken);
        Status = $"Imported and verified {imported.BytesCopied:N0} bytes into PluginBench.";
        return imported.Project;
    }

    public async Task OpenProjectAsync(
        string projectPath,
        CancellationToken cancellationToken = default)
    {
        if (_pluginBenchProjects is null)
        {
            throw new InvalidOperationException("PluginBench is unavailable in this session.");
        }

        var project = await _pluginBenchProjects.OpenAsync(projectPath, cancellationToken);
        if (!string.Equals(
                project.Manifest.AdapterId,
                SkyrimPluginImportPolicy.AdapterId,
                StringComparison.Ordinal))
        {
            throw new PluginBenchException(
                "The selected PluginBench project uses a different game adapter.");
        }

        ResetAuthoringSessions();
        SetCurrentProject(project);
        PluginPath = project.BaselinePath;
        var originalDirectory = Path.GetDirectoryName(
            project.Manifest.OriginalPluginPath);
        if (!string.IsNullOrWhiteSpace(originalDirectory)
            && Directory.Exists(originalDirectory))
        {
            DataDirectory = originalDirectory;
        }
        await LoadCoreAsync();
        Status = project.IsAuthoringAllowed
            ? $"Opened PluginBench project '{project.Manifest.ProjectDisplayName}'."
            : $"Opened project for inspection; baseline is {project.BaselineStatus}.";
    }

    public async Task<PluginBenchAuthoringGateResult> EnterEditModeAsync(
        CancellationToken cancellationToken = default)
    {
        if (SelectedQuest is null || _currentResult is null)
        {
            return new PluginBenchAuthoringGateResult(
                PluginBenchAuthoringGateState.BaselineInvalid,
                "Select a loaded quest before entering Edit Mode.");
        }

        if (_currentProject is null && _pluginBenchProjects is not null
            && File.Exists(PluginPath))
        {
            var selectedQuestIdentity = SelectedQuest.SourceIdentity;
            var lookup = await _pluginBenchProjects.FindForPluginAsync(
                SkyrimPluginImportPolicy.GameFolderId,
                PluginPath,
                cancellationToken);
            if (lookup.Project is { } existing)
            {
                await OpenProjectAsync(existing.ManifestPath, cancellationToken);
                SelectedQuest = _allQuests.FirstOrDefault(value =>
                    value.SourceIdentity == selectedQuestIdentity)
                    ?? SelectedQuest;
            }
        }

        var gate = AuthoringGate;
        if (!gate.IsAllowed || _currentProject is null || SelectedQuest is null
            || _currentResult is null)
        {
            Status = gate.Message;
            return gate;
        }

        if (!_currentResult.TryGetNarrativeProjection(
                SelectedQuest.Quest,
                out var projection)
            || projection is null)
        {
            var unavailable = new PluginBenchAuthoringGateResult(
                PluginBenchAuthoringGateState.BaselineInvalid,
                "The selected quest has no narrative projection to author.");
            Status = unavailable.Message;
            return unavailable;
        }

        _currentResult.TryGetQuestTopology(SelectedQuest.Quest, out var topology);
        var positions = Graph.Nodes.OfType<NarrativeGraphNodeViewModel>().ToDictionary(
            value => value.Id,
            value => new AuthoringPoint(value.Location.X, value.Location.Y),
            StringComparer.Ordinal);
        var project = _currentProject;
        var fingerprint = project.Manifest.BaselineFingerprint;
        var session = _authoringSessions.GetOrCreate(
            projection.QuestSourceIdentifier,
            () => new SkyrimNarrativeAuthoringDocumentFactory().Create(
                projection,
                project.Manifest.OriginalPluginFilename,
                project.BaselinePath,
                new AuthoringSourceFingerprint(
                    fingerprint.FileSize,
                    fingerprint.LastModifiedUtc,
                    fingerprint.Sha256),
                positions,
                pluginBenchProjectId: project.Manifest.ProjectId.Value,
                pluginBenchManifestPath: project.ManifestPath,
                pluginBenchBaselineRelativePath: project.Manifest.BaselineRelativePath,
                topology: topology));
        AttachAuthoringSession(session);
        session.EnterEditMode();
        Graph.SetEditMode(true);
        Graph.ApplyAuthoringDocument(session.Document);
        RefreshAuthoringState();
        Status = "Edit Mode enabled for the PluginBench-owned draft; source plugin bytes remain unchanged.";
        return AuthoringGate;
    }

    public void EnterViewMode()
    {
        _activeAuthoringSession?.EnterViewMode();
        Graph.SetEditMode(false);
        RefreshAuthoringState();
    }

    public bool ApplySelectedNodeDraft()
    {
        var node = CurrentAuthoringNode;
        if (_activeAuthoringSession is null || node is null || !IsSelectedNodeEditable)
        {
            DraftEditorMessage = "The selected node is not editable in this draft.";
            return false;
        }

        var changed = _activeAuthoringSession.UpdateNode(
            node.AuthoringNodeId,
            DraftDialogueText,
            DraftAuthorNote,
            node.TitleOverride,
            node.TerminalKind,
            node.Condition);
        Graph.ApplyAuthoringDocument(_activeAuthoringSession.Document);
        RefreshAuthoringState();
        DraftEditorMessage = changed
            ? "Draft node updated. The source plugin was not modified."
            : "No draft field changed.";
        return changed;
    }

    public bool Undo()
    {
        if (_activeAuthoringSession?.Undo() != true)
        {
            return false;
        }

        Graph.ApplyAuthoringDocument(_activeAuthoringSession.Document);
        LoadSelectedDraftFields();
        RefreshAuthoringState();
        Status = "Undid the last draft operation.";
        return true;
    }

    public bool Redo()
    {
        if (_activeAuthoringSession?.Redo() != true)
        {
            return false;
        }

        Graph.ApplyAuthoringDocument(_activeAuthoringSession.Document);
        LoadSelectedDraftFields();
        RefreshAuthoringState();
        Status = "Redid the last draft operation.";
        return true;
    }

    public async Task<string> SaveDraftAsync(
        string? requestedPath = null,
        CancellationToken cancellationToken = default)
    {
        if (_activeAuthoringSession is null || _currentProject is null)
        {
            throw new InvalidOperationException(
                "A valid PluginBench authoring session is required to save a draft.");
        }

        var path = requestedPath ?? _activeAuthoringSession.DraftPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            path = new AuthoringDraftPathResolver(_currentProject.DraftsDirectory)
                .SuggestPath(
                    _activeAuthoringSession.Document.SourcePluginFilename,
                    _activeAuthoringSession.Document.SourceQuestIdentity
                        ?? _activeAuthoringSession.Document.AuthoringQuestId.Value);
        }

        var fullPath = Path.GetFullPath(path);
        var draftsRoot = Path.GetFullPath(_currentProject.DraftsDirectory)
            .TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(draftsRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "PluginBench drafts must remain inside the project's Drafts directory.");
        }

        var saved = await _draftWriter.WriteAsync(
            _activeAuthoringSession.Document,
            fullPath,
            cancellationToken);
        _activeAuthoringSession.ReplaceWithSavedDocument(saved, fullPath);
        RefreshAuthoringState();
        Status = $"Saved draft '{Path.GetFileName(fullPath)}'.";
        return fullPath;
    }

    public async Task OpenDraftAsync(
        string draftPath,
        CancellationToken cancellationToken = default)
    {
        var document = await _draftReader.ReadAsync(draftPath, cancellationToken);
        if (string.IsNullOrWhiteSpace(document.PluginBenchManifestPath)
            || string.IsNullOrWhiteSpace(document.PluginBenchProjectId)
            || string.IsNullOrWhiteSpace(document.PluginBenchBaselineRelativePath))
        {
            throw new InvalidOperationException(
                "Legacy unattached drafts require the WPF migration workflow before they can open here.");
        }

        await OpenProjectAsync(document.PluginBenchManifestPath, cancellationToken);
        if (_currentProject is null || _pluginBenchProjects is null)
        {
            throw new InvalidOperationException("The draft project could not be opened.");
        }

        _pluginBenchProjects.ResolveAssociatedBaseline(
            _currentProject,
            document.PluginBenchProjectId,
            document.PluginBenchBaselineRelativePath);
        if (document.Origin != AuthoringQuestOrigin.SourceBacked
            || string.IsNullOrWhiteSpace(document.SourceQuestIdentity))
        {
            throw new InvalidOperationException(
                "Draft-new quest catalog migration is deferred until the 3B1 slice.");
        }

        SelectedQuest = _allQuests.FirstOrDefault(value =>
            value.SourceIdentity == document.SourceQuestIdentity)
            ?? throw new InvalidOperationException(
                "The source quest stored in the draft is not present in the project baseline.");
        var session = _authoringSessions.Attach(document, draftPath);
        AttachAuthoringSession(session);
        session.EnterEditMode();
        Graph.SetEditMode(true);
        Graph.ApplyAuthoringDocument(session.Document);
        RefreshAuthoringState();
        Status = $"Opened draft '{Path.GetFileName(draftPath)}'.";
    }

    private void AttachAuthoringSession(IAuthoringSession session)
    {
        if (_activeAuthoringSession is not null)
        {
            _activeAuthoringSession.StateChanged -= AuthoringSessionStateChanged;
        }

        _activeAuthoringSession = session;
        session.StateChanged += AuthoringSessionStateChanged;
        Graph.PersistentConnectionRequested = TryCreateDraftConnection;
        Graph.PersistentDisconnectRequested = TryDisconnectDraftNode;
        LoadSelectedDraftFields();
    }

    private bool TryCreateDraftConnection(string sourceNodeId, string targetNodeId)
    {
        if (_activeAuthoringSession is null || !IsEditMode)
        {
            return false;
        }

        var source = _activeAuthoringSession.Document.FindNode(sourceNodeId);
        var target = _activeAuthoringSession.Document.FindNode(targetNodeId);
        if (source is null || target is null)
        {
            return false;
        }

        foreach (var sourcePin in source.Pins.Where(value =>
                     value.Direction == AuthoringPinDirection.Output))
        {
            foreach (var targetPin in target.Pins.Where(value =>
                         value.Direction == AuthoringPinDirection.Input))
            {
                try
                {
                    _activeAuthoringSession.CreateConnection(
                        sourceNodeId,
                        sourcePin.PinId,
                        targetNodeId,
                        targetPin.PinId);
                    Graph.ApplyAuthoringDocument(_activeAuthoringSession.Document);
                    RefreshAuthoringState();
                    return true;
                }
                catch (InvalidOperationException)
                {
                    // Try the next semantic pin pair.
                }
            }
        }

        return false;
    }

    private bool TryDisconnectDraftNode(string nodeId)
    {
        if (_activeAuthoringSession is null || !IsEditMode)
        {
            return false;
        }

        var draftConnections = _activeAuthoringSession.Document.Connections
            .Where(value => !value.IsSourceBacked
                && (value.SourceNodeId == nodeId || value.TargetNodeId == nodeId))
            .Select(value => value.AuthoringConnectionId)
            .ToArray();
        if (draftConnections.Length == 0)
        {
            return false;
        }

        _activeAuthoringSession.BeginBatch();
        foreach (var connectionId in draftConnections)
        {
            _activeAuthoringSession.DeleteDraftConnection(connectionId);
        }
        _activeAuthoringSession.CommitBatch();
        Graph.ApplyAuthoringDocument(_activeAuthoringSession.Document);
        RefreshAuthoringState();
        return true;
    }

    private void AuthoringSessionStateChanged(object? sender, EventArgs e) =>
        RefreshAuthoringState();

    private void LoadSelectedDraftFields()
    {
        var node = CurrentAuthoringNode;
        DraftDialogueText = node?.DialogueText ?? string.Empty;
        DraftAuthorNote = node?.AuthorNote ?? string.Empty;
        DraftEditorMessage = node is null
            ? "Select a graph node to inspect draft fields."
            : node.IsEditableInDraft
                ? "Editable fields belong to the draft; the baseline remains read-only."
                : "This source-backed node is inspection-only in the current authoring grammar.";
        OnPropertyChanged(nameof(IsSelectedNodeEditable));
    }

    private void RefreshAuthoringState()
    {
        OnPropertyChanged(nameof(IsEditMode));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(IsSelectedNodeEditable));
        OnPropertyChanged(nameof(HasActiveDraft));
        OnPropertyChanged(nameof(DraftPath));
    }

    private void SetCurrentProject(PluginBenchProject? project)
    {
        _currentProject = project;
        if (project is not null)
        {
            _currentEligibility = project.Manifest.ImportEligibility;
        }
        else
        {
            _currentEligibility = null;
        }

        OnPropertyChanged(nameof(CurrentProject));
        OnPropertyChanged(nameof(ProjectModeTitle));
        OnPropertyChanged(nameof(ProjectStatus));
        OnPropertyChanged(nameof(HasOpenProject));
        OnPropertyChanged(nameof(CanImportCurrentPlugin));
        OnPropertyChanged(nameof(AuthoringGate));
    }

    public void CancelLoad() => _loadCancellation?.Cancel();

    public async Task RefreshReferenceLibraryAsync()
    {
        if (_referenceLibrary is null || _referenceContextService is null || IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            if (_pluginMetadata is null)
            {
                var libraryResult = await _referenceLibrary.RefreshAsync(
                    DataDirectory);
                ApplyReferenceLibraryResult(libraryResult);
                Status = $"Reference library discovered {libraryResult.Entries.Count} cache files.";
                return;
            }

            var profile = SkyrimReferenceProfile.Create(
                DataDirectory,
                _referenceLibrary.LibraryPath);
            _referenceContext = await _referenceContextService.EvaluateAsync(
                profile,
                _pluginMetadata?.PluginFilename,
                _pluginMetadata?.DeclaredMasters ?? profile.BaselinePlugins,
                includeSelectedPlugin: _pluginMetadata is not null);
            ApplyReferenceContext(_referenceContext);
            if (_currentResult is not null && _readerFactory is not null)
            {
                var resolver = _referenceLibrary.CreateResolver(
                    _referenceContext.Requirements.Select(value => value.SourcePluginName));
                var refreshed = new SkyrimReferenceResolutionRefreshService()
                    .Refresh(_currentResult, resolver);
                ApplyResult(refreshed);
            }

            Status = $"Reference library refreshed: {_referenceContext.UsableIdentityCount:N0} usable identities.";
        }
        catch (Exception exception)
        {
            ReferenceDiagnostics.Add(new ReferenceDiagnosticInspectionItem(
                "Error",
                exception.Message,
                _referenceLibrary.LibraryPath));
            Status = $"Reference library refresh failed: {exception.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task<ISkyrimQuestReader> PrepareReferenceAwareReaderAsync(
        CancellationToken cancellationToken)
    {
        if (_referenceLibrary is null || _referenceContextService is null
            || _metadataReader is null || _readerFactory is null)
        {
            throw new InvalidOperationException("The Skyrim reader is not configured.");
        }

        _pluginMetadata = await _metadataReader.ReadAsync(
            PluginPath,
            cancellationToken);
        _currentEligibility = _pluginImportPolicy.Evaluate(_pluginMetadata);
        OnPropertyChanged(nameof(ProjectStatus));
        OnPropertyChanged(nameof(CanImportCurrentPlugin));
        OnPropertyChanged(nameof(AuthoringGate));
        var profile = SkyrimReferenceProfile.Create(
            DataDirectory,
            _referenceLibrary.LibraryPath);
        _referenceContext = await _referenceContextService.EvaluateAsync(
            profile,
            _pluginMetadata.PluginFilename,
            _pluginMetadata.DeclaredMasters,
            includeSelectedPlugin: true,
            cancellationToken);
        ApplyReferenceContext(_referenceContext);
        var resolver = _referenceLibrary.CreateResolver(
            _referenceContext.Requirements.Select(value => value.SourcePluginName));
        return _readerFactory(resolver);
    }

    private void ApplyReferenceContext(PluginReferenceContext context)
    {
        Replace(ReferenceRequirements, context.Requirements.Select(value =>
            new ReferenceRequirementInspectionItem(
                value.SourcePluginName,
                value.IdentityCount,
                value.ActorCount,
                value.Status.ToString(),
                value.ExpectedCachePath,
                value.Diagnostic ?? string.Empty)));
        Replace(ReferenceDiagnostics, context.Diagnostics.Select(value =>
            new ReferenceDiagnosticInspectionItem(
                value.Severity.ToString(),
                value.Message,
                value.SourceContext ?? string.Empty)));
        ReferenceContextSummary = $"{context.State}; {context.Requirements.Count} scoped caches, "
            + $"{context.UsableIdentityCount:N0} usable identities, "
            + $"{context.LoadTime.TotalSeconds:F2} seconds.";
    }

    private void ApplyReferenceLibraryResult(ReferenceLibraryLoadResult result)
    {
        Replace(ReferenceRequirements, result.Entries.Select(value =>
            new ReferenceRequirementInspectionItem(
                value.SourcePluginName ?? Path.GetFileName(value.CachePath),
                value.IdentityCount,
                value.ActorRecordCount,
                value.Status.ToString(),
                value.CachePath,
                value.Diagnostics.LastOrDefault()?.Message ?? string.Empty)));
        Replace(ReferenceDiagnostics, result.Diagnostics.Select(value =>
            new ReferenceDiagnosticInspectionItem(
                value.Severity.ToString(),
                value.Message,
                value.SourceContext ?? string.Empty)));
        ReferenceContextSummary = $"Library discovery; {result.Entries.Count} caches, "
            + $"{result.TotalIdentityCount:N0} usable identities, "
            + $"{result.EstimatedMemoryBytes / 1024d / 1024d:F1} MiB estimated memory, "
            + $"{result.LoadTime.TotalSeconds:F2} seconds.";
    }

    private void ApplyResult(SkyrimQuestReadResult result)
    {
        _currentResult?.Dispose();
        _currentResult = result;
        _allQuests = result.Quests
            .Select(quest => SkyrimInspectionPresentation.Quest(
                quest,
                result.QuestDetails.GetValueOrDefault(quest.SourceIdentifier)))
            .OrderBy(quest => quest.EditorId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(quest => quest.SourceIdentity, StringComparer.Ordinal)
            .ToArray();

        Replace(NpcConnections, result.NpcQuestAssociations);
        ApplyQuestFilter();
        SelectedQuest = FilteredQuests.FirstOrDefault();
        OnPropertyChanged(nameof(CanSearchActors));
        if (SelectedQuest is null)
        {
            ProjectSelectedQuest(null);
            RefreshDiagnostics(null, null, null, null);
        }
    }

    private void ClearLoadedData()
    {
        _currentResult?.Dispose();
        _currentResult = null;
        _pluginMetadata = null;
        _currentEligibility = null;
        _allQuests = [];
        FilteredQuests.Clear();
        NpcConnections.Clear();
        SelectedQuest = null;
        ProjectSelectedQuest(null);
        OnPropertyChanged(nameof(TotalQuestCount));
        OnPropertyChanged(nameof(FilteredQuestCount));
        OnPropertyChanged(nameof(CanSearchActors));
    }

    partial void OnQuestFilterTextChanged(string value) => ApplyQuestFilter();

    partial void OnSelectedQuestChanged(QuestListItem? value) => ProjectSelectedQuest(value);

    partial void OnSelectedStageChanged(StageInspectionItem? value) => ProjectSelectedStage(value);

    private void ApplyQuestFilter()
    {
        var normalized = QuestFilterText.Trim();
        var matches = string.IsNullOrEmpty(normalized)
            ? _allQuests
            : _allQuests.Where(quest =>
                    quest.EditorId.Contains(normalized, StringComparison.OrdinalIgnoreCase)
                    || quest.DisplayName.Contains(normalized, StringComparison.OrdinalIgnoreCase)
                    || quest.SourceIdentity.Contains(normalized, StringComparison.OrdinalIgnoreCase)
                    || quest.SourcePlugin.Contains(normalized, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        Replace(FilteredQuests, matches);
        OnPropertyChanged(nameof(TotalQuestCount));
        OnPropertyChanged(nameof(FilteredQuestCount));
        if (SelectedQuest is null || !FilteredQuests.Contains(SelectedQuest))
        {
            SelectedQuest = FilteredQuests.FirstOrDefault();
        }
    }

    private async void ProjectSelectedQuest(QuestListItem? selected)
    {
        if (selected is null || _currentResult is null)
        {
            TopologyElements.Clear();
            TopologyRelationships.Clear();
            DialogueAuditRecords.Clear();
            ScriptRecords.Clear();
            Stages.Clear();
            StageNarrativeItems.Clear();
            SelectedTopologyElement = null;
            SelectedDialogueAuditRecord = null;
            SelectedStage = null;
            TopologyCompleteness = "No quest topology selected.";
            Graph.Clear();
            return;
        }

        var result = _currentResult;
        try
        {
            await result.LoadQuestInspectionAsync(selected.Quest);
        }
        catch (Exception exception)
        {
            Status = "Quest inspection failed: " + exception.Message;
            Graph.Clear();
            return;
        }
        if (!ReferenceEquals(result, _currentResult)
            || !ReferenceEquals(selected, SelectedQuest))
        {
            return;
        }

        result.TryGetQuestTopology(selected.Quest, out var topology);
        result.TryGetNarrativeProjection(selected.Quest, out var projection);
        result.TryGetScriptMap(selected.Quest, out var scriptMap);
        result.TryGetQuestDetails(selected.Quest, out var details);

        Replace(TopologyElements, SkyrimInspectionPresentation.TopologyElements(topology));
        Replace(TopologyRelationships, SkyrimInspectionPresentation.Relationships(topology));
        Replace(DialogueAuditRecords, SkyrimInspectionPresentation.DialogueAudit(
            _currentResult.DialogueAudit,
            selected.Quest,
            topology));
        Replace(ScriptRecords, SkyrimInspectionPresentation.Scripts(scriptMap));
        Replace(Stages, SkyrimInspectionPresentation.Stages(selected.Quest, topology));

        SelectedTopologyElement = TopologyElements.FirstOrDefault();
        SelectedDialogueAuditRecord = DialogueAuditRecords.FirstOrDefault();
        SelectedStage = Stages.FirstOrDefault();
        TopologyCompleteness = topology is null
            ? "Topology unavailable for this quest."
            : $"{(topology.Completeness.IsComplete ? "Complete" : "Partial")}: "
              + topology.Completeness.RelationshipScope
              + (topology.Completeness.Limitations.Count == 0
                  ? string.Empty
                  : Environment.NewLine + string.Join(Environment.NewLine, topology.Completeness.Limitations));

        if (projection is null || projection.Nodes.Count == 0)
        {
            Graph.Clear("No narrative projection is available for the selected quest.");
        }
        else
        {
            Graph.LoadDefinition(SkyrimInspectionPresentation.Graph(
                selected.Quest,
                projection,
                topology));
        }

        if (_authoringSessions.TryGet(selected.SourceIdentity, out var session)
            && session is not null)
        {
            AttachAuthoringSession(session);
            Graph.SetEditMode(session.Mode == GraphInteractionMode.Edit);
            Graph.ApplyAuthoringDocument(session.Document);
        }
        else
        {
            DetachActiveAuthoringSession();
            Graph.SetEditMode(false);
        }

        RefreshDiagnostics(details, topology, projection, scriptMap);
        Status = $"Selected {selected.EditorId}: {selected.StageCount} stages, "
            + $"{TopologyElements.Count} topology elements, {Graph.NodeCount} narrative nodes.";
    }

    private void ProjectSelectedStage(StageInspectionItem? selectedStage)
    {
        StageNarrativeItems.Clear();
        if (selectedStage is null || SelectedQuest is null || _currentResult is null
            || !_currentResult.TryGetQuestTopology(SelectedQuest.Quest, out var topology)
            || !_currentResult.TryGetNarrativeProjection(SelectedQuest.Quest, out var projection))
        {
            return;
        }

        var paths = SkyrimNarrativePathContextMapper.Map(projection, topology);
        var summary = new SkyrimStageNarrativeSummaryService().Build(
            selectedStage.Number,
            topology,
            projection,
            paths,
            selectedStage.Label);
        AddStageItems("Entry", summary.Entries);
        AddStageItems("Active", summary.ActiveContent);
        AddStageItems("Related", summary.RelatedStageIndependentContent);
        AddStageItems("Outcome", summary.Outcomes);
        foreach (var diagnostic in summary.Diagnostics)
        {
            StageNarrativeItems.Add(new StageNarrativeInspectionItem(
                "Diagnostic",
                diagnostic.Severity.ToString(),
                diagnostic.Message,
                diagnostic.NavigationTargetNodeIdentifier ?? string.Empty));
        }

        void AddStageItems(string group, IEnumerable<StageNarrativeItem> items)
        {
            foreach (var item in items)
            {
                StageNarrativeItems.Add(new StageNarrativeInspectionItem(
                    group,
                    item.Title,
                    item.Summary,
                    item.ContextText));
            }
        }
    }

    private void RefreshDiagnostics(
        SkyrimQuestDetails? details,
        SkyrimQuestTopology? topology,
        SkyrimNarrativeProjection? projection,
        SkyrimScriptMap? scriptMap)
    {
        var diagnostics = (_currentResult?.Diagnostics ?? [])
            .Concat(details?.Diagnostics ?? [])
            .Concat(topology?.Diagnostics ?? [])
            .Concat(projection?.Diagnostics.Select(value => new QuestReadDiagnostic(
                value.Severity,
                value.Message,
                value.NodeIdentifier)) ?? [])
            .Concat(scriptMap?.Diagnostics ?? [])
            .Distinct()
            .Select(SkyrimInspectionPresentation.Diagnostic)
            .Concat(ReferenceDiagnostics.Select(value =>
                new DiagnosticInspectionItem(
                    value.Severity,
                    value.Message,
                    value.SourceContext,
                    value.Severity == "Error"
                        ? "#E26D76"
                        : value.Severity == "Warning"
                            ? "#D6A84C"
                            : "#4FA3FF")));
        Replace(Diagnostics, diagnostics);
    }

    private void GraphPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NarrativeGraphViewModel.Status))
        {
            Status = Graph.Status;
        }
        else if (e.PropertyName == nameof(NarrativeGraphViewModel.SelectedNodeId))
        {
            LoadSelectedDraftFields();
        }
    }

    private void ResetAuthoringSessions()
    {
        DetachActiveAuthoringSession();
        _authoringSessions.Clear();
        Graph.SetEditMode(false);
    }

    private void DetachActiveAuthoringSession()
    {
        if (_activeAuthoringSession is not null)
        {
            _activeAuthoringSession.StateChanged -= AuthoringSessionStateChanged;
        }

        _activeAuthoringSession = null;
        Graph.PersistentConnectionRequested = null;
        Graph.PersistentDisconnectRequested = null;
        DraftDialogueText = string.Empty;
        DraftAuthorNote = string.Empty;
        DraftEditorMessage = "Enter Edit Mode to modify a PluginBench-owned draft.";
        RefreshAuthoringState();
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> values)
    {
        target.Clear();
        foreach (var value in values)
        {
            target.Add(value);
        }
    }
}

public sealed record StageNarrativeInspectionItem(
    string Group,
    string Title,
    string Summary,
    string Context);

public sealed record ReferenceRequirementInspectionItem(
    string SourcePlugin,
    int IdentityCount,
    int ActorCount,
    string Status,
    string CachePath,
    string Diagnostic);

public sealed record ReferenceDiagnosticInspectionItem(
    string Severity,
    string Message,
    string SourceContext);
