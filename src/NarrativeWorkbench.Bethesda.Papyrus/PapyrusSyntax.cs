namespace NarrativeWorkbench.Bethesda.Papyrus;

public enum PapyrusSyntaxKind
{
    Script,
    ScriptHeader,
    Import,
    Property,
    Function,
    Event,
    State,
    Parameter,
    NamedArgument,
    VariableDeclaration,
    Assignment,
    If,
    ElseIf,
    Else,
    While,
    Return,
    ExpressionStatement,
    IdentifierExpression,
    LiteralExpression,
    ArrayCreationExpression,
    UnaryExpression,
    BinaryExpression,
    CastExpression,
    MemberAccessExpression,
    IndexExpression,
    CallExpression,
    ParenthesizedExpression,
    Unknown,
}

public sealed record PapyrusSyntaxNode
{
    public PapyrusSyntaxNode(
        PapyrusSyntaxKind kind,
        PapyrusTextSpan span,
        string? name = null,
        string? value = null,
        IEnumerable<string>? modifiers = null,
        IEnumerable<PapyrusSyntaxNode>? children = null,
        bool isPartial = false)
    {
        Kind = kind;
        Span = span;
        Name = Normalize(name);
        Value = Normalize(value);
        Modifiers = PapyrusReadOnly.List(modifiers ?? []);
        Children = PapyrusReadOnly.List(children ?? []);
        IsPartial = isPartial;
    }

    public PapyrusSyntaxKind Kind { get; }

    public PapyrusTextSpan Span { get; }

    public string? Name { get; }

    public string? Value { get; }

    public IReadOnlyList<string> Modifiers { get; }

    public IReadOnlyList<PapyrusSyntaxNode> Children { get; }

    public bool IsPartial { get; }

    public IEnumerable<PapyrusSyntaxNode> DescendantsAndSelf()
    {
        yield return this;
        foreach (var child in Children)
        {
            foreach (var descendant in child.DescendantsAndSelf())
            {
                yield return descendant;
            }
        }
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class PapyrusSyntaxTree
{
    public PapyrusSyntaxTree(
        string sourceText,
        PapyrusDialect dialect,
        PapyrusSyntaxNode root,
        IEnumerable<PapyrusToken> tokens)
    {
        SourceText = sourceText ?? throw new ArgumentNullException(nameof(sourceText));
        Dialect = dialect;
        Root = root ?? throw new ArgumentNullException(nameof(root));
        Tokens = PapyrusReadOnly.List(tokens);
    }

    public string SourceText { get; }

    public PapyrusDialect Dialect { get; }

    public PapyrusSyntaxNode Root { get; }

    public IReadOnlyList<PapyrusToken> Tokens { get; }
}

public sealed class PapyrusParseResult
{
    public PapyrusParseResult(
        PapyrusSyntaxTree tree,
        IEnumerable<PapyrusDiagnostic> diagnostics)
    {
        Tree = tree ?? throw new ArgumentNullException(nameof(tree));
        Diagnostics = PapyrusReadOnly.List(diagnostics);
    }

    public PapyrusSyntaxTree Tree { get; }

    public IReadOnlyList<PapyrusDiagnostic> Diagnostics { get; }

    public bool HasErrors => Diagnostics.Any(value =>
        value.Severity == PapyrusDiagnosticSeverity.Error);
}
