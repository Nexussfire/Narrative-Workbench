namespace NarrativeWorkbench.Bethesda.Papyrus;

public sealed class PapyrusParser
{
    private readonly PapyrusLexer _lexer = new();

    public PapyrusParseResult Parse(
        string source,
        PapyrusDialect dialect = PapyrusDialect.SkyrimSpecialEdition)
    {
        var lexed = _lexer.Lex(source, dialect);
        try
        {
            var parser = new ParserState(
                source,
                dialect,
                lexed.Tokens,
                lexed.Diagnostics);
            return parser.Parse();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var start = lexed.Tokens[0].Span.Start;
            var end = lexed.Tokens[^1].Span.End;
            var diagnostic = new PapyrusDiagnostic(
                "PAPPARSE999",
                PapyrusDiagnosticSeverity.Error,
                $"Parser recovery stopped after an internal syntax failure: {exception.Message}",
                new PapyrusTextSpan(start, end));
            var root = new PapyrusSyntaxNode(
                PapyrusSyntaxKind.Script,
                new PapyrusTextSpan(start, end),
                isPartial: true);
            return new PapyrusParseResult(
                new PapyrusSyntaxTree(source, dialect, root, lexed.Tokens),
                lexed.Diagnostics.Append(diagnostic));
        }
    }

    private sealed class ParserState
    {
        private static readonly HashSet<string> DeclarationModifiers = new(
            ["auto", "autoreadonly", "conditional", "global", "hidden", "native"],
            StringComparer.OrdinalIgnoreCase);

        private readonly string _source;
        private readonly PapyrusDialect _dialect;
        private readonly IReadOnlyList<PapyrusToken> _allTokens;
        private readonly PapyrusToken[] _tokens;
        private readonly List<PapyrusDiagnostic> _diagnostics;
        private int _position;

        public ParserState(
            string source,
            PapyrusDialect dialect,
            IReadOnlyList<PapyrusToken> tokens,
            IEnumerable<PapyrusDiagnostic> diagnostics)
        {
            _source = source;
            _dialect = dialect;
            _allTokens = tokens;
            _tokens = tokens.Where(value =>
                    !value.IsTrivia && value.Kind != PapyrusTokenKind.NewLine)
                .ToArray();
            _diagnostics = diagnostics.ToList();
        }

        public PapyrusParseResult Parse()
        {
            var children = new List<PapyrusSyntaxNode>();
            while (!AtEnd)
            {
                var before = _position;
                children.Add(ParseDeclarationOrStatement());
                if (_position == before)
                {
                    Advance();
                }
            }

            var start = _allTokens[0].Span.Start;
            var end = _allTokens[^1].Span.End;
            var root = new PapyrusSyntaxNode(
                PapyrusSyntaxKind.Script,
                new PapyrusTextSpan(start, end),
                children: children,
                isPartial: _diagnostics.Any(value =>
                    value.Severity == PapyrusDiagnosticSeverity.Error));
            return new PapyrusParseResult(
                new PapyrusSyntaxTree(_source, _dialect, root, _allTokens),
                _diagnostics);
        }

        private PapyrusSyntaxNode ParseDeclarationOrStatement()
        {
            if (Is("scriptname")) return ParseScriptHeader();
            if (Is("import")) return ParseImport();
            if (Is("state") || Is("auto") && Peek(1).Text.Equals(
                    "state", StringComparison.OrdinalIgnoreCase))
                return ParseState();
            if (LooksLikeRoutine("function")) return ParseRoutine(PapyrusSyntaxKind.Function, "function", "endfunction");
            if (Is("event")) return ParseRoutine(PapyrusSyntaxKind.Event, "event", "endevent");
            if (LooksLikeProperty()) return ParseProperty();
            if (Is("if")) return ParseIf();
            if (Is("while")) return ParseBlock(PapyrusSyntaxKind.While, "endwhile", parseHeaderExpression: true);
            if (Is("return")) return ParseReturn();
            if (LooksLikeVariableDeclaration()) return ParseVariableDeclaration();
            return ParseExpressionOrAssignment();
        }

