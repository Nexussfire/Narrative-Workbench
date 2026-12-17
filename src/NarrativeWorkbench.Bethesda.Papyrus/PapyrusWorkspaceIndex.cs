namespace NarrativeWorkbench.Bethesda.Papyrus;

public enum PapyrusWorkspaceSourceKind
{
    Scribe,
    ConfiguredSource,
}

public enum PapyrusWorkspaceIndexState
{
    Empty,
    Indexing,
    Ready,
    Partial,
}

public sealed record PapyrusWorkspaceMember(
    string Name,
    string? Type,
    PapyrusSyntaxKind Kind,
    IReadOnlyList<PapyrusDocumentSymbol> Parameters,
    IReadOnlyList<string> Modifiers,
    string? StateName = null);

public sealed record PapyrusWorkspaceScript(
    string Name,
    string Path,
    PapyrusWorkspaceSourceKind SourceKind,
    string? BaseScript,
    IReadOnlyList<string> Imports,
    IReadOnlyList<PapyrusWorkspaceMember> Members,
    IReadOnlyList<PapyrusDiagnostic> Diagnostics);

public sealed record PapyrusWorkspaceIndexDiagnostic(
    string Path,
    string Message);

/// <summary>
/// Immutable, transient view of Papyrus declarations available to one Scribe
/// project. Duplicate script names intentionally remain multiple candidates.
/// </summary>
public sealed class PapyrusWorkspaceIndex
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<PapyrusWorkspaceScript>>
        _scriptsByName;

    public PapyrusWorkspaceIndex(
        long generation,
        PapyrusWorkspaceIndexState state,
        IEnumerable<PapyrusWorkspaceScript> scripts,
        IEnumerable<PapyrusWorkspaceIndexDiagnostic>? diagnostics = null)
    {
        Generation = generation;
        State = state;
        Scripts = Array.AsReadOnly(scripts
            .OrderBy(value => value.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray());
        Diagnostics = Array.AsReadOnly((diagnostics ?? []).ToArray());
        _scriptsByName = Scripts.GroupBy(value => value.Name,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                value => value.Key,
                value => (IReadOnlyList<PapyrusWorkspaceScript>)Array.AsReadOnly(
                    value.ToArray()),
                StringComparer.OrdinalIgnoreCase);
    }

    public long Generation { get; }
    public PapyrusWorkspaceIndexState State { get; }
    public IReadOnlyList<PapyrusWorkspaceScript> Scripts { get; }
    public IReadOnlyList<PapyrusWorkspaceIndexDiagnostic> Diagnostics { get; }
    public bool IsPartial => State is PapyrusWorkspaceIndexState.Indexing
        or PapyrusWorkspaceIndexState.Partial;

    public IReadOnlyList<PapyrusWorkspaceScript> FindScripts(string name) =>
        _scriptsByName.TryGetValue(TrimArray(name), out var scripts) ? scripts : [];

    public bool TryGetUniqueScript(
        string name,
        out PapyrusWorkspaceScript? script)
    {
        var candidates = FindScripts(name);
        script = candidates.Count == 1 ? candidates[0] : null;
        return script is not null;
    }

    public static PapyrusWorkspaceIndex Empty { get; } = new(
        0, PapyrusWorkspaceIndexState.Empty, []);

    private static string TrimArray(string value) => value.EndsWith("[]",
        StringComparison.Ordinal) ? value[..^2] : value;
}

public sealed class PapyrusWorkspaceIndexer
{
    private readonly PapyrusParser _parser;

    public PapyrusWorkspaceIndexer(PapyrusParser? parser = null) =>
        _parser = parser ?? new PapyrusParser();

