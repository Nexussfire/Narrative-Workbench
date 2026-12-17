namespace NarrativeWorkbench.Bethesda.Papyrus;

public sealed class PapyrusLexer
{
    private static readonly HashSet<string> SkyrimKeywords = new(
        [
            "as", "auto", "autoreadonly", "bool", "conditional", "else", "elseif",
            "endevent", "endfunction", "endif", "endproperty", "endstate",
            "endwhile", "event", "extends", "false", "float", "function",
            "global", "hidden", "if", "import", "int", "native", "new",
            "none", "parent", "property", "return", "scriptname", "self",
            "state", "string", "true", "while",
        ],
        StringComparer.OrdinalIgnoreCase);

    private static readonly string[] CompoundSymbols =
    [
        "==", "!=", ">=", "<=", "&&", "||", "+=", "-=", "*=", "/=",
    ];

    public PapyrusLexResult Lex(
        string source,
        PapyrusDialect dialect = PapyrusDialect.SkyrimSpecialEdition)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (dialect != PapyrusDialect.SkyrimSpecialEdition)
        {
            throw new NotSupportedException(
                $"Papyrus dialect '{dialect}' is not supported by this parser.");
        }
        var tokens = new List<PapyrusToken>();
        var diagnostics = new List<PapyrusDiagnostic>();
        var offset = 0;
        var line = 1;
        var column = 1;

        PapyrusTextPosition Position() => new(offset, line, column);

        void Add(PapyrusTokenKind kind, int start, PapyrusTextPosition position)
        {
            tokens.Add(new PapyrusToken(
                kind,
                source[start..offset],
                new PapyrusTextSpan(position, Position())));
        }

        void Advance()
        {
            if (offset >= source.Length)
            {
                return;
            }

            if (source[offset] == '\r')
            {
                offset++;
                if (offset < source.Length && source[offset] == '\n')
                {
                    offset++;
                }
                line++;
                column = 1;
            }
            else if (source[offset] == '\n')
            {
                offset++;
                line++;
                column = 1;
            }
            else
            {
                offset++;
                column++;
            }
        }