        private PapyrusSyntaxNode ParseState()
        {
            var modifiers = new List<string>();
            var start = Current;
            if (Match("auto")) modifiers.Add("auto");
            Match("state");
            var name = TakeName("state name");
            var children = new List<PapyrusSyntaxNode>();
            while (!AtEnd && !Is("endstate"))
            {
                children.Add(ParseDeclarationOrStatement());
            }
            Expect("endstate", "PAPPARSE006", "Expected 'endstate'.");
            return Node(PapyrusSyntaxKind.State, start, Previous, name.Text,
                modifiers: modifiers, children: children);
        }

        private PapyrusSyntaxNode ParseScriptHeader()
        {
            var start = Advance();
            var name = TakeName("script name");
            string? baseType = null;
            var modifiers = new List<string>();
            if (Match("extends")) baseType = TakeName("base script").Text;
            while (!AtEnd && SameLine(start, Current))
            {
                modifiers.Add(Advance().Text);
            }
            return Node(PapyrusSyntaxKind.ScriptHeader, start, Previous, name.Text, baseType, modifiers);
        }

        private PapyrusSyntaxNode ParseImport()
        {
            var start = Advance();
            var name = TakeName("imported script");
            return Node(PapyrusSyntaxKind.Import, start, name, name.Text);
        }

        private PapyrusSyntaxNode ParseProperty()
        {
            var start = Current;
            var type = Advance().Text;
            if (Match("["))
            {
                Expect("]", "PAPPARSE013", "Expected ']' in property array type.");
                type += "[]";
            }
            Match("property");
            var name = TakeName("property name");
            var modifiers = new List<string>();
            while (!AtEnd && SameLine(start, Current)
                   && !Is("endproperty"))
            {
                modifiers.Add(Advance().Text);
            }
            var children = new List<PapyrusSyntaxNode>();
            if (!modifiers.Any(value => value.Equals("auto", StringComparison.OrdinalIgnoreCase)
                    || value.Equals("autoreadonly", StringComparison.OrdinalIgnoreCase)))
            {
                while (!AtEnd && !Is("endproperty") && !StartsTopLevel(Current))
                {
                    children.Add(ParseDeclarationOrStatement());
                }
                Match("endproperty");
            }
            return Node(PapyrusSyntaxKind.Property, start, Previous, name.Text, type, modifiers, children);
        }

        private PapyrusSyntaxNode ParseRoutine(
            PapyrusSyntaxKind kind,
            string keyword,
            string endKeyword)
        {
            var start = Current;
            string? returnType = null;
            if (!Is(keyword))
            {
                returnType = Advance().Text;
                if (Match("["))
                {
                    Expect("]", "PAPPARSE014", "Expected ']' in return array type.");
                    returnType += "[]";
                }
            }
            Match(keyword);
            var name = TakeName($"{keyword} name");
            var children = new List<PapyrusSyntaxNode>();
            if (Match("("))
            {
                while (!AtEnd && !Is(")"))
                {
                    var parameterStart = Current;
                    var type = TakeName("parameter type");
                    var parameterType = type.Text;
                    if (Match("["))
                    {
                        Expect("]", "PAPPARSE015", "Expected ']' in parameter array type.");
                        parameterType += "[]";
                    }
                    var parameterName = TakeName("parameter name");
                    if (Match("=")) ParseExpression();
                    children.Add(Node(
                        PapyrusSyntaxKind.Parameter,
                        parameterStart,
                        Previous,
                        parameterName.Text,
                        parameterType));
                    if (!Match(",")) break;
                }
                Expect(")", "PAPPARSE004", "Expected ')' after parameter list.");
            }
            var modifiers = new List<string>();
            while (!AtEnd && SameLine(start, Current))
            {
                modifiers.Add(Advance().Text);
            }
            if (!modifiers.Any(value => value.Equals("native", StringComparison.OrdinalIgnoreCase)))
            {
                while (!AtEnd && !Is(endKeyword))
                {
                    children.Add(ParseDeclarationOrStatement());
                }
                Expect(endKeyword, "PAPPARSE005", $"Expected '{endKeyword}'.");
            }
            return Node(kind, start, Previous, name.Text, returnType, modifiers, children);
        }

