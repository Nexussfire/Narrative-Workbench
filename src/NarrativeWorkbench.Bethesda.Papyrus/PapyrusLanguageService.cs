namespace NarrativeWorkbench.Bethesda.Papyrus;

public sealed record PapyrusDocumentSnapshot(
    string Text,
    long Version,
    string? Path = null,
    PapyrusDialect Dialect = PapyrusDialect.SkyrimSpecialEdition);

public enum PapyrusSymbolSource
{
    Lexical,
    CurrentScript,
    Imported,
    Inherited,
    GlobalCatalog,
    Catalog,
}

public sealed record PapyrusDocumentSymbol(
    string Name,
    string? Type,
    PapyrusSyntaxKind Kind,
    PapyrusTextSpan Span,
    PapyrusSymbolSource Source,
    string? Owner = null);

public sealed record PapyrusDocumentAnalysis(
    PapyrusDocumentSnapshot Snapshot,
    PapyrusSyntaxTree SyntaxTree,
    IReadOnlyList<PapyrusDocumentSymbol> Symbols,
    IReadOnlyList<PapyrusDiagnostic> Diagnostics,
    bool IsComplete,
    long WorkspaceGeneration = 0,
    bool IsPartialIntelligence = false);

public enum PapyrusCompletionKind
{
    Keyword,
    Symbol,
    Function,
    Event,
    Property,
    Snippet,
}

public sealed record PapyrusCompletionItem(
    string DisplayText,
    string InsertText,
    PapyrusCompletionKind Kind,
    int Rank,
    string? Detail = null,
    string? DocumentationIdentity = null,
    bool RequiresExtender = false);

public sealed record PapyrusCompletionRequest(
    PapyrusDocumentSnapshot Snapshot,
    int CursorOffset,
    bool IsExplicit = false);

public sealed record PapyrusCompletionResult(
    long Version,
    int ReplacementOffset,
    int ReplacementLength,
    IReadOnlyList<PapyrusCompletionItem> Items,
    long WorkspaceGeneration = 0,
    bool IsPartialIntelligence = false);

public sealed record PapyrusSignatureParameter(
    string Name,
    string Type,
    string? DefaultValue);

public sealed record PapyrusSignatureCandidate(
    string Owner,
    string Signature,
    string? ReturnType,
    IReadOnlyList<PapyrusSignatureParameter> Parameters,
    string? DocumentationIdentity);

public sealed record PapyrusSignatureHelp(
    long Version,
    int ActiveArgument,
    IReadOnlyList<PapyrusSignatureCandidate> Candidates);

public sealed record PapyrusHoverResult(
    long Version,
    PapyrusTextSpan Span,
    string Title,
    string Declaration,
    string? Documentation,
    string? Provenance,
    string? RuntimeRequirement);

public sealed record PapyrusSnippet(
    string Name,
    string Description,
    string Text,
    IReadOnlyList<int> TabStops);

public sealed record PapyrusObservedExample(
    string QualifiedName,
    string Summary,
    string Evidence,
    bool IsInsertable = false);

public sealed class PapyrusLanguageService
{
    private sealed record CallableParameter(
        string Name,
        string Type,
        string? DefaultValue);

    private sealed record OwnedCallableCandidate(
        string Owner,
        string Signature,
        bool IsGlobal,
        bool HasExactDeclaration,
        IReadOnlyList<CallableParameter> Parameters,
        string? DocumentationIdentity,
        string? Evidence);

    private static readonly string[] Keywords =
    [
        "Scriptname", "Extends", "Import", "Property", "Auto",
        "AutoReadOnly", "Conditional", "Function", "EndFunction",
        "Event", "EndEvent", "State", "EndState", "If", "ElseIf",
        "Else", "EndIf", "While", "EndWhile", "Return", "As", "New",
        "True", "False", "None", "Self", "Parent",
    ];

    private static readonly IReadOnlyList<PapyrusSnippet> BuiltInSnippets =
        Array.AsReadOnly(new[]
        {
            new PapyrusSnippet("script", "Skyrim script declaration",
                "Scriptname NewScript extends Quest\n\n", [11, 29]),
            new PapyrusSnippet("property", "Auto property",
                "ObjectReference Property Target Auto", [0, 25]),
            new PapyrusSnippet("function", "Function block",
                "Function Name()\n  \nEndFunction", [9, 18]),
            new PapyrusSnippet("event", "Event block",
                "Event OnInit()\n  \nEndEvent", [6, 17]),
            new PapyrusSnippet("state", "State block",
                "State Name\n  \nEndState", [6, 13]),
            new PapyrusSnippet("if", "Conditional block",
                "If condition\n  \nEndIf", [3, 15]),
            new PapyrusSnippet("while", "While loop",
                "While condition\n  \nEndWhile", [6, 18]),
            new PapyrusSnippet("array", "Create a Papyrus array",
                "Type[] values = new Type[10]", [0, 7, 20, 25]),
        });

    private readonly PapyrusParser _parser;
    private readonly PapyrusCatalog? _catalog;
    private readonly IPapyrusKnowledgeRuntime? _knowledge;
    private readonly object _cacheGate = new();
    private PapyrusWorkspaceIndex _workspaceIndex = PapyrusWorkspaceIndex.Empty;
    private PapyrusDocumentAnalysis? _cachedAnalysis;

    public PapyrusLanguageService(
        PapyrusCatalog? catalog = null,
        IPapyrusKnowledgeRuntime? knowledge = null,
        PapyrusParser? parser = null)
    {
        _catalog = catalog;
        _knowledge = knowledge;
        _parser = parser ?? new PapyrusParser();
    }

    public IReadOnlyList<PapyrusSnippet> Snippets => BuiltInSnippets;

    public PapyrusWorkspaceIndex WorkspaceIndex => _workspaceIndex;

    public void UpdateWorkspaceIndex(PapyrusWorkspaceIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        lock (_cacheGate)
        {
            _workspaceIndex = index;
            _cachedAnalysis = null;
        }
    }