        while (offset < source.Length)
        {
            var start = offset;
            var position = Position();
            var current = source[offset];

            if (current is '\r' or '\n')
            {
                Advance();
                Add(PapyrusTokenKind.NewLine, start, position);
                continue;
            }

            if (char.IsWhiteSpace(current))
            {
                while (offset < source.Length
                       && char.IsWhiteSpace(source[offset])
                       && source[offset] is not '\r' and not '\n')
                {
                    Advance();
                }
                Add(PapyrusTokenKind.Whitespace, start, position);
                continue;
            }

            if (current == ';'
                && offset + 1 < source.Length
                && source[offset + 1] == '/')
            {
                Advance();
                Advance();
                var closed = false;
                while (offset < source.Length)
                {
                    if (source[offset] == '/'
                        && offset + 1 < source.Length
                        && source[offset + 1] == ';')
                    {
                        Advance();
                        Advance();
                        closed = true;
                        break;
                    }
                    Advance();
                }
                Add(PapyrusTokenKind.Comment, start, position);
                if (!closed)
                {
                    diagnostics.Add(new PapyrusDiagnostic(
                        "PAPLEX003",
                        PapyrusDiagnosticSeverity.Error,
                        "Block comment is not terminated before the end of the file.",
                        tokens[^1].Span));
                }
                continue;
            }

            if (current == '{')
            {
                Advance();
                var closed = false;
                while (offset < source.Length)
                {
                    if (source[offset] == '}')
                    {
                        Advance();
                        closed = true;
                        break;
                    }
                    Advance();
                }
                Add(PapyrusTokenKind.Comment, start, position);
                if (!closed)
                {
                    diagnostics.Add(new PapyrusDiagnostic(
                        "PAPLEX004",
                        PapyrusDiagnosticSeverity.Error,
                        "Brace comment is not terminated before the end of the file.",
                        tokens[^1].Span));
                }
                continue;
            }

            if (current == '\\')
            {
                var lookahead = offset + 1;
                while (lookahead < source.Length
                       && source[lookahead] is ' ' or '\t') lookahead++;
                if (lookahead < source.Length && source[lookahead] is '\r' or '\n')
                {
                    while (offset <= lookahead) Advance();
                    Add(PapyrusTokenKind.LineContinuation, start, position);
                    continue;
                }
            }

            if (current == ';'
                || current == '/'
                && offset + 1 < source.Length
                && source[offset + 1] == '/')
            {
                while (offset < source.Length
                       && source[offset] is not '\r' and not '\n')
                {
                    Advance();
                }
                Add(PapyrusTokenKind.Comment, start, position);
                continue;
            }

            if (current == '"')
            {
                Advance();
                var closed = false;
                while (offset < source.Length)
                {
                    if (source[offset] is '\r' or '\n')
                    {
                        break;
                    }
                    if (source[offset] == '\\'
                        && offset + 1 < source.Length)
                    {
                        Advance();
                        Advance();
                        continue;
                    }
                    if (source[offset] == '"')
                    {
                        Advance();
                        closed = true;
                        break;
                    }
                    Advance();
                }
                Add(PapyrusTokenKind.String, start, position);
                if (!closed)
                {
                    diagnostics.Add(new PapyrusDiagnostic(
                        "PAPLEX001",
                        PapyrusDiagnosticSeverity.Error,
                        "String literal is not terminated before the end of the line.",
                        tokens[^1].Span));
                }
                continue;
            }

            if (char.IsLetter(current) || current == '_')
            {
                while (offset < source.Length
                       && (char.IsLetterOrDigit(source[offset])
                           || source[offset] == '_'))
                {
                    Advance();
                }
                var text = source[start..offset];
                Add(
                    SkyrimKeywords.Contains(text)
                        ? PapyrusTokenKind.Keyword
                        : PapyrusTokenKind.Identifier,
                    start,
                    position);
                continue;
            }

            if (char.IsDigit(current)
                || current == '.'
                && offset + 1 < source.Length
                && char.IsDigit(source[offset + 1]))
            {
                if (current == '0' && offset + 1 < source.Length
                    && source[offset + 1] is 'x' or 'X')
                {
                    Advance();
                    Advance();
                    while (offset < source.Length && Uri.IsHexDigit(source[offset]))
                    {
                        Advance();
                    }
                    Add(PapyrusTokenKind.Number, start, position);
                    continue;
                }
                var hasDot = false;
                while (offset < source.Length)
                {
                    var value = source[offset];
                    if (char.IsDigit(value))
                    {
                        Advance();
                        continue;
                    }
                    if (value == '.' && !hasDot)
                    {
                        hasDot = true;
                        Advance();
                        continue;
                    }
                    break;
                }
                Add(PapyrusTokenKind.Number, start, position);
                continue;
            }

            var compound = CompoundSymbols.FirstOrDefault(symbol =>
                source.AsSpan(offset).StartsWith(
                    symbol,
                    StringComparison.Ordinal));
            if (compound is not null)
            {
                foreach (var _ in compound)
                {
                    Advance();
                }
                Add(PapyrusTokenKind.Symbol, start, position);
                continue;
            }

            if ("()[]{}.,:+-*/%=<>!".Contains(current))
            {
                Advance();
                Add(PapyrusTokenKind.Symbol, start, position);
                continue;
            }

            Advance();
            Add(PapyrusTokenKind.Bad, start, position);
            diagnostics.Add(new PapyrusDiagnostic(
                "PAPLEX002",
                PapyrusDiagnosticSeverity.Warning,
                $"Unrecognized character '{current}'.",
                tokens[^1].Span));
        }

        var end = Position();
        tokens.Add(new PapyrusToken(
            PapyrusTokenKind.EndOfFile,
            string.Empty,
            new PapyrusTextSpan(end, end)));
        return new PapyrusLexResult(tokens, diagnostics);
    }
}