        private PapyrusSyntaxNode ParseBlock(
            PapyrusSyntaxKind kind,
            string endKeyword,
            bool parseHeaderExpression = false)
        {
            var start = Advance();
            string? name = null;
            var children = new List<PapyrusSyntaxNode>();
            if (parseHeaderExpression)
            {
                children.Add(ParseExpression());
            }
            else
            {
                name = TakeName("state name").Text;
            }
            while (!AtEnd && !Is(endKeyword))
            {
                children.Add(ParseDeclarationOrStatement());
            }
            Expect(endKeyword, "PAPPARSE006", $"Expected '{endKeyword}'.");
            return Node(kind, start, Previous, name, children: children);
        }

        private PapyrusSyntaxNode ParseIf()
        {
            var start = Advance();
            var children = new List<PapyrusSyntaxNode> { ParseExpression() };
            while (!AtEnd && !Is("elseif") && !Is("else") && !Is("endif"))
            {
                children.Add(ParseDeclarationOrStatement());
            }
            while (Match("elseif"))
            {
                var branchStart = Previous;
                var branchChildren = new List<PapyrusSyntaxNode> { ParseExpression() };
                while (!AtEnd && !Is("elseif") && !Is("else") && !Is("endif"))
                {
                    branchChildren.Add(ParseDeclarationOrStatement());
                }
                children.Add(Node(PapyrusSyntaxKind.ElseIf, branchStart, Previous, children: branchChildren));
            }
            if (Match("else"))
            {
                var branchStart = Previous;
                var branchChildren = new List<PapyrusSyntaxNode>();
                while (!AtEnd && !Is("endif"))
                {
                    branchChildren.Add(ParseDeclarationOrStatement());
                }
                children.Add(Node(PapyrusSyntaxKind.Else, branchStart, Previous, children: branchChildren));
            }
            Expect("endif", "PAPPARSE007", "Expected 'endif'.");
            return Node(PapyrusSyntaxKind.If, start, Previous, children: children);
        }

        private PapyrusSyntaxNode ParseReturn()
        {
            var start = Advance();
            var children = AtEnd || !SameLine(start, Current)
                ? []
                : new[] { ParseExpression() };
            return Node(PapyrusSyntaxKind.Return, start, Previous, children: children);
        }

        private PapyrusSyntaxNode ParseVariableDeclaration()
        {
            var start = Current;
            var type = Advance().Text;
            if (Match("["))
            {
                Expect("]", "PAPPARSE008", "Expected ']' in array type.");
                type += "[]";
            }
            var name = TakeName("variable name");
            var children = Match("=")
                ? new[] { ParseExpression() }
                : [];
            return Node(PapyrusSyntaxKind.VariableDeclaration, start, Previous, name.Text, type, children: children);
        }

        private PapyrusSyntaxNode ParseExpressionOrAssignment()
        {
            var expression = ParseExpression();
            if (Match("=", "+=", "-=", "*=", "/="))
            {
                var operation = Previous;
                var value = ParseExpression();
                return Node(
                    PapyrusSyntaxKind.Assignment,
                    TokenAt(expression.Span.Start.Offset),
                    Previous,
                    value: operation.Text,
                    children: [expression, value]);
            }
            return new PapyrusSyntaxNode(
                PapyrusSyntaxKind.ExpressionStatement,
                expression.Span,
                children: [expression],
                isPartial: expression.IsPartial);
        }