    public Task<PapyrusDocumentAnalysis> AnalyzeAsync(
        PapyrusDocumentSnapshot snapshot,
        CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        PapyrusWorkspaceIndex workspace;
        lock (_cacheGate)
        {
            workspace = _workspaceIndex;
            if (_cachedAnalysis is { } cached
                && cached.Snapshot.Version == snapshot.Version
                && string.Equals(cached.Snapshot.Path, snapshot.Path,
                    StringComparison.OrdinalIgnoreCase)
                && string.Equals(cached.Snapshot.Text, snapshot.Text,
                    StringComparison.Ordinal)
                && cached.WorkspaceGeneration == workspace.Generation)
                return cached;
        }
        var parsed = _parser.Parse(snapshot.Text, snapshot.Dialect);
        var nodes = parsed.Tree.Root.DescendantsAndSelf().ToArray();
        var symbols = CollectSymbols(parsed.Tree.Root)
            .OrderBy(symbol => symbol.Span.Start.Offset)
            .ToArray();
        var diagnostics = parsed.Diagnostics.ToList();
        ValidateHeader(snapshot, nodes, diagnostics);
        ValidateDuplicateDeclarations(symbols, diagnostics);
        ValidateCalls(snapshot, parsed.Tree, symbols, workspace, diagnostics);
        ValidateWorkspaceReferences(parsed.Tree.Root, workspace, diagnostics);
        var result = new PapyrusDocumentAnalysis(
            snapshot,
            parsed.Tree,
            symbols,
            diagnostics.AsReadOnly(),
            diagnostics.All(value => value.Severity != PapyrusDiagnosticSeverity.Error),
            workspace.Generation,
            workspace.IsPartial || _catalog is null);
        lock (_cacheGate)
        {
            if (_workspaceIndex.Generation == workspace.Generation)
                _cachedAnalysis = result;
        }
        return result;
    }, cancellationToken);

    public async Task<PapyrusCompletionResult> CompleteAsync(
        PapyrusCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        var offset = Math.Clamp(request.CursorOffset, 0, request.Snapshot.Text.Length);
        var start = offset;
        while (start > 0 && IsIdentifier(request.Snapshot.Text[start - 1])) start--;
        var prefix = request.Snapshot.Text[start..offset];
        var analysis = await AnalyzeAsync(request.Snapshot, cancellationToken);
        var items = new List<PapyrusCompletionItem>();
        items.AddRange(VisibleSymbols(analysis, offset)
            .Select(symbol => new PapyrusCompletionItem(
                symbol.Name, symbol.Name, CompletionKind(symbol.Kind),
                symbol.Source == PapyrusSymbolSource.Lexical ? 1000 : 900,
                symbol.Type)));

        var receiver = ReceiverBefore(request.Snapshot.Text, start);
        var receiverType = receiver is null ? null
            : ResolveReceiverType(receiver, analysis, offset);
        if (receiverType is not null)
            items.AddRange(WorkspaceMemberItems(receiverType, 875));
        else if (receiver is null)
        {
            items.AddRange(CurrentAndImportedWorkspaceItems(analysis, 825));
            items.AddRange(WorkspaceScriptItems());
        }

        if (receiverType?.EndsWith("[]", StringComparison.Ordinal) == true)
            items.AddRange(ArrayIntrinsicItems());
        if (_catalog is not null)
        {
            if (receiverType is not null && _catalog.TryGetScript(
                    TrimArray(receiverType), out var script) && script is not null)
            {
                items.AddRange(CatalogItems(script, 850));
            }
            else if (receiver is not null && _catalog.TryGetScript(receiver,
                         out script) && script is not null)
            {
                items.AddRange(CatalogItems(script, 850));
            }
            else if (receiver is null)
            {
                var imports = analysis.SyntaxTree.Root.Children.Where(value =>
                        value.Kind == PapyrusSyntaxKind.Import && value.Name is not null)
                    .Select(value => value.Name!).ToHashSet(
                        StringComparer.OrdinalIgnoreCase);
                items.AddRange(_catalog.Scripts.Values.SelectMany(scriptValue =>
                    scriptValue.FunctionDeclarations.Where(value => value.IsGlobal)
                        .Select(value => imports.Contains(scriptValue.Name)
                            ? CatalogItem(scriptValue, value, 650)
                            : QualifiedCatalogItem(scriptValue, value, 650))));
            }
        }

        if (receiver is null)
        {
            items.AddRange(Keywords.Select(value => new PapyrusCompletionItem(
                value, value, PapyrusCompletionKind.Keyword, 500)));
            items.AddRange(BuiltInSnippets.Select(value => new PapyrusCompletionItem(
                value.Name, value.Text, PapyrusCompletionKind.Snippet, 450,
                value.Description)));
        }
        var filtered = items
            .Where(value => request.IsExplicit || prefix.Length == 0
                || MatchesCompletionPrefix(value.DisplayText, prefix))
            .GroupBy(value => value.DisplayText, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(value => value.Rank).First())
            .OrderByDescending(value => value.Rank)
            .ThenBy(value => value.DisplayText, StringComparer.OrdinalIgnoreCase)
            .Take(200)
            .ToArray();
        return new PapyrusCompletionResult(
            request.Snapshot.Version, start, offset - start, filtered,
            analysis.WorkspaceGeneration, analysis.IsPartialIntelligence);
    }

    public async Task<PapyrusSignatureHelp?> GetSignatureHelpAsync(
        PapyrusDocumentSnapshot snapshot,
        int cursorOffset,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var context = CallContext(snapshot.Text, cursorOffset);
        if (context is null) return null;
        var analysis = await AnalyzeAsync(snapshot, cancellationToken);
        var owner = context.Value.Receiver is null
            ? analysis.SyntaxTree.Root.Children.FirstOrDefault(value =>
                value.Kind == PapyrusSyntaxKind.ScriptHeader)?.Name
            : ResolveReceiverType(context.Value.Receiver, analysis, cursorOffset)
              ?? context.Value.Receiver;
        var values = new List<PapyrusSignatureCandidate>();
        if (owner is not null && _workspaceIndex.TryGetUniqueScript(owner,
                out var workspaceScript) && workspaceScript is not null)
        {
            values.AddRange(MembersInHierarchy(workspaceScript).Where(value =>
                    value.Kind is PapyrusSyntaxKind.Function or PapyrusSyntaxKind.Event
                    && value.Name.Equals(context.Value.Name,
                        StringComparison.OrdinalIgnoreCase))
                .Select(value => new PapyrusSignatureCandidate(
                    workspaceScript.Name,
                    WorkspaceSignature(value), value.Type,
                    value.Parameters.Select(parameter =>
                        new PapyrusSignatureParameter(parameter.Name,
                            parameter.Type ?? "Unknown", null)).ToArray(),
                    null)));
        }
        if (_catalog is not null)
        {
            var candidates = owner is not null
                && _catalog.TryGetScript(TrimArray(owner), out var script)
                && script is not null
                    ? FindFunctionsInHierarchy(script, context.Value.Name)
                    : _catalog.Scripts.Values.SelectMany(value =>
                        value.FindFunctions(context.Value.Name).Where(function =>
                            function.IsGlobal).Select(function => (value, function)));
            values.AddRange(candidates.Select(value => new PapyrusSignatureCandidate(
                value.Item1.Name,
                value.Item2.Signature,
                value.Item2.ReturnType,
                value.Item2.Parameters.Select(parameter =>
                    new PapyrusSignatureParameter(parameter.Name, parameter.Type,
                        parameter.DefaultValue)).ToArray(),
                KnowledgeIdentity(value.Item1.Name, value.Item2))));
        }
        var distinct = values.GroupBy(value => value.Owner + ":" + value.Signature,
                StringComparer.OrdinalIgnoreCase)
            .Select(value => value.First()).ToArray();
        return distinct.Length == 0 ? null : new PapyrusSignatureHelp(
            snapshot.Version, context.Value.Argument, distinct);
    }

    public async Task<PapyrusHoverResult?> GetHoverAsync(
        PapyrusDocumentSnapshot snapshot,
        int offset,
        CancellationToken cancellationToken = default)
    {
        var word = WordAt(snapshot.Text, offset);
        if (word is null) return null;
        var analysis = await AnalyzeAsync(snapshot, cancellationToken);
        var local = analysis.Symbols.LastOrDefault(value => value.Name.Equals(
            word.Value.Text, StringComparison.OrdinalIgnoreCase));
        if (local is not null)
        {
            return new PapyrusHoverResult(snapshot.Version, word.Value.Span,
                local.Name, $"{local.Type ?? local.Kind.ToString()} {local.Name}",
                null, "Current document", null);
        }
        var entry = _knowledge?.Entries.FirstOrDefault(value =>
            value.CanonicalName.Equals(word.Value.Text,
                StringComparison.OrdinalIgnoreCase));
        return entry is null ? null : new PapyrusHoverResult(
            snapshot.Version, word.Value.Span, entry.QualifiedName,
            entry.Declaration.Signature, entry.DefinitionSummary,
            string.Join("; ", entry.Provenance.Select(value => value.Locator).Take(3)),
            entry.RuntimeSource.DisplayLabel);
    }

    public IReadOnlyList<PapyrusObservedExample> GetObservedExamples(
        string? filter = null) => (_knowledge?.Entries ?? [])
        .Where(value => !string.IsNullOrWhiteSpace(value.ObservedUsageSummary)
            && (string.IsNullOrWhiteSpace(filter)
                || value.QualifiedName.Contains(filter,
                    StringComparison.OrdinalIgnoreCase)))
        .OrderBy(value => value.QualifiedName, StringComparer.OrdinalIgnoreCase)
        .Take(100)
        .Select(value => new PapyrusObservedExample(
            value.QualifiedName,
            value.ObservedUsageSummary!,
            string.Join("; ", value.Provenance.Select(item => item.Locator).Take(3))))
        .ToArray();

    private static IReadOnlyList<PapyrusDocumentSymbol> CollectSymbols(
        PapyrusSyntaxNode root)
    {
        var symbols = new List<PapyrusDocumentSymbol>();
        Visit(root, null, null);
        return symbols;

        void Visit(PapyrusSyntaxNode node, string? state, string? callable)
        {
            var nextState = node.Kind == PapyrusSyntaxKind.State ? node.Name : state;
            var nextCallable = node.Kind is PapyrusSyntaxKind.Function
                or PapyrusSyntaxKind.Event ? node.Name : callable;
            if (node.Name is not null && node.Kind is
                PapyrusSyntaxKind.ScriptHeader or PapyrusSyntaxKind.Import or
                PapyrusSyntaxKind.Property or PapyrusSyntaxKind.Function or
                PapyrusSyntaxKind.Event or PapyrusSyntaxKind.State or
                PapyrusSyntaxKind.Parameter or PapyrusSyntaxKind.VariableDeclaration)
            {
                var lexical = node.Kind is PapyrusSyntaxKind.Parameter
                    or PapyrusSyntaxKind.VariableDeclaration;
                symbols.Add(new PapyrusDocumentSymbol(
                    node.Name, node.Value, node.Kind, node.Span,
                    lexical ? PapyrusSymbolSource.Lexical
                        : PapyrusSymbolSource.CurrentScript,
                    lexical ? nextCallable : nextState));
            }
            foreach (var child in node.Children)
                Visit(child, nextState, nextCallable);
        }
    }

    private static IEnumerable<PapyrusDocumentSymbol> VisibleSymbols(
        PapyrusDocumentAnalysis analysis,
        int offset)
    {
        var containingCallable = analysis.SyntaxTree.Root.DescendantsAndSelf()
            .Where(value => value.Kind is PapyrusSyntaxKind.Function
                or PapyrusSyntaxKind.Event
                && value.Span.Start.Offset <= offset
                && value.Span.End.Offset >= offset)
            .OrderBy(value => value.Span.Length)
            .FirstOrDefault()?.Name;
        return analysis.Symbols.Where(symbol =>
            symbol.Source != PapyrusSymbolSource.Lexical
            || string.Equals(symbol.Owner, containingCallable,
                StringComparison.OrdinalIgnoreCase)
                && (symbol.Kind == PapyrusSyntaxKind.Parameter
                    || symbol.Span.Start.Offset <= offset));
    }

    private string? ResolveReceiverType(
        string receiver,
        PapyrusDocumentAnalysis analysis,
        int offset)
    {
        receiver = receiver.Trim();
        var header = analysis.SyntaxTree.Root.Children.FirstOrDefault(value =>
            value.Kind == PapyrusSyntaxKind.ScriptHeader);
        if (receiver.Equals("Self", StringComparison.OrdinalIgnoreCase))
            return header?.Name;
        if (receiver.Equals("Parent", StringComparison.OrdinalIgnoreCase))
            return header?.Value;

        if (receiver.StartsWith('(') && receiver.EndsWith(')'))
            receiver = receiver[1..^1].Trim();
        var cast = receiver.LastIndexOf(" as ",
            StringComparison.OrdinalIgnoreCase);
        if (cast >= 0) return receiver[(cast + 4)..].Trim();
        if (receiver.EndsWith(']'))
        {
            var bracket = receiver.LastIndexOf('[');
            if (bracket > 0)
            {
                var arrayType = ResolveReceiverType(receiver[..bracket],
                    analysis, offset);
                return arrayType?.EndsWith("[]", StringComparison.Ordinal) == true
                    ? TrimArray(arrayType) : null;
            }
        }
        if (receiver.EndsWith(')'))
        {
            var open = receiver.LastIndexOf('(');
            if (open > 0)
            {
                var target = receiver[..open];
                var dot = target.LastIndexOf('.');
                var callableName = dot < 0 ? target : target[(dot + 1)..];
                var ownerType = dot < 0 ? header?.Name
                    : ResolveReceiverType(target[..dot], analysis, offset);
                return ResolveCallableReturnType(ownerType, callableName);
            }
        }

        var memberDot = receiver.LastIndexOf('.');
        if (memberDot > 0)
        {
            var ownerType = ResolveReceiverType(receiver[..memberDot],
                analysis, offset);
            return ResolveMemberType(ownerType, receiver[(memberDot + 1)..]);
        }
        var type = VisibleSymbols(analysis, offset).LastOrDefault(value =>
            value.Name.Equals(receiver, StringComparison.OrdinalIgnoreCase))?.Type;
        if (type is not null) return type;
        if (_workspaceIndex.FindScripts(receiver).Count == 1) return receiver;
        if (_catalog?.TryGetScript(receiver, out var catalogScript) == true
            && catalogScript is not null) return catalogScript.Name;
        return _knowledge?.Entries.Select(value => value.Owner).Distinct(
                StringComparer.OrdinalIgnoreCase).Count(value => value.Equals(
                receiver, StringComparison.OrdinalIgnoreCase)) == 1
            ? receiver : null;
    }

    private string? ResolveMemberType(string? ownerType, string memberName)
    {
        if (ownerType is null) return null;
        var scripts = _workspaceIndex.FindScripts(ownerType);
        if (scripts.Count == 1)
        {
            var members = MembersInHierarchy(scripts[0]).Where(value =>
                value.Name.Equals(memberName, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (members.Length == 1) return members[0].Type;
        }
        if (_catalog is not null && _catalog.TryGetScript(TrimArray(ownerType),
                out var catalogScript) && catalogScript is not null)
        {
            if (catalogScript.Properties.TryGetValue(memberName, out var property))
                return property.Type;
            var calls = catalogScript.FindFunctions(memberName);
            if (calls.Count == 1) return calls[0].ReturnType;
        }
        return null;
    }

    private string? ResolveCallableReturnType(
        string? ownerType,
        string callableName) => ResolveMemberType(ownerType, callableName);

    private IEnumerable<PapyrusCompletionItem> CurrentAndImportedWorkspaceItems(
        PapyrusDocumentAnalysis analysis,
        int rank)
    {
        var header = analysis.SyntaxTree.Root.Children.FirstOrDefault(value =>
            value.Kind == PapyrusSyntaxKind.ScriptHeader);
        if (header?.Name is null) yield break;
        foreach (var script in _workspaceIndex.FindScripts(header.Name)
                     .Where(value => analysis.Snapshot.Path is null
                         || value.Path.Equals(analysis.Snapshot.Path,
                             StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var member in MembersInHierarchy(script))
                yield return WorkspaceItem(member, rank,
                    $"{script.Name} ({script.SourceKind})");
            foreach (var item in InheritedOverrideItems(script, rank + 25))
                yield return item;
            foreach (var import in script.Imports)
            foreach (var imported in _workspaceIndex.FindScripts(import))
            foreach (var member in imported.Members.Where(value =>
                         value.Modifiers.Any(modifier => modifier.Equals(
                             "global", StringComparison.OrdinalIgnoreCase))))
                yield return WorkspaceItem(member, rank - 50,
                    $"Imported from {imported.Name}");
        }
    }

    private IEnumerable<PapyrusCompletionItem> WorkspaceMemberItems(
        string type,
        int rank)
    {
        var scripts = _workspaceIndex.FindScripts(type);
        if (scripts.Count != 1) yield break;
        foreach (var member in MembersInHierarchy(scripts[0]))
            yield return WorkspaceItem(member, rank,
                $"{scripts[0].Name} ({scripts[0].SourceKind})");
    }

    private IEnumerable<PapyrusCompletionItem> WorkspaceScriptItems()
    {
        foreach (var group in _workspaceIndex.Scripts.GroupBy(value => value.Name,
                     StringComparer.OrdinalIgnoreCase))
        {
            var candidates = group.ToArray();
            yield return new PapyrusCompletionItem(
                group.Key, group.Key, PapyrusCompletionKind.Symbol, 600,
                candidates.Length == 1
                    ? $"Script type · {candidates[0].SourceKind}"
                    : $"Ambiguous script type · {candidates.Length} sources");
        }
    }

    private IEnumerable<PapyrusCompletionItem> InheritedOverrideItems(
        PapyrusWorkspaceScript script,
        int rank)
    {
        if (script.BaseScript is null
            || !_workspaceIndex.TryGetUniqueScript(script.BaseScript,
                out var parent) || parent is null) yield break;
        var declared = script.Members.Select(value => value.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var member in MembersInHierarchy(parent).Where(value =>
                     value.Kind is PapyrusSyntaxKind.Function or PapyrusSyntaxKind.Event
                     && !declared.Contains(value.Name)))
        {
            var keyword = member.Kind == PapyrusSyntaxKind.Event
                ? "Event" : "Function";
            var terminator = member.Kind == PapyrusSyntaxKind.Event
                ? "EndEvent" : "EndFunction";
            var parameters = string.Join(", ", member.Parameters.Select(value =>
                $"{value.Type ?? "Unknown"} {value.Name}"));
            yield return new PapyrusCompletionItem(
                member.Name,
                $"{keyword} {member.Name}({parameters})\n  \n{terminator}",
                CompletionKind(member.Kind), rank,
                $"Override inherited from {parent.Name}");
        }
    }

    private IEnumerable<PapyrusWorkspaceMember> MembersInHierarchy(
        PapyrusWorkspaceScript script)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var current = script;
        while (visited.Add(current.Name))
        {
            foreach (var member in current.Members) yield return member;
            if (current.BaseScript is null
                || !_workspaceIndex.TryGetUniqueScript(current.BaseScript,
                    out var parent) || parent is null) yield break;
            current = parent;
        }
    }

    private static PapyrusCompletionItem WorkspaceItem(
        PapyrusWorkspaceMember member,
        int rank,
        string provenance) => new(
        member.Name,
        member.Kind is PapyrusSyntaxKind.Function or PapyrusSyntaxKind.Event
            ? member.Name + "()" : member.Name,
        CompletionKind(member.Kind), rank,
        $"{member.Type ?? member.Kind.ToString()} · {provenance}");

    private static string WorkspaceSignature(PapyrusWorkspaceMember member) =>
        $"{(member.Type is null ? string.Empty : member.Type + " ")}"
        + $"{(member.Kind == PapyrusSyntaxKind.Event ? "Event " : "Function ")}"
        + member.Name + "(" + string.Join(", ", member.Parameters.Select(value =>
            $"{value.Type ?? "Unknown"} {value.Name}")) + ")";

    private static IEnumerable<PapyrusCompletionItem> ArrayIntrinsicItems()
    {
        yield return new("Length", "Length", PapyrusCompletionKind.Property,
            890, "Int · Skyrim array intrinsic");
        yield return new("Find", "Find()", PapyrusCompletionKind.Function,
            890, "Int Find(element, Int startIndex = 0) · Skyrim array intrinsic");
        yield return new("RFind", "RFind()", PapyrusCompletionKind.Function,
            890, "Int RFind(element, Int startIndex = -1) · Skyrim array intrinsic");
    }

    private static void ValidateWorkspaceReferences(
        PapyrusSyntaxNode root,
        PapyrusWorkspaceIndex workspace,
        ICollection<PapyrusDiagnostic> diagnostics)
    {
        foreach (var reference in root.Children.Where(value => value.Kind is
                     PapyrusSyntaxKind.Import or PapyrusSyntaxKind.ScriptHeader
                     && value.Name is not null))
        {
            var name = reference.Kind == PapyrusSyntaxKind.Import
                ? reference.Name : reference.Value;
            if (string.IsNullOrWhiteSpace(name)) continue;
            var candidates = workspace.FindScripts(name);
            if (candidates.Count > 1)
                diagnostics.Add(new PapyrusDiagnostic(
                    "PAPSEM005", PapyrusDiagnosticSeverity.Warning,
                    $"Script reference '{name}' is ambiguous across {candidates.Count} sources.",
                    reference.Span));
        }
    }

    private void ValidateCalls(
        PapyrusDocumentSnapshot snapshot,
        PapyrusSyntaxTree tree,
        IReadOnlyList<PapyrusDocumentSymbol> symbols,
        PapyrusWorkspaceIndex workspace,
        ICollection<PapyrusDiagnostic> diagnostics)
    {
        var analysis = new PapyrusDocumentAnalysis(snapshot, tree, symbols, [],
            true, workspace.Generation, workspace.IsPartial || _catalog is null);
        var root = tree.Root;
        var imports = root.Children.Where(value =>
                value.Kind == PapyrusSyntaxKind.Import && value.Name is not null)
            .Select(value => value.Name!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var header = root.Children.FirstOrDefault(value =>
            value.Kind == PapyrusSyntaxKind.ScriptHeader);

        foreach (var call in root.DescendantsAndSelf().Where(value =>
                     value.Kind == PapyrusSyntaxKind.CallExpression))
        {
            var name = call.Name;
            var target = call.Children.FirstOrDefault();
            if (name is null || target is null) continue;
            var arguments = call.Children.Skip(1).ToArray();
            var memberTarget = target.Kind == PapyrusSyntaxKind.MemberAccessExpression
                ? target : null;

            if (memberTarget is null)
            {
                if (ResolvesUnqualified(name, header, imports, arguments,
                        symbols)) continue;
                DiagnoseUnqualified(snapshot, workspace, call, target, name,
                    arguments, diagnostics);
                continue;
            }

            var receiverNode = memberTarget.Children.FirstOrDefault();
            if (receiverNode is null) continue;
            var receiverText = Text(snapshot.Text, receiverNode.Span);
            var receiverType = ResolveReceiverType(receiverText, analysis,
                call.Span.Start.Offset);
            if (receiverType is null)
            {
                diagnostics.Add(new PapyrusDiagnostic(
                    "PAPSEM010", PapyrusDiagnosticSeverity.Warning,
                    $"The receiver for '{name}' could not be resolved; callable ownership cannot be verified.",
                    receiverNode.Span,
                    PapyrusDiagnosticCategory.IncompleteIntelligence));
                continue;
            }

            var ownerClass = IsOwnerClassReceiver(receiverText, analysis,
                call.Span.Start.Offset, receiverType);
            if (ResolvesOnReceiver(receiverType, name, arguments, ownerClass))
                continue;

            var candidates = ExactCandidates(name, arguments);
            if (candidates.Count == 0)
            {
                diagnostics.Add(new PapyrusDiagnostic(
                    "PAPSEM003", PapyrusDiagnosticSeverity.Warning,
                    $"Callable '{name}' is not available on receiver type '{receiverType}'.",
                    memberTarget.Span,
                    PapyrusDiagnosticCategory.UnresolvedCallable));
                continue;
            }
            if (ownerClass && candidates.Any(value =>
                    value.Owner.Equals(receiverType,
                        StringComparison.OrdinalIgnoreCase)
                    && !value.IsGlobal))
            {
                diagnostics.Add(new PapyrusDiagnostic(
                    "PAPSEM009", PapyrusDiagnosticSeverity.Warning,
                    $"{name} is an instance member of {receiverType}; call it on an instance of {receiverType}, not the owner class.",
                    memberTarget.Span,
                    PapyrusDiagnosticCategory.MemberRequiresInstance));
                continue;
            }
            var owners = candidates.Select(value => value.Owner)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            diagnostics.Add(new PapyrusDiagnostic(
                "PAPSEM007", PapyrusDiagnosticSeverity.Warning,
                $"Receiver '{receiverText}' resolves to '{receiverType}', but '{name}' belongs to {OwnerList(owners)}.",
                memberTarget.Span,
                PapyrusDiagnosticCategory.WrongReceiverType));
        }
    }

    private bool ResolvesUnqualified(
        string name,
        PapyrusSyntaxNode? header,
        IReadOnlySet<string> imports,
        IReadOnlyList<PapyrusSyntaxNode> arguments,
        IReadOnlyList<PapyrusDocumentSymbol> symbols)
    {
        if (symbols.Any(value => value.Kind == PapyrusSyntaxKind.Function
                && value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return true;
        if (header?.Name is { } currentName)
        {
            var currentScripts = _workspaceIndex.FindScripts(currentName);
            if (currentScripts.Count == 1 && MembersInHierarchy(currentScripts[0])
                    .Any(value => value.Kind == PapyrusSyntaxKind.Function
                        && value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                        && WorkspaceArgumentsFit(value, arguments)))
                return true;
        }

        if (header?.Value is { } baseName
            && CatalogHierarchyContains(baseName, name, arguments,
                requireGlobal: null)) return true;

        foreach (var import in imports)
        {
            var workspaceScripts = _workspaceIndex.FindScripts(import);
            if (workspaceScripts.Count == 1 && workspaceScripts[0].Members.Any(value =>
                    value.Kind == PapyrusSyntaxKind.Function
                    && value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                    && IsGlobal(value.Modifiers)
                    && WorkspaceArgumentsFit(value, arguments))) return true;
            if (CatalogOwnerContains(import, name, arguments,
                    requireGlobal: true)) return true;
        }
        return false;
    }

    private bool ResolvesOnReceiver(
        string receiverType,
        string name,
        IReadOnlyList<PapyrusSyntaxNode> arguments,
        bool ownerClass)
    {
        var scripts = _workspaceIndex.FindScripts(receiverType);
        if (scripts.Count == 1 && MembersInHierarchy(scripts[0]).Any(value =>
                value.Kind == PapyrusSyntaxKind.Function
                && value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                && IsGlobal(value.Modifiers) == ownerClass
                && WorkspaceArgumentsFit(value, arguments))) return true;
        return CatalogHierarchyContains(receiverType, name, arguments,
            requireGlobal: ownerClass);
    }

    private void DiagnoseUnqualified(
        PapyrusDocumentSnapshot snapshot,
        PapyrusWorkspaceIndex workspace,
        PapyrusSyntaxNode call,
        PapyrusSyntaxNode target,
        string name,
        IReadOnlyList<PapyrusSyntaxNode> arguments,
        ICollection<PapyrusDiagnostic> diagnostics)
    {
        var candidates = ExactCandidates(name, arguments);
        if (candidates.Count == 0)
        {
            var incomplete = _catalog is null && _knowledge is null;
            diagnostics.Add(new PapyrusDiagnostic(
                incomplete ? "PAPSEM010" : "PAPSEM003",
                PapyrusDiagnosticSeverity.Warning,
                incomplete
                    ? $"Callable '{name}' is unresolved; the Papyrus catalog and Library are unavailable, so owner qualification cannot be checked."
                    : $"Callable '{name}' is not present in the available Papyrus catalog or Library.",
                call.Span,
                incomplete ? PapyrusDiagnosticCategory.IncompleteIntelligence
                    : PapyrusDiagnosticCategory.UnresolvedCallable));
            return;
        }

        var global = candidates.Where(value => value.IsGlobal
            && value.HasExactDeclaration).ToArray();
        var globalOwners = global.Select(value => value.Owner)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (globalOwners.Length == 1)
        {
            var owner = globalOwners[0];
            var representative = global.First(value => value.Owner.Equals(owner,
                StringComparison.OrdinalIgnoreCase));
            var insertion = new PapyrusTextSpan(target.Span.Start,
                target.Span.Start);
            var malformed = call.IsPartial || target.IsPartial
                || diagnostics.Any(value => value.Code.StartsWith("PAPPARSE",
                    StringComparison.Ordinal)
                    && (Overlaps(value.Span, call.Span)
                        || value.Span.Start.Offset == call.Span.End.Offset));
            var actions = malformed ? [] : new[]
            {
                new PapyrusCodeAction(
                    $"Qualify with {owner}", PapyrusCodeActionKind.QuickFix,
                    snapshot.Version, workspace.Generation,
                    [new PapyrusTextEdit(insertion, owner + ".")],
                    representative.DocumentationIdentity,
                    representative.Evidence,
                    isPreferred: true),
            };
            diagnostics.Add(new PapyrusDiagnostic(
                malformed ? "PAPSEM010" : "PAPSEM006",
                PapyrusDiagnosticSeverity.Warning,
                malformed
                    ? $"{name} appears to be owned by {owner}, but malformed source prevents a safe qualification action."
                    : $"{name} is owned by {owner}. Use {owner}.{name}(...) here.",
                target.Span,
                malformed ? PapyrusDiagnosticCategory.IncompleteIntelligence
                    : PapyrusDiagnosticCategory.MissingOwnerQualification,
                actions));
            return;
        }

        var owners = candidates.Select(value => value.Owner)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (globalOwners.Length > 1 || owners.Length > 1)
        {
            diagnostics.Add(new PapyrusDiagnostic(
                "PAPSEM008", PapyrusDiagnosticSeverity.Warning,
                $"Callable '{name}' has multiple viable owners: {string.Join(", ", owners)}. Qualify it explicitly.",
                target.Span,
                PapyrusDiagnosticCategory.AmbiguousOwner));
            return;
        }

        if (candidates.Any(value => value.IsGlobal))
        {
            diagnostics.Add(new PapyrusDiagnostic(
                "PAPSEM010", PapyrusDiagnosticSeverity.Warning,
                $"Callable '{name}' has owner metadata, but its global declaration evidence is not exact enough to generate a safe qualification.",
                target.Span,
                PapyrusDiagnosticCategory.IncompleteIntelligence));
            return;
        }

        diagnostics.Add(new PapyrusDiagnostic(
            "PAPSEM009", PapyrusDiagnosticSeverity.Warning,
            $"{name} is a member of {owners[0]}; call it on an instance of {owners[0]}.",
            target.Span,
            PapyrusDiagnosticCategory.MemberRequiresInstance));
    }

    private IReadOnlyList<OwnedCallableCandidate> ExactCandidates(
        string name,
        IReadOnlyList<PapyrusSyntaxNode> arguments)
    {
        var candidates = new Dictionary<string, OwnedCallableCandidate>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var catalog in _catalog?.FindFunctions(name) ?? [])
        {
            if (!ArgumentsFit(catalog.Declaration.Parameters.Select(value =>
                    new CallableParameter(value.Name, value.Type,
                        value.DefaultValue)).ToArray(), arguments)) continue;
            var identity = KnowledgeIdentity(catalog.Owner, catalog.Declaration);
            PapyrusKnowledgeRuntimeEntry? knowledge = null;
            _knowledge?.TryGetByIdentity(identity, out knowledge);
            var evidence = knowledge is null ? "Exact structural catalog declaration"
                : Evidence(knowledge);
            candidates[$"{catalog.Owner}:{catalog.Declaration.Signature}"] = new(
                catalog.Owner, catalog.Declaration.Signature,
                catalog.Declaration.IsGlobal, true,
                catalog.Declaration.Parameters.Select(value => new CallableParameter(
                    value.Name, value.Type, value.DefaultValue)).ToArray(),
                identity, evidence);
        }

        foreach (var knowledge in _knowledge?.FindExact(
                     PapyrusKnowledgeSymbolKind.Function, name) ?? [])
        {
            var parameters = knowledge.Declaration.Parameters.Select(value =>
                new CallableParameter(value.Name, value.Type,
                    value.DefaultValue)).ToArray();
            if (!ArgumentsFit(parameters, arguments)) continue;
            var key = $"{knowledge.Owner}:{knowledge.Declaration.Signature}";
            if (candidates.ContainsKey(key)) continue;
            candidates[key] = new(
                knowledge.Owner, knowledge.Declaration.Signature,
                knowledge.Declaration.IsGlobal,
                knowledge.Declaration.Evidence == PapyrusKnowledgeEvidenceState.Exact,
                parameters, knowledge.Identity, Evidence(knowledge));
        }
        return candidates.Values.OrderBy(value => value.Owner,
                StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value.Signature, StringComparer.Ordinal)
            .ToArray();
    }

    private bool CatalogHierarchyContains(
        string owner,
        string name,
        IReadOnlyList<PapyrusSyntaxNode> arguments,
        bool? requireGlobal)
    {
        if (_catalog is null || !_catalog.TryGetScript(TrimArray(owner),
                out var script) || script is null) return false;
        return FindFunctionsInHierarchy(script, name).Any(value =>
            (requireGlobal is null || value.Item2.IsGlobal == requireGlobal)
            && ArgumentsFit(value.Item2.Parameters.Select(parameter =>
                new CallableParameter(parameter.Name, parameter.Type,
                    parameter.DefaultValue)).ToArray(), arguments));
    }

    private bool CatalogOwnerContains(
        string owner,
        string name,
        IReadOnlyList<PapyrusSyntaxNode> arguments,
        bool requireGlobal) => _catalog?.TryGetScript(owner, out var script) == true
        && script is not null && script.FindFunctions(name).Any(value =>
            value.IsGlobal == requireGlobal
            && ArgumentsFit(value.Parameters.Select(parameter =>
                new CallableParameter(parameter.Name, parameter.Type,
                    parameter.DefaultValue)).ToArray(), arguments));

    private static bool WorkspaceArgumentsFit(
        PapyrusWorkspaceMember member,
        IReadOnlyList<PapyrusSyntaxNode> arguments)
    {
        var names = member.Parameters.Select(value => value.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var named = arguments.Where(value =>
            value.Kind == PapyrusSyntaxKind.NamedArgument).ToArray();
        return arguments.Count <= member.Parameters.Count
            && named.All(value => value.Name is not null
                && names.Contains(value.Name))
            && named.Select(value => value.Name).Distinct(
                StringComparer.OrdinalIgnoreCase).Count() == named.Length;
    }

    private static bool ArgumentsFit(
        IReadOnlyList<CallableParameter> parameters,
        IReadOnlyList<PapyrusSyntaxNode> arguments)
    {
        if (arguments.Count > parameters.Count) return false;
        var parameterNames = parameters.Select(value => value.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var named = arguments.Where(value =>
            value.Kind == PapyrusSyntaxKind.NamedArgument).ToArray();
        if (named.Any(value => value.Name is null
                || !parameterNames.Contains(value.Name))
            || named.Select(value => value.Name).Distinct(
                StringComparer.OrdinalIgnoreCase).Count() != named.Length)
            return false;
        var positionalCount = arguments.Count(value =>
            value.Kind != PapyrusSyntaxKind.NamedArgument);
        var satisfied = parameters.Take(positionalCount).Select(value => value.Name)
            .Concat(named.Select(value => value.Name!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return parameters.Where(value => string.IsNullOrWhiteSpace(
                value.DefaultValue)).All(value => satisfied.Contains(value.Name));
    }

    private bool IsOwnerClassReceiver(
        string receiver,
        PapyrusDocumentAnalysis analysis,
        int offset,
        string receiverType)
    {
        if (!receiver.All(IsIdentifier)
            || receiver.Equals("Self", StringComparison.OrdinalIgnoreCase)
            || receiver.Equals("Parent", StringComparison.OrdinalIgnoreCase)
            || VisibleSymbols(analysis, offset).Any(value => value.Name.Equals(
                receiver, StringComparison.OrdinalIgnoreCase))) return false;
        return _workspaceIndex.FindScripts(receiverType).Count == 1
            || _catalog?.TryGetScript(receiverType, out _) == true
            || _knowledge?.Entries.Any(value => value.Owner.Equals(receiverType,
                StringComparison.OrdinalIgnoreCase)) == true;
    }

    private static bool IsGlobal(IReadOnlyList<string> modifiers) =>
        modifiers.Any(value => value.Equals("global",
            StringComparison.OrdinalIgnoreCase));

    private static string Text(string text, PapyrusTextSpan span) =>
        text.Substring(span.Start.Offset, span.Length);

    private static string OwnerList(IReadOnlyList<string> owners) =>
        owners.Count == 1 ? $"owner '{owners[0]}'"
            : "owners " + string.Join(", ", owners.Select(value => $"'{value}'"));

    private static bool Overlaps(PapyrusTextSpan first, PapyrusTextSpan second) =>
        first.Start.Offset < second.End.Offset
        && second.Start.Offset < first.End.Offset;

    private static string Evidence(PapyrusKnowledgeRuntimeEntry entry)
    {
        var provenance = string.Join("; ", entry.Provenance.Select(value =>
            value.Locator).Take(3));
        return string.IsNullOrWhiteSpace(provenance)
            ? $"{entry.Declaration.Evidence} declaration; {entry.RuntimeSource.DisplayLabel}"
            : $"{entry.Declaration.Evidence} declaration; {entry.RuntimeSource.DisplayLabel}; {provenance}";
    }

    private static void ValidateHeader(
        PapyrusDocumentSnapshot snapshot,
        IReadOnlyList<PapyrusSyntaxNode> nodes,
        ICollection<PapyrusDiagnostic> diagnostics)
    {
        var headers = nodes.Where(value =>
            value.Kind == PapyrusSyntaxKind.ScriptHeader).ToArray();
        if (headers.Length != 1)
        {
            diagnostics.Add(new PapyrusDiagnostic(
                "PAPSEM001", PapyrusDiagnosticSeverity.Error,
                "A Papyrus source file must contain exactly one Scriptname declaration.",
                nodes[0].Span));
            return;
        }
        if (snapshot.Path is { } path
            && !Path.GetFileNameWithoutExtension(path).Equals(
                headers[0].Name, StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add(new PapyrusDiagnostic(
                "PAPSEM002", PapyrusDiagnosticSeverity.Error,
                $"Scriptname '{headers[0].Name}' does not match file '{Path.GetFileName(path)}'.",
                headers[0].Span));
        }
    }

    private static void ValidateDuplicateDeclarations(
        IReadOnlyList<PapyrusDocumentSymbol> symbols,
        ICollection<PapyrusDiagnostic> diagnostics)
    {
        foreach (var duplicate in symbols.Where(value => value.Kind is
                     PapyrusSyntaxKind.Property or PapyrusSyntaxKind.Function or
                     PapyrusSyntaxKind.Event or PapyrusSyntaxKind.State)
                 .GroupBy(value => $"{value.Kind}:{value.Name}",
                     StringComparer.OrdinalIgnoreCase)
                 .Where(group => group.Count() > 1))
        {
            foreach (var symbol in duplicate.Skip(1))
                diagnostics.Add(new PapyrusDiagnostic(
                    "PAPSEM004", PapyrusDiagnosticSeverity.Error,
                    $"Duplicate {symbol.Kind} declaration '{symbol.Name}'.",
                    symbol.Span));
        }
    }

    private IEnumerable<(PapyrusCatalogScript, PapyrusCatalogCallable)>
        FindFunctionsInHierarchy(PapyrusCatalogScript script, string name)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        PapyrusCatalogScript? current = script;
        while (current is not null && visited.Add(current.Name))
        {
            foreach (var callable in current.FindFunctions(name))
                yield return (current, callable);
            current = current.BaseScript is { } baseName
                && _catalog!.TryGetScript(baseName, out var parent)
                    ? parent
                    : null;
        }
    }

    private IEnumerable<PapyrusCompletionItem> CatalogItems(
        PapyrusCatalogScript script, int rank) =>
        script.FunctionDeclarations.Select(value => CatalogItem(script, value, rank))
            .Concat(script.Properties.Values.Select(value => new PapyrusCompletionItem(
                value.Name, value.Name, PapyrusCompletionKind.Property, rank,
                value.Type,
                PapyrusKnowledgeIdentity.Property("SkyrimSE", script.Name, value.Name))));

    private PapyrusCompletionItem CatalogItem(
        PapyrusCatalogScript script,
        PapyrusCatalogCallable callable,
        int rank)
    {
        var identity = KnowledgeIdentity(script.Name, callable);
        var entry = _knowledge?.Entries.FirstOrDefault(value =>
            value.Identity.Equals(identity, StringComparison.OrdinalIgnoreCase));
        var extender = entry?.RuntimeSource.Kind is
            PapyrusRuntimeSourceKind.SkyrimScriptExtender or
            PapyrusRuntimeSourceKind.OtherScriptExtender;
        return new PapyrusCompletionItem(
            callable.Name, callable.Name + "()", PapyrusCompletionKind.Function,
            rank, callable.Signature, identity, extender);
    }

    private PapyrusCompletionItem QualifiedCatalogItem(
        PapyrusCatalogScript script,
        PapyrusCatalogCallable callable,
        int rank)
    {
        var item = CatalogItem(script, callable, rank);
        return item with
        {
            DisplayText = $"{script.Name}.{callable.Name}",
            InsertText = $"{script.Name}.{callable.Name}()",
            Detail = callable.Signature + $" · owner {script.Name}",
        };
    }

    private static bool MatchesCompletionPrefix(
        string displayText,
        string prefix)
    {
        if (displayText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return true;
        var dot = displayText.LastIndexOf('.');
        return dot >= 0 && displayText[(dot + 1)..].StartsWith(prefix,
            StringComparison.OrdinalIgnoreCase);
    }

    private static string KnowledgeIdentity(
        string owner, PapyrusCatalogCallable callable) =>
        PapyrusKnowledgeIdentity.Callable("SkyrimSE", owner, callable.Name,
            callable.Parameters);

    private static PapyrusCompletionKind CompletionKind(PapyrusSyntaxKind kind) =>
        kind switch
        {
            PapyrusSyntaxKind.Function => PapyrusCompletionKind.Function,
            PapyrusSyntaxKind.Event => PapyrusCompletionKind.Event,
            PapyrusSyntaxKind.Property => PapyrusCompletionKind.Property,
            _ => PapyrusCompletionKind.Symbol,
        };

    private static string? ReceiverBefore(string text, int prefixStart)
    {
        var dot = prefixStart - 1;
        if (dot < 0 || text[dot] != '.') return null;
        var end = dot;
        var start = end;
        var parentheses = 0;
        var brackets = 0;
        while (start > 0)
        {
            var value = text[start - 1];
            if (value == ')') parentheses++;
            else if (value == '(')
            {
                if (parentheses == 0) break;
                parentheses--;
            }
            else if (value == ']') brackets++;
            else if (value == '[')
            {
                if (brackets == 0) break;
                brackets--;
            }
            else if (parentheses == 0 && brackets == 0
                     && (value is '\r' or '\n' or ',' or '='
                         || char.IsWhiteSpace(value))) break;
            start--;
        }
        return start == end ? null : text[start..end];
    }

    private static (string Name, string? Receiver, int Argument)? CallContext(
        string text, int cursorOffset)
    {
        var depth = 0;
        var commas = 0;
        for (var index = Math.Clamp(cursorOffset, 0, text.Length) - 1;
             index >= 0; index--)
        {
            if (text[index] == ')') depth++;
            else if (text[index] == '(')
            {
                if (depth-- > 0) continue;
                var end = index;
                var start = end;
                while (start > 0 && (IsIdentifier(text[start - 1])
                    || text[start - 1] == '.')) start--;
                var target = text[start..end];
                var dot = target.LastIndexOf('.');
                return target.Length == 0 ? null : (
                    dot < 0 ? target : target[(dot + 1)..],
                    dot < 0 ? null : target[..dot], commas);
            }
            else if (text[index] == ',' && depth == 0) commas++;
        }
        return null;
    }

    private static (string Text, PapyrusTextSpan Span)? WordAt(string text, int offset)
    {
        if (text.Length == 0) return null;
        var point = Math.Clamp(offset, 0, text.Length - 1);
        var start = point;
        var end = point;
        while (start > 0 && IsIdentifier(text[start - 1])) start--;
        while (end < text.Length && IsIdentifier(text[end])) end++;
        if (start == end) return null;
        PapyrusTextPosition Position(int value)
        {
            var line = 1;
            var column = 1;
            for (var index = 0; index < value; index++)
                if (text[index] == '\n') { line++; column = 1; }
                else column++;
            return new(value, line, column);
        }
        return (text[start..end], new PapyrusTextSpan(Position(start), Position(end)));
    }

    private static bool IsIdentifier(char value) =>
        char.IsLetterOrDigit(value) || value == '_';

    private static string TrimArray(string value) =>
        value.EndsWith("[]", StringComparison.Ordinal) ? value[..^2] : value;
}
