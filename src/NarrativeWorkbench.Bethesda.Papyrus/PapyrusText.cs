using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Papyrus;

public enum PapyrusDialect
{
    SkyrimSpecialEdition,
    Fallout4,
    Starfield,
}

public readonly record struct PapyrusTextPosition(
    int Offset,
    int Line,
    int Column);

public readonly record struct PapyrusTextSpan
{
    public PapyrusTextSpan(
        PapyrusTextPosition start,
        PapyrusTextPosition end)
    {
        if (start.Offset < 0 || end.Offset < start.Offset)
        {
            throw new ArgumentOutOfRangeException(nameof(end));
        }

        Start = start;
        End = end;
    }

    public PapyrusTextPosition Start { get; }

    public PapyrusTextPosition End { get; }

    public int Length => End.Offset - Start.Offset;

    public static PapyrusTextSpan FromBounds(
        PapyrusTextSpan first,
        PapyrusTextSpan last) => new(first.Start, last.End);
}

public enum PapyrusDiagnosticSeverity
{
    Information,
    Warning,
    Error,
}

public enum PapyrusDiagnosticCategory
{
    General,
    UnresolvedCallable,
    MissingOwnerQualification,
    WrongReceiverType,
    AmbiguousOwner,
    MemberRequiresInstance,
    IncompleteIntelligence,
}

public enum PapyrusCodeActionKind
{
    QuickFix,
}

public sealed record PapyrusTextEdit(
    PapyrusTextSpan Span,
    string NewText);

public sealed record PapyrusCodeAction
{
    public PapyrusCodeAction(
        string title,
        PapyrusCodeActionKind kind,
        long documentVersion,
        long workspaceGeneration,
        IEnumerable<PapyrusTextEdit> edits,
        string? documentationIdentity = null,
        string? evidence = null,
        bool isPreferred = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title.Trim();
        Kind = kind;
        DocumentVersion = documentVersion;
        WorkspaceGeneration = workspaceGeneration;
        Edits = PapyrusReadOnly.List(edits);
        DocumentationIdentity = string.IsNullOrWhiteSpace(documentationIdentity)
            ? null : documentationIdentity.Trim();
        Evidence = string.IsNullOrWhiteSpace(evidence) ? null : evidence.Trim();
        IsPreferred = isPreferred;
    }

    public string Title { get; }
    public PapyrusCodeActionKind Kind { get; }
    public long DocumentVersion { get; }
    public long WorkspaceGeneration { get; }
    public IReadOnlyList<PapyrusTextEdit> Edits { get; }
    public string? DocumentationIdentity { get; }
    public string? Evidence { get; }
    public bool IsPreferred { get; }
}

public sealed record PapyrusDiagnostic
{
    public PapyrusDiagnostic(
        string code,
        PapyrusDiagnosticSeverity severity,
        string message,
        PapyrusTextSpan span,
        PapyrusDiagnosticCategory category = PapyrusDiagnosticCategory.General,
        IEnumerable<PapyrusCodeAction>? actions = null)
    {
        Code = code;
        Severity = severity;
        Message = message;
        Span = span;
        Category = category;
        Actions = PapyrusReadOnly.List(actions ?? []);
    }

    public string Code { get; }
    public PapyrusDiagnosticSeverity Severity { get; }
    public string Message { get; }
    public PapyrusTextSpan Span { get; }
    public PapyrusDiagnosticCategory Category { get; }
    public IReadOnlyList<PapyrusCodeAction> Actions { get; }
    public PapyrusCodeAction? PreferredAction =>
        Actions.FirstOrDefault(value => value.IsPreferred) ?? Actions.FirstOrDefault();
}

public enum PapyrusTokenKind
{
    Whitespace,
    NewLine,
    Comment,
    LineContinuation,
    Identifier,
    Keyword,
    Number,
    String,
    Symbol,
    Bad,
    EndOfFile,
}

public sealed record PapyrusToken(
    PapyrusTokenKind Kind,
    string Text,
    PapyrusTextSpan Span)
{
    public bool IsTrivia => Kind is PapyrusTokenKind.Whitespace
        or PapyrusTokenKind.Comment
        or PapyrusTokenKind.LineContinuation;
}

public sealed class PapyrusLexResult
{
    public PapyrusLexResult(
        IEnumerable<PapyrusToken> tokens,
        IEnumerable<PapyrusDiagnostic> diagnostics)
    {
        Tokens = Array.AsReadOnly(tokens.ToArray());
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
    }

    public IReadOnlyList<PapyrusToken> Tokens { get; }

    public IReadOnlyList<PapyrusDiagnostic> Diagnostics { get; }
}

internal static class PapyrusReadOnly
{
    public static IReadOnlyList<T> List<T>(IEnumerable<T> values) =>
        Array.AsReadOnly(values.ToArray());

    public static IReadOnlyDictionary<TKey, TValue> Dictionary<TKey, TValue>(
        IDictionary<TKey, TValue> values,
        IEqualityComparer<TKey>? comparer = null)
        where TKey : notnull =>
        new ReadOnlyDictionary<TKey, TValue>(
            new Dictionary<TKey, TValue>(
                values,
                comparer ?? EqualityComparer<TKey>.Default));
}