        private PapyrusSyntaxNode ParseExpression(int parentPrecedence = 0)
        {
            PapyrusSyntaxNode left;
            var unary = UnaryPrecedence(Current.Text);
            if (unary > 0)
            {
                var operation = Advance();
                var operand = ParseExpression(unary);
                left = Node(PapyrusSyntaxKind.UnaryExpression, operation, Previous, value: operation.Text, children: [operand]);
            }
            else
            {
                left = ParsePrimary();
            }

            while (!AtEnd)
            {
                if (Match("."))
                {
                    var member = TakeName("member name");
                    left = Node(PapyrusSyntaxKind.MemberAccessExpression, TokenAt(left.Span.Start.Offset), member, member.Text, children: [left]);
                    continue;
                }
                if (Match("["))
                {
                    var index = ParseExpression();
                    Expect("]", "PAPPARSE009", "Expected ']' after index.");
                    left = Node(PapyrusSyntaxKind.IndexExpression, TokenAt(left.Span.Start.Offset), Previous, children: [left, index]);
                    continue;
                }
                if (Match("("))
                {
                    var arguments = new List<PapyrusSyntaxNode> { left };
                    while (!AtEnd && !Is(")"))
                    {
                        if ((Current.Kind is PapyrusTokenKind.Identifier
                                or PapyrusTokenKind.Keyword)
                            && Peek(1).Text == "=")
                        {
                            var argumentStart = Advance();
                            Advance();
                            var value = ParseExpression();
                            arguments.Add(Node(PapyrusSyntaxKind.NamedArgument,
                                argumentStart, Previous, argumentStart.Text,
                                children: [value]));
                        }
                        else
                        {
                            arguments.Add(ParseExpression());
                        }
                        if (!Match(",")) break;
                    }
                    Expect(")", "PAPPARSE010", "Expected ')' after arguments.");
                    left = Node(PapyrusSyntaxKind.CallExpression, TokenAt(left.Span.Start.Offset), Previous, name: CallName(left), children: arguments);
                    continue;
                }
                if (Match("as"))
                {
                    var type = TakeName("cast type");
                    left = Node(PapyrusSyntaxKind.CastExpression, TokenAt(left.Span.Start.Offset), type, value: type.Text, children: [left]);
                    continue;
                }

                var precedence = BinaryPrecedence(Current.Text);
                if (precedence == 0 || precedence <= parentPrecedence) break;
                var operation = Advance();
                var right = ParseExpression(precedence);
                left = Node(PapyrusSyntaxKind.BinaryExpression, TokenAt(left.Span.Start.Offset), Previous, value: operation.Text, children: [left, right]);
            }
            return left;
        }

        private PapyrusSyntaxNode ParsePrimary()
        {
            if (Match("new"))
            {
                var start = Previous;
                var type = TakeName("array element type");
                Expect("[", "PAPPARSE016", "Expected '[' after array element type.");
                var size = ParseExpression();
                Expect("]", "PAPPARSE017", "Expected ']' after array size.");
                return Node(
                    PapyrusSyntaxKind.ArrayCreationExpression,
                    start,
                    Previous,
                    value: type.Text,
                    children: [size]);
            }
            if (Match("("))
            {
                var start = Previous;
                var expression = ParseExpression();
                Expect(")", "PAPPARSE011", "Expected ')' after expression.");
                return Node(PapyrusSyntaxKind.ParenthesizedExpression, start, Previous, children: [expression]);
            }
            if (Current.Kind is PapyrusTokenKind.Number or PapyrusTokenKind.String
                || Is("true") || Is("false") || Is("none"))
            {
                var literal = Advance();
                return Node(PapyrusSyntaxKind.LiteralExpression, literal, literal, value: literal.Text);
            }
            if (Current.Kind is PapyrusTokenKind.Identifier or PapyrusTokenKind.Keyword)
            {
                var identifier = Advance();
                return Node(PapyrusSyntaxKind.IdentifierExpression, identifier, identifier, identifier.Text);
            }

            var bad = Advance();
            Error("PAPPARSE012", "Expected an expression.", bad.Span);
            return Node(PapyrusSyntaxKind.Unknown, bad, bad, value: bad.Text, isPartial: true);
        }

        private bool LooksLikeRoutine(string keyword) => Is(keyword)
            || Current.Kind is PapyrusTokenKind.Identifier or PapyrusTokenKind.Keyword
            && (Peek(1).Text.Equals(keyword, StringComparison.OrdinalIgnoreCase)
                || Peek(1).Text == "["
                && Peek(2).Text == "]"
                && Peek(3).Text.Equals(keyword, StringComparison.OrdinalIgnoreCase));

