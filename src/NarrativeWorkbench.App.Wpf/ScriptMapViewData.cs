using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public sealed class ScriptMapViewData : INotifyPropertyChanged
{
    private ScriptMapNodeViewData? _selectedNode;
    private readonly Dictionary<string, SkyrimPapyrusSourceAnalysis>
        _analysisByScript = new(StringComparer.OrdinalIgnoreCase);
    private IPapyrusKnowledgeRuntime? _knowledgeRuntime;

    public ScriptMapViewData(SkyrimScriptMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        Map = map;
        Nodes = BuildNodes(map);
        var byId = Nodes.ToDictionary(
            node => node.Identifier,
            StringComparer.Ordinal);
        Connections = map.Relationships
            .Where(relationship =>
                byId.ContainsKey(relationship.SourceIdentifier)
                && byId.ContainsKey(relationship.TargetIdentifier))
            .Select(relationship => new ScriptMapConnectionViewData(
                relationship,
                byId[relationship.SourceIdentifier],
                byId[relationship.TargetIdentifier]))
            .ToArray();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SkyrimScriptMap Map { get; }

    public IReadOnlyList<ScriptMapNodeViewData> Nodes { get; }

    public IReadOnlyList<ScriptMapConnectionViewData> Connections { get; }

    public ScriptMapNodeViewData? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (ReferenceEquals(_selectedNode, value))
            {
                return;
            }

            _selectedNode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanOpenSource));
            OnPropertyChanged(nameof(SelectedMetadata));
            OnPropertyChanged(nameof(SelectedSourceRecords));
            OnPropertyChanged(nameof(SelectedIncoming));
            OnPropertyChanged(nameof(SelectedOutgoing));
            OnPropertyChanged(nameof(SelectedSourceAnalysis));
            OnPropertyChanged(nameof(HasSelectedSourceAnalysis));
            OnPropertyChanged(nameof(SelectedSourceAnalysisCalls));
            OnPropertyChanged(nameof(SelectedSourceAnalysisDiagnostics));
        }
    }

    public bool CanOpenSource =>
        SelectedNode?.Node.ScriptName is not null;

    public ScriptMapNodeViewData? FindOwnerBySourceIdentity(
        string sourceIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        return Nodes.FirstOrDefault(node =>
            node.Node.Kind == SkyrimScriptMapNodeKind.RecordOwner
            && node.Node.SourceIdentities.Any(identity =>
                identity.Identifier == sourceIdentity));
    }

    public void MarkSourceState(
        string scriptName,
        SkyrimScriptSourceState state)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptName);
        foreach (var node in Nodes.Where(node =>
                     string.Equals(
                         node.Node.ScriptName,
                         scriptName,
                         StringComparison.OrdinalIgnoreCase)))
        {
            node.SetSourceState(state);
        }
    }

    public void SetSourceAnalysis(SkyrimPapyrusSourceAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        _analysisByScript[analysis.ScriptName] = analysis;
        if (string.Equals(
                SelectedNode?.Node.ScriptName,
                analysis.ScriptName,
                StringComparison.OrdinalIgnoreCase))
        {
            OnPropertyChanged(nameof(SelectedSourceAnalysis));
            OnPropertyChanged(nameof(HasSelectedSourceAnalysis));
            OnPropertyChanged(nameof(SelectedSourceAnalysisCalls));
            OnPropertyChanged(nameof(SelectedSourceAnalysisDiagnostics));
        }
    }

    public void SetKnowledgeRuntime(IPapyrusKnowledgeRuntime? runtime)
    {
        if (ReferenceEquals(_knowledgeRuntime, runtime)) return;
        _knowledgeRuntime = runtime;
        OnPropertyChanged(nameof(SelectedSourceAnalysisCalls));
        OnPropertyChanged(nameof(KnowledgeStatus));
    }

    public SkyrimPapyrusSourceAnalysis? SelectedSourceAnalysis =>
        SelectedNode?.Node.ScriptName is { } name
        && _analysisByScript.TryGetValue(name, out var analysis)
            ? analysis
            : null;

    public bool HasSelectedSourceAnalysis => SelectedSourceAnalysis is not null;

    public IReadOnlyList<ScriptMapCallKnowledgeViewData> SelectedSourceAnalysisCalls =>
        SelectedSourceAnalysis?.Calls.Select(BuildCallKnowledge).ToArray()
        ?? [];

    public string KnowledgeStatus => _knowledgeRuntime is null
        ? "Papyrus definitions are unavailable; source analysis remains usable."
        : "Resolved calls use the shared session Papyrus Knowledge Library.";

    private ScriptMapCallKnowledgeViewData BuildCallKnowledge(
        SkyrimPapyrusCallEvidence call)
    {
        PapyrusKnowledgeRuntimeEntry? entry = null;
        var resolved = call.KnowledgeIdentity is not null
            && _knowledgeRuntime?.TryGetByIdentity(call.KnowledgeIdentity, out entry) == true;
        return new ScriptMapCallKnowledgeViewData(
            call.SourceOrder,
            call.DisplayExpression,
            call.ResolutionState.ToString(),
            call.ResolvedSignature,
            resolved ? entry!.DefinitionSummary : null,
            resolved ? PapyrusLibraryDisplayText.Label(entry!.DefinitionCompleteness) : null,
            resolved ? entry!.RuntimeSource.DisplayLabel : null,
            resolved ? PapyrusLibraryDisplayText.Label(entry!.DefinitionEvidence) : null,
            call.Diagnostic,
            resolved);
    }

    public IReadOnlyList<string> SelectedSourceAnalysisDiagnostics =>
        SelectedSourceAnalysis?.Diagnostics ?? [];

    public string Summary
    {
        get
        {
            var scripts = Nodes.Count(
                node => node.Node.Kind == SkyrimScriptMapNodeKind.Script);
            var fragments = Nodes.Count(
                node => node.Node.Kind == SkyrimScriptMapNodeKind.Fragment);
            return $"{scripts} script(s) | {fragments} fragment(s) | "
                + "VMAD attachment map";
        }
    }

    public IReadOnlyList<string> SelectedMetadata =>
        SelectedNode?.Node.Metadata
            .Select(metadataField => $"{metadataField.Key}: {metadataField.Value}")
            .ToArray()
        ?? [];

    public IReadOnlyList<string> SelectedSourceRecords =>
        SelectedNode?.Node.SourceIdentities
            .Select(identity =>
                $"{identity.Identifier} [{identity.SourcePlugin}; "
                + $"{identity.Scope}]")
            .ToArray()
        ?? [];

    public IReadOnlyList<string> SelectedIncoming =>
        RelationshipLabels(Map.GetIncoming(
            SelectedNode?.Identifier ?? string.Empty));

    public IReadOnlyList<string> SelectedOutgoing =>
        RelationshipLabels(Map.GetOutgoing(
            SelectedNode?.Identifier ?? string.Empty));

    private IReadOnlyList<string> RelationshipLabels(
        IEnumerable<SkyrimScriptMapRelationship> relationships) =>
        relationships.Select(relationship =>
            $"{Map.FindNode(relationship.SourceIdentifier)?.DisplayLabel
                ?? relationship.SourceIdentifier} "
            + $"{relationship.Kind} "
            + $"{Map.FindNode(relationship.TargetIdentifier)?.DisplayLabel
                ?? relationship.TargetIdentifier}")
        .ToArray();

    private static IReadOnlyList<ScriptMapNodeViewData> BuildNodes(
        SkyrimScriptMap map)
    {
        var nodes = new List<ScriptMapNodeViewData>();
        var columns = new[]
        {
            SkyrimScriptMapNodeKind.RecordOwner,
            SkyrimScriptMapNodeKind.Script,
            SkyrimScriptMapNodeKind.Fragment,
        };
        for (var column = 0; column < columns.Length; column++)
        {
            var ordered = map.Nodes
                .Where(node => node.Kind == columns[column])
                .OrderBy(node => node.DisplayLabel, StringComparer.OrdinalIgnoreCase)
                .ThenBy(node => node.Identifier, StringComparer.Ordinal)
                .ToArray();
            for (var row = 0; row < ordered.Length; row++)
            {
                nodes.Add(new ScriptMapNodeViewData(
                    ordered[row],
                    new Point(column * 320, row * 132)));
            }
        }

        return nodes;
    }

    private void OnPropertyChanged(
        [CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
}

public sealed record ScriptMapCallKnowledgeViewData(
    int SourceOrder,
    string DisplayExpression,
    string ResolutionLabel,
    string? ResolvedSignature,
    string? DefinitionSummary,
    string? DefinitionCompleteness,
    string? RuntimeSource,
    string? DefinitionEvidence,
    string? Diagnostic,
    bool HasDefinition)
{
    public string Header => $"{DisplayExpression} [{ResolutionLabel}]"
        + (ResolvedSignature is null ? string.Empty : $" | {ResolvedSignature}");

    public string DefinitionStatus => HasDefinition
        ? $"{DefinitionCompleteness} | {RuntimeSource} | {DefinitionEvidence}"
        : "No exact Knowledge definition resolved.";
}

public sealed class ScriptMapNodeViewData : INotifyPropertyChanged
{
    private Point _anchor;
    private SkyrimScriptSourceState _sourceState;

    public ScriptMapNodeViewData(
        SkyrimScriptMapNode node,
        Point location)
    {
        ArgumentNullException.ThrowIfNull(node);
        Node = node;
        Location = location;
        _sourceState = node.SourceState;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SkyrimScriptMapNode Node { get; }

    public string Identifier => Node.Identifier;

    public string DisplayLabel => Node.DisplayLabel;

    public string KindLabel => Node.Kind switch
    {
        SkyrimScriptMapNodeKind.RecordOwner => "Source Record",
        SkyrimScriptMapNodeKind.Script => "Attached Script",
        SkyrimScriptMapNodeKind.Fragment => "Fragment",
        _ => Node.Kind.ToString(),
    };

    public string SourceStatus => _sourceState switch
    {
        SkyrimScriptSourceState.MetadataOnly => "Source not checked",
        SkyrimScriptSourceState.SourceResolved => "Source resolved",
        SkyrimScriptSourceState.SourceMissing => "Source missing",
        SkyrimScriptSourceState.SourceAmbiguous => "Source ambiguous",
        SkyrimScriptSourceState.SourceUnreadable => "Source unreadable",
        SkyrimScriptSourceState.CompiledOnly => "Compiled only",
        SkyrimScriptSourceState.DraftModified => "Modified in draft",
        _ => _sourceState.ToString(),
    };

    public Point Location { get; set; }

    public Point Anchor
    {
        get => _anchor;
        set => _anchor = value;
    }

    public Geometry IconGeometry =>
        Application.Current.TryFindResource(
            Node.Kind == SkyrimScriptMapNodeKind.RecordOwner
                ? "Icon.Quest"
                : "Icon.Script") as Geometry
        ?? Geometry.Empty;

    public Brush CategoryBrush =>
        Application.Current.TryFindResource(
            Node.Kind == SkyrimScriptMapNodeKind.RecordOwner
                ? "Brush.Category.Quest"
                : "Brush.Category.Script") as Brush
        ?? Brushes.White;

    public void SetSourceState(SkyrimScriptSourceState state)
    {
        if (_sourceState == state)
        {
            return;
        }

        _sourceState = state;
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(nameof(SourceStatus)));
    }
}

public sealed record ScriptMapConnectionViewData(
    SkyrimScriptMapRelationship Relationship,
    ScriptMapNodeViewData Source,
    ScriptMapNodeViewData Target)
{
    public Brush ConnectionBrush =>
        Application.Current.TryFindResource("Brush.Border") as Brush
        ?? Brushes.Gray;
}
