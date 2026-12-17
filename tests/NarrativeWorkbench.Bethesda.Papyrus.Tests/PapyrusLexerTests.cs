using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class PapyrusLexerTests
{
    [Fact]
    public void PreservesTriviaEscapesOperatorsAndCrLfSpans()
    {
        const string source = "If value >= 10 && name != \"A\\\"B\" ; note\r\nEndIf";

        var result = new PapyrusLexer().Lex(source);

        Assert.Equal(source, string.Concat(result.Tokens.Select(value => value.Text)));
        Assert.Contains(result.Tokens, value => value.Text == ">=");
        Assert.Contains(result.Tokens, value => value.Text == "&&");
        Assert.Contains(result.Tokens, value => value.Text == "!=");
        Assert.Contains(result.Tokens, value => value.Kind == PapyrusTokenKind.Comment);
        var end = result.Tokens.Single(value => value.Text == "EndIf");
        Assert.Equal(2, end.Span.Start.Line);
        Assert.Equal(1, end.Span.Start.Column);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void KeywordsAreCaseInsensitiveWithoutChangingSourceText()
    {
        var token = new PapyrusLexer().Lex("ScRiPtNaMe Test").Tokens[0];

        Assert.Equal(PapyrusTokenKind.Keyword, token.Kind);
        Assert.Equal("ScRiPtNaMe", token.Text);
    }

    [Fact]
    public void PreservesMultilineBlockCommentsAndTheirSpans()
    {
        const string source = ";/ first\r\nsecond /;\r\nScriptname Test";

        var result = new PapyrusLexer().Lex(source);

        var comment = Assert.Single(result.Tokens, value =>
            value.Kind == PapyrusTokenKind.Comment);
        Assert.Equal(";/ first\r\nsecond /;", comment.Text);
        Assert.Equal(1, comment.Span.Start.Line);
        Assert.Equal(2, comment.Span.End.Line);
        Assert.Equal(source, string.Concat(result.Tokens.Select(value => value.Text)));
        Assert.Empty(result.Diagnostics);
    }
}