        private bool LooksLikeProperty() =>
            Current.Kind is PapyrusTokenKind.Identifier or PapyrusTokenKind.Keyword
            && (Peek(1).Text.Equals("property", StringComparison.OrdinalIgnoreCase)
                || Peek(1).Text == "["
                && Peek(2).Text == "]"
                && Peek(3).Text.Equals("property", StringComparison.OrdinalIgnoreCase));

        private bool LooksLikeVariableDeclaration() =>
            Current.Kind is PapyrusTokenKind.Identifier or PapyrusTokenKind.Keyword
            && (Peek(1).Kind == PapyrusTokenKind.Identifier
                || Peek(1).Text == "["
                && Peek(2).Text == "]"
                && Peek(3).Kind is PapyrusTokenKind.Identifier
                    or PapyrusTokenKind.Keyword);

        private static bool StartsTopLevel(PapyrusToken token) =>
            token.Text.Equals("scriptname", StringComparison.OrdinalIgnoreCase)
            || token.Text.Equals("import", StringComparison.OrdinalIgnoreCase)
            || token.Text.Equals("state", StringComparison.OrdinalIgnoreCase)
            || token.Text.Equals("event", StringComparison.OrdinalIgnoreCase)
            || token.Text.Equals("function", StringComparison.OrdinalIgnoreCase);

        private static string? CallName(PapyrusSyntaxNode expression) =>
            expression.Name ?? expression.Children.LastOrDefault()?.Name;

        private static int UnaryPrecedence(string operation) => operation.ToLowerInvariant() switch
        {
            "!" or "-" => 8,
            _ => 0,
        };

        private static int BinaryPrecedence(string operation) => operation.ToLowerInvariant() switch
        {
            "||" => 1,
            "&&" => 2,
            "==" or "!=" => 3,
            ">" or ">=" or "<" or "<=" => 4,
            "+" or "-" => 5,
            "*" or "/" or "%" => 6,
            _ => 0,
        };

        private PapyrusSyntaxNode Node(
            PapyrusSyntaxKind kind,
            PapyrusToken start,
            PapyrusToken end,
            string? name = null,
            string? value = null,
            IEnumerable<string>? modifiers = null,
            IEnumerable<PapyrusSyntaxNode>? children = null,
            bool isPartial = false) => new(
                kind,
                new PapyrusTextSpan(start.Span.Start,
                    end.Span.End.Offset < start.Span.Start.Offset
                        ? start.Span.End
                        : end.Span.End),
                name,
                value,
                modifiers,
                children,
                isPartial);

        private PapyrusToken TakeName(string purpose)
        {
            if (Current.Kind is PapyrusTokenKind.Identifier or PapyrusTokenKind.Keyword)
            {
                return Advance();
            }
            var token = Current;
            Error("PAPPARSE002", $"Expected {purpose}.", token.Span);
            return token;
        }

        private void Expect(string text, string code, string message)
        {
            if (!Match(text)) Error(code, message, Current.Span);
        }

        private void Error(string code, string message, PapyrusTextSpan span) =>
            _diagnostics.Add(new PapyrusDiagnostic(
                code,
                PapyrusDiagnosticSeverity.Error,
                message,
                span));

        private bool Match(params string[] values)
        {
            if (!values.Any(Is)) return false;
            Advance();
            return true;
        }

        private bool Is(string value) => Current.Text.Equals(
            value,
            StringComparison.OrdinalIgnoreCase);

        private static bool SameLine(PapyrusToken left, PapyrusToken right) =>
            left.Span.Start.Line == right.Span.Start.Line;

        private PapyrusToken TokenAt(int offset) => _tokens.First(value =>
            value.Span.Start.Offset == offset);

        private PapyrusToken Advance()
        {
            if (!AtEnd) _position++;
            return Previous;
        }

        private PapyrusToken Peek(int distance)
        {
            var index = Math.Min(_position + distance, _tokens.Length - 1);
            return _tokens[index];
        }

        private PapyrusToken Current => _tokens[Math.Min(_position, _tokens.Length - 1)];

        private PapyrusToken Previous => _tokens[Math.Max(0, _position - 1)];

        private bool AtEnd => Current.Kind == PapyrusTokenKind.EndOfFile;
    }
}