    public Task<PapyrusWorkspaceIndex> BuildAsync(
        long generation,
        string? scribeDirectory,
        IEnumerable<string> configuredDirectories,
        IReadOnlyDictionary<string, string>? documentOverlays = null,
        CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        var paths = new Dictionary<string, PapyrusWorkspaceSourceKind>(
            StringComparer.OrdinalIgnoreCase);
        var diagnostics = new List<PapyrusWorkspaceIndexDiagnostic>();
        AddDirectory(scribeDirectory, PapyrusWorkspaceSourceKind.Scribe, paths);
        foreach (var directory in configuredDirectories)
        {
            if (!Directory.Exists(directory))
                diagnostics.Add(new(directory,
                    "Configured Papyrus source directory is missing."));
            else
                AddDirectory(directory, PapyrusWorkspaceSourceKind.ConfiguredSource,
                    paths);
        }

        var scripts = new List<PapyrusWorkspaceScript>();
        foreach (var pair in paths.OrderBy(value => value.Key,
                     StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var text = documentOverlays is not null
                    && documentOverlays.TryGetValue(pair.Key, out var overlay)
                        ? overlay
                        : await File.ReadAllTextAsync(pair.Key, cancellationToken);
                var parsed = _parser.Parse(text);
                var header = parsed.Tree.Root.Children.FirstOrDefault(value =>
                    value.Kind == PapyrusSyntaxKind.ScriptHeader);
                if (header?.Name is null)
                {
                    diagnostics.Add(new(pair.Key,
                        "Source has no readable Scriptname declaration."));
                    continue;
                }
                scripts.Add(new PapyrusWorkspaceScript(
                    header.Name,
                    pair.Key,
                    pair.Value,
                    header.Value,
                    parsed.Tree.Root.Children.Where(value =>
                            value.Kind == PapyrusSyntaxKind.Import && value.Name is not null)
                        .Select(value => value.Name!).ToArray(),
                    ReadMembers(parsed.Tree.Root),
                    parsed.Diagnostics));
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException or ArgumentException
                or NotSupportedException)
            {
                diagnostics.Add(new(pair.Key, exception.Message));
            }
        }

        // Unsaved new documents do not exist on disk yet, but are still part of
        // the active Scribe workspace and must participate in intelligence.
        if (documentOverlays is not null)
        {
            foreach (var overlay in documentOverlays.Where(value =>
                         !paths.ContainsKey(value.Key)).OrderBy(value => value.Key,
                         StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var parsed = _parser.Parse(overlay.Value);
                var header = parsed.Tree.Root.Children.FirstOrDefault(value =>
                    value.Kind == PapyrusSyntaxKind.ScriptHeader);
                if (header?.Name is null) continue;
                scripts.Add(new PapyrusWorkspaceScript(
                    header.Name, overlay.Key, PapyrusWorkspaceSourceKind.Scribe,
                    header.Value,
                    parsed.Tree.Root.Children.Where(value =>
                            value.Kind == PapyrusSyntaxKind.Import && value.Name is not null)
                        .Select(value => value.Name!).ToArray(),
                    ReadMembers(parsed.Tree.Root), parsed.Diagnostics));
            }
        }

        return new PapyrusWorkspaceIndex(generation,
            diagnostics.Count == 0
                ? PapyrusWorkspaceIndexState.Ready
                : PapyrusWorkspaceIndexState.Partial,
            scripts, diagnostics);
    }, cancellationToken);

    private static void AddDirectory(
        string? directory,
        PapyrusWorkspaceSourceKind sourceKind,
        IDictionary<string, PapyrusWorkspaceSourceKind> paths)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            return;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            MatchCasing = MatchCasing.CaseInsensitive,
        };
        foreach (var path in Directory.EnumerateFiles(directory, "*.psc", options))
        {
            var fullPath = Path.GetFullPath(path);
            if (!paths.ContainsKey(fullPath)) paths.Add(fullPath, sourceKind);
        }
    }

    private static IReadOnlyList<PapyrusWorkspaceMember> ReadMembers(
        PapyrusSyntaxNode root)
    {
        var members = new List<PapyrusWorkspaceMember>();
        foreach (var node in root.Children)
        {
            if (node.Kind == PapyrusSyntaxKind.State)
            {
                foreach (var stateMember in node.Children.Where(IsMember))
                    members.Add(ToMember(stateMember, node.Name));
            }
            else if (IsMember(node)) members.Add(ToMember(node, null));
        }
        return Array.AsReadOnly(members.ToArray());
    }

    private static bool IsMember(PapyrusSyntaxNode node) => node.Kind is
        PapyrusSyntaxKind.Function or PapyrusSyntaxKind.Event
        or PapyrusSyntaxKind.Property;

    private static PapyrusWorkspaceMember ToMember(
        PapyrusSyntaxNode node,
        string? stateName) => new(
        node.Name!, node.Value, node.Kind,
        node.Children.Where(value => value.Kind == PapyrusSyntaxKind.Parameter)
            .Select(value => new PapyrusDocumentSymbol(
                value.Name!, value.Value, value.Kind, value.Span,
                PapyrusSymbolSource.Lexical, node.Name)).ToArray(),
        node.Modifiers, stateName);
}
