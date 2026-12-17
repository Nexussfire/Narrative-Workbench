using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.App.Wpf;

public sealed class ScribeDocumentViewData : INotifyPropertyChanged
{
    private string _text;
    private string _savedText;
    private PapyrusDocumentAnalysis? _analysis;
    private string _verificationStatus = "Internally analyzed — not compiler verified";
    private string? _verifiedHash;

    internal ScribeDocumentViewData(
        string scriptName,
        string path,
        string text,
        bool isNew,
        string? recoveryText = null)
    {
        ScriptName = scriptName;
        Path = path;
        _text = recoveryText ?? text;
        _savedText = text;
        IsNew = isNew;
        HasRecovery = recoveryText is not null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public string ScriptName { get; private set; }
    public string Path { get; private set; }
    public bool IsNew { get; internal set; }
    public bool HasRecovery { get; internal set; }
    public long Version { get; private set; }
    public bool IsDirty => IsNew || !string.Equals(_text, _savedText,
        StringComparison.Ordinal);
    public string Header => ScriptName + (IsDirty ? " *" : string.Empty);
    public string RelativeDraftPath => $"Scribe/{ScriptName}.psc";
    public string DeclaredScriptName
    {
        get
        {
            if (Analysis?.Snapshot.Version != Version) return "Pending";
            return Analysis.SyntaxTree.Root.DescendantsAndSelf()
                .FirstOrDefault(value =>
                    value.Kind == PapyrusSyntaxKind.ScriptHeader)?.Name
                ?? "Missing";
        }
    }
    public string LanguageLabel => "Papyrus · Skyrim Special Edition";
    public string AnalysisStatus
    {
        get
        {
            if (Analysis?.Snapshot.Version != Version) return "Analysis pending";
            var errors = Diagnostics.Count(value =>
                value.Severity == PapyrusDiagnosticSeverity.Error);
            var warnings = Diagnostics.Count(value =>
                value.Severity == PapyrusDiagnosticSeverity.Warning);
            return $"Analyzed — {errors} error{(errors == 1 ? string.Empty : "s")}, "
                + $"{warnings} warning{(warnings == 1 ? string.Empty : "s")}";
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            Version++;
            _verifiedHash = null;
            VerificationStatus = "Internally analyzed — not compiler verified";
            Changed(nameof(Text));
            Changed(nameof(IsDirty));
            Changed(nameof(Header));
            Changed(nameof(DeclaredScriptName));
            Changed(nameof(AnalysisStatus));
        }
    }

    public PapyrusDocumentAnalysis? Analysis
    {
        get => _analysis;
        internal set
        {
            _analysis = value;
            Changed();
            Changed(nameof(Diagnostics));
            Changed(nameof(DeclaredScriptName));
            Changed(nameof(AnalysisStatus));
        }
    }

    public IReadOnlyList<PapyrusDiagnostic> Diagnostics =>
        Analysis?.Diagnostics ?? [];

    public string VerificationStatus
    {
        get => _verificationStatus;
        internal set { _verificationStatus = value; Changed(); }
    }

    internal string? VerifiedHash => _verifiedHash;

    internal PapyrusDocumentSnapshot Snapshot() =>
        new(Text, Version, Path);

    internal void MarkSaved()
    {
        _savedText = _text;
        IsNew = false;
        HasRecovery = false;
        Changed(nameof(IsNew));
        Changed(nameof(HasRecovery));
        Changed(nameof(IsDirty));
        Changed(nameof(Header));
    }

    internal void AdoptWorkspaceName(string scriptName, string path)
    {
        ScriptName = scriptName;
        Path = path;
        _analysis = null;
        Changed(nameof(ScriptName));
        Changed(nameof(Path));
        Changed(nameof(Header));
        Changed(nameof(RelativeDraftPath));
        Changed(nameof(DeclaredScriptName));
        Changed(nameof(AnalysisStatus));
    }

    internal void MarkVerified(string hash)
    {
        _verifiedHash = hash;
        VerificationStatus = "Verified by configured Papyrus compiler";
    }

    internal void MarkRecovery(bool available)
    {
        if (HasRecovery == available) return;
        HasRecovery = available;
        Changed(nameof(HasRecovery));
    }

    private void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class ScribeWorkspaceViewData : INotifyPropertyChanged, IDisposable
{
    private readonly CodeSourceSettings _settings;
    private readonly PapyrusCatalog? _catalog;
    private readonly IPapyrusKnowledgeRuntime? _knowledge;
    private readonly PapyrusLanguageService _language;
    private readonly PapyrusWorkspaceIndexer _workspaceIndexer = new();
    private readonly SkyrimPapyrusCompilerService _compiler = new();
    private readonly Dictionary<ScribeDocumentViewData, CancellationTokenSource>
        _analysisCancellation = [];
    private readonly Dictionary<ScribeDocumentViewData, CancellationTokenSource>
        _recoveryCancellation = [];
    private CancellationTokenSource? _indexCancellation;
    private long _indexGeneration;
    private SkyrimScribeWorkspaceService? _workspace;
    private ScribeDocumentViewData? _selectedDocument;
    private string _status = "Open a PluginBench project to use Scribe.";
    private PapyrusSignatureHelp? _signatureHelp;
    private bool _isBusy;
    private string _intelligenceStatus = "Intelligence unavailable";

    public ScribeWorkspaceViewData(
        CodeSourceSettings settings,
        PapyrusCatalog? catalog = null,
        IPapyrusKnowledgeRuntime? knowledge = null)
    {
        _settings = settings;
        _catalog = catalog;
        _knowledge = knowledge;
        _language = new PapyrusLanguageService(catalog, knowledge);
        Snippets = _language.Snippets;
        ObservedExamples = _language.GetObservedExamples();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<SkyrimScribeScript> Scripts { get; } = [];
    public ObservableCollection<ScribeDocumentViewData> Documents { get; } = [];
    public IReadOnlyList<PapyrusSnippet> Snippets { get; }
    public IReadOnlyList<PapyrusObservedExample> ObservedExamples { get; }
    public bool HasProject => _workspace is not null;
    public bool CanAuthor { get; private set; }
    public bool IsBusy { get => _isBusy; private set { _isBusy = value; Changed(); } }
    public string Status { get => _status; private set { _status = value; Changed(); } }
    public string IntelligenceStatus
    {
        get => _intelligenceStatus;
        private set { _intelligenceStatus = value; Changed(); }
    }
    public long IntelligenceGeneration => _language.WorkspaceIndex.Generation;

    public ScribeDocumentViewData? SelectedDocument
    {
        get => _selectedDocument;
        set
        {
            if (ReferenceEquals(_selectedDocument, value)) return;
            _selectedDocument = value;
            SignatureHelp = null;
            Changed();
            Changed(nameof(HasDocument));
        }
    }

    public bool HasDocument => SelectedDocument is not null;
    public bool HasDirtyDocuments => Documents.Any(value => value.IsDirty);
    public PapyrusSignatureHelp? SignatureHelp
    {
        get => _signatureHelp;
        private set { _signatureHelp = value; Changed(); Changed(nameof(SignatureText)); }
    }
    public string SignatureText => SignatureHelp is null
        ? string.Empty
        : string.Join(Environment.NewLine, SignatureHelp.Candidates.Select(value =>
            value.Signature + $"  [argument {SignatureHelp.ActiveArgument + 1}]"));

    public async Task AttachProjectAsync(
        PluginBenchProject? project,
        CancellationToken cancellationToken = default)
    {
        CancelPending();
        Documents.Clear();
        Scripts.Clear();
        SelectedDocument = null;
        _workspace = project is null ? null : new SkyrimScribeWorkspaceService(project);
        CanAuthor = project?.IsAuthoringAllowed == true;
        Changed(nameof(CanAuthor));
        Changed(nameof(HasProject));
        if (_workspace is null)
        {
            Status = "Open a PluginBench project to use Scribe.";
            _language.UpdateWorkspaceIndex(PapyrusWorkspaceIndex.Empty);
            IntelligenceStatus = "Intelligence unavailable";
            return;
        }
        try
        {
            foreach (var script in await _workspace.EnumerateAsync(cancellationToken))
                Scripts.Add(script);
            Status = CanAuthor
                ? $"Scribe workspace ready — {Scripts.Count} script(s)"
                : "PluginBench baseline is not authoring-ready; Scribe is read-only.";
            await RefreshIntelligenceAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            Status = "Scribe workspace could not be loaded: " + exception.Message;
        }
    }

    public async Task<ScribeDocumentViewData?> NewAsync(string scriptName)
    {
        if (!CanAuthor || _workspace is null) return null;
        SkyrimScribeWorkspaceService.ValidateName(scriptName);
        if (Scripts.Any(value => value.ScriptName.Equals(scriptName,
                StringComparison.OrdinalIgnoreCase))
            || Documents.Any(value => value.ScriptName.Equals(scriptName,
                StringComparison.OrdinalIgnoreCase)))
            throw new PluginBenchException(
                $"Scribe script '{scriptName}' already exists.");
        var path = Path.Combine(_workspace.RootDirectory, scriptName + ".psc");
        var document = new ScribeDocumentViewData(
            scriptName, path,
            $"Scriptname {scriptName} extends Quest{Environment.NewLine}{Environment.NewLine}",
            isNew: true);
        Documents.Add(document);
        SelectedDocument = document;
        await AnalyzeNowAsync(document);
        ScheduleIntelligenceRefresh();
        return document;
    }

    public async Task<ScribeDocumentViewData> OpenAsync(
        SkyrimScribeScript script)
    {
        var existing = Documents.FirstOrDefault(value =>
            value.ScriptName.Equals(script.ScriptName,
                StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            SelectedDocument = existing;
            return existing;
        }
        var document = new ScribeDocumentViewData(
            script.ScriptName, script.Path, script.Text, isNew: !script.IsVisible,
            script.RecoveryState == SkyrimScribeRecoveryState.Available
                ? script.RecoveryText : null);
        Documents.Add(document);
        SelectedDocument = document;
        await AnalyzeNowAsync(document);
        return document;
    }

    public void UpdateText(ScribeDocumentViewData document, string text)
    {
        document.Text = text;
        ScheduleAnalysis(document);
        ScheduleRecovery(document);
        ScheduleIntelligenceRefresh();
    }

    public async Task SaveAsync(
        ScribeDocumentViewData document,
        CancellationToken cancellationToken = default)
    {
        if (!CanAuthor || _workspace is null) return;
        var analysis = await AnalyzeNowAsync(document, cancellationToken);
        var header = analysis.SyntaxTree.Root.DescendantsAndSelf().SingleOrDefault(
            value => value.Kind == PapyrusSyntaxKind.ScriptHeader);
        if (header?.Name is null)
            throw new PluginBenchException(
                "Scribe cannot save until the source has exactly one Scriptname declaration.");
        var previousScriptName = document.ScriptName;
        var saveName = document.IsNew ? header.Name : document.ScriptName;
        if (document.IsNew)
        {
            SkyrimScribeWorkspaceService.ValidateName(saveName);
            if (Scripts.Any(value => value.ScriptName.Equals(saveName,
                    StringComparison.OrdinalIgnoreCase))
                || Documents.Any(value => !ReferenceEquals(value, document)
                    && value.ScriptName.Equals(saveName,
                        StringComparison.OrdinalIgnoreCase)))
                throw new PluginBenchException(
                    $"Scribe script '{saveName}' already exists.");
        }
        var saved = await _workspace.SaveAsync(
            saveName, header.Name, document.Text, cancellationToken);
        if (!previousScriptName.Equals(saved.ScriptName,
                StringComparison.OrdinalIgnoreCase))
            await _workspace.DiscardRecoveryAsync(
                previousScriptName, cancellationToken);
        document.AdoptWorkspaceName(saved.ScriptName, saved.Path);
        document.MarkSaved();
        var existing = Scripts.FirstOrDefault(value => value.ScriptName.Equals(
            saved.ScriptName, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) Scripts[Scripts.IndexOf(existing)] = saved;
        else Scripts.Add(saved);
        await AnalyzeNowAsync(document, cancellationToken);
        await RefreshIntelligenceAsync(cancellationToken);
        Status = $"Saved {saved.ScriptName}.psc";
    }

    public async Task SaveAllAsync(
        CancellationToken cancellationToken = default)
    {
        foreach (var document in Documents.Where(value => value.IsDirty).ToArray())
            await SaveAsync(document, cancellationToken);
    }

    public async Task DeleteAsync(
        SkyrimScribeScript script,
        CancellationToken cancellationToken = default)
    {
        if (!CanAuthor || _workspace is null) return;
        await _workspace.DeleteAsync(script.ScriptName, cancellationToken);
        Scripts.Remove(script);
        var open = Documents.FirstOrDefault(value => value.ScriptName.Equals(
            script.ScriptName, StringComparison.OrdinalIgnoreCase));
        if (open is not null) Documents.Remove(open);
        if (ReferenceEquals(SelectedDocument, open))
            SelectedDocument = Documents.LastOrDefault();
        await RefreshIntelligenceAsync(cancellationToken);
    }

    public async Task<SkyrimScribeScript?> RenameAsync(
        SkyrimScribeScript script,
        string newScriptName,
        CancellationToken cancellationToken = default)
    {
        if (!CanAuthor || _workspace is null) return null;
        var open = Documents.FirstOrDefault(value => value.ScriptName.Equals(
            script.ScriptName, StringComparison.OrdinalIgnoreCase));
        var wasSelected = ReferenceEquals(SelectedDocument, open);
        var renamed = await _workspace.RenameAsync(
            script.ScriptName, newScriptName, open?.Text, cancellationToken);
        var index = Scripts.IndexOf(script);
        if (index >= 0) Scripts[index] = renamed;
        if (open is not null)
        {
            Cancel(_analysisCancellation, open);
            Cancel(_recoveryCancellation, open);
            Documents.Remove(open);
            var replacement = new ScribeDocumentViewData(
                renamed.ScriptName, renamed.Path, renamed.Text, isNew: false);
            Documents.Add(replacement);
            if (wasSelected) SelectedDocument = replacement;
            await AnalyzeNowAsync(replacement, cancellationToken);
        }
        await RefreshIntelligenceAsync(cancellationToken);
        Status = $"Renamed {script.ScriptName}.psc to {renamed.ScriptName}.psc";
        return renamed;
    }

    public async Task RestoreRecoveryAsync(ScribeDocumentViewData document)
    {
        if (_workspace is null) return;
        var recoveryText = await _workspace.ReadRecoveryAsync(document.ScriptName);
        if (recoveryText is null) return;
        UpdateText(document, recoveryText);
        document.MarkRecovery(true);
    }

    public async Task DiscardRecoveryAsync(ScribeDocumentViewData document)
    {
        if (_workspace is null) return;
        await _workspace.DiscardRecoveryAsync(document.ScriptName);
        document.MarkRecovery(false);
    }

    public async Task<SkyrimPapyrusCompilerResult?> VerifyAsync(
        ScribeDocumentViewData document,
        CancellationToken cancellationToken = default)
    {
        if (_workspace is null) return null;
        IsBusy = true;
        try
        {
            var result = await _compiler.VerifyAsync(
                _workspace,
                new SkyrimPapyrusCompilerSettings(
                    _settings.PapyrusCompilerPath,
                    _settings.PapyrusFlagsPath,
                    _settings.PapyrusCompilerImportDirectories,
                    TimeSpan.FromSeconds(_settings.PapyrusCompilerTimeoutSeconds)),
                document.ScriptName,
                document.Text,
                cancellationToken);
            if (result.Succeeded) document.MarkVerified(result.SourceSha256);
            else document.VerificationStatus = result.IsConfigured
                ? "Compiler verification failed"
                : "Internally analyzed — not compiler verified";
            Status = result.Succeeded
                ? $"Compiler verified {document.ScriptName}.psc"
                : string.Join(Environment.NewLine,
                    result.Diagnostics.Select(value => value.Message));
            return result;
        }
        finally { IsBusy = false; }
    }

    public Task<PapyrusCompletionResult> CompleteAsync(
        ScribeDocumentViewData document,
        int cursorOffset,
        bool isExplicit = false,
        CancellationToken cancellationToken = default) =>
        _language.CompleteAsync(
            new PapyrusCompletionRequest(document.Snapshot(), cursorOffset,
                isExplicit),
            cancellationToken);

    public async Task RefreshIntelligenceAsync(
        CancellationToken cancellationToken = default)
    {
        if (_workspace is null) return;
        _indexCancellation?.Cancel();
        _indexCancellation?.Dispose();
        var local = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        _indexCancellation = local;
        var requestedGeneration = Interlocked.Increment(ref _indexGeneration);
        IntelligenceStatus = "Indexing Papyrus sources…";
        var previous = _language.WorkspaceIndex;
        _language.UpdateWorkspaceIndex(new PapyrusWorkspaceIndex(
            requestedGeneration,
            PapyrusWorkspaceIndexState.Indexing,
            previous.Scripts,
            previous.Diagnostics));
        Changed(nameof(IntelligenceGeneration));
        try
        {
            var overlays = Documents.ToDictionary(
                value => Path.GetFullPath(value.Path),
                value => value.Text,
                StringComparer.OrdinalIgnoreCase);
            var index = await _workspaceIndexer.BuildAsync(
                requestedGeneration,
                _workspace.RootDirectory,
                _settings.PapyrusSourceDirectories,
                overlays,
                local.Token);
            if (!ReferenceEquals(_indexCancellation, local)
                || requestedGeneration != _indexGeneration) return;
            _language.UpdateWorkspaceIndex(index);
            IntelligenceStatus = index.State == PapyrusWorkspaceIndexState.Partial
                ? $"Partial intelligence — {index.Scripts.Count} scripts, "
                    + $"{index.Diagnostics.Count} source issue(s)"
                : $"Intelligence ready — {index.Scripts.Count} scripts"
                    + (_catalog is null ? "; catalog unavailable" : string.Empty);
            Changed(nameof(IntelligenceGeneration));
            foreach (var document in Documents.ToArray())
                await AnalyzeNowAsync(document, local.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException)
        {
            IntelligenceStatus = "Partial intelligence — " + exception.Message;
        }
    }

    public async Task UpdateSignatureHelpAsync(
        ScribeDocumentViewData document,
        int cursorOffset,
        CancellationToken cancellationToken = default)
    {
        var version = document.Version;
        var value = await _language.GetSignatureHelpAsync(
            document.Snapshot(), cursorOffset, cancellationToken);
        if (document.Version == version) SignatureHelp = value;
    }

    public Task<PapyrusHoverResult?> HoverAsync(
        ScribeDocumentViewData document,
        int offset,
        CancellationToken cancellationToken = default) =>
        _language.GetHoverAsync(document.Snapshot(), offset, cancellationToken);

    public async Task<PapyrusDocumentAnalysis> AnalyzeNowAsync(
        ScribeDocumentViewData document,
        CancellationToken cancellationToken = default)
    {
        var snapshot = document.Snapshot();
        var result = await _language.AnalyzeAsync(snapshot, cancellationToken);
        if (document.Version == snapshot.Version
            && result.WorkspaceGeneration == IntelligenceGeneration)
            document.Analysis = result;
        return result;
    }

    private void ScheduleAnalysis(ScribeDocumentViewData document)
    {
        Cancel(_analysisCancellation, document);
        var cancellation = new CancellationTokenSource();
        _analysisCancellation[document] = cancellation;
        _ = RunAsync();
        async Task RunAsync()
        {
            try
            {
                await Task.Delay(250, cancellation.Token);
                await AnalyzeNowAsync(document, cancellation.Token);
            }
            catch (OperationCanceledException) { }
        }
    }

    private void ScheduleRecovery(ScribeDocumentViewData document)
    {
        if (_workspace is null || !CanAuthor) return;
        Cancel(_recoveryCancellation, document);
        var cancellation = new CancellationTokenSource();
        _recoveryCancellation[document] = cancellation;
        _ = RunAsync();
        async Task RunAsync()
        {
            try
            {
                await Task.Delay(650, cancellation.Token);
                await _workspace.WriteRecoveryAsync(
                    document.ScriptName, document.Text, cancellation.Token);
                document.MarkRecovery(true);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception) { Status = "Recovery save failed: " + exception.Message; }
        }
    }

    private void ScheduleIntelligenceRefresh()
    {
        if (_workspace is null) return;
        _indexCancellation?.Cancel();
        _indexCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _indexCancellation = cancellation;
        _ = RunAsync();
        async Task RunAsync()
        {
            try
            {
                await Task.Delay(125, cancellation.Token);
                if (ReferenceEquals(_indexCancellation, cancellation))
                    _indexCancellation = null;
                await RefreshIntelligenceAsync(cancellation.Token);
            }
            catch (OperationCanceledException) { }
        }
    }

    private static void Cancel(
        IDictionary<ScribeDocumentViewData, CancellationTokenSource> values,
        ScribeDocumentViewData document)
    {
        if (!values.Remove(document, out var previous)) return;
        previous.Cancel();
        previous.Dispose();
    }

    private void CancelPending()
    {
        foreach (var value in _analysisCancellation.Values
                     .Concat(_recoveryCancellation.Values))
        {
            value.Cancel();
            value.Dispose();
        }
        _analysisCancellation.Clear();
        _recoveryCancellation.Clear();
        _indexCancellation?.Cancel();
        _indexCancellation?.Dispose();
        _indexCancellation = null;
    }

    public void Dispose() => CancelPending();

    internal void ReportPresentationStatus(string status) => Status = status;

    private void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
