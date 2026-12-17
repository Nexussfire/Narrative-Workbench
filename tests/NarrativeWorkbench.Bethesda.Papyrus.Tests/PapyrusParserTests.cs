using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class PapyrusParserTests
{
    [Fact]
    public void ParsesScriptDeclarationsStateControlFlowAndCalls()
    {
        const string source = """
            Scriptname Example extends Quest Hidden
            Import Utility
            Actor Property Speaker Auto
            State Active
              Event OnBeginState()
                int count = 1
                If count + 2 * 3 >= 7
                  Speaker.SetRelationshipRank(Game.GetPlayer(), 1)
                ElseIf count == 0
                  Return
                Else
                  count = count as int
                EndIf
              EndEvent
            EndState
            """;

        var result = new PapyrusParser().Parse(source);
        var nodes = result.Tree.Root.DescendantsAndSelf().ToArray();

        Assert.Equal(source, result.Tree.SourceText);
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.ScriptHeader
            && value.Name == "Example" && value.Value == "Quest");
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.Property
            && value.Name == "Speaker" && value.Value == "Actor");
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.State
            && value.Name == "Active");
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.Event
            && value.Name == "OnBeginState");
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.CallExpression
            && value.Name == "SetRelationshipRank");
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.CastExpression);
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.ElseIf);
        Assert.DoesNotContain(result.Diagnostics,
            value => value.Severity == PapyrusDiagnosticSeverity.Error);
    }

    [Fact]
    public void RecoversFromMalformedSourceWithPartialTreeAndDiagnostic()
    {
        var result = new PapyrusParser().Parse(
            "Scriptname Broken extends Quest\nFunction Test(Actor who\nIf (who\nEndFunction");

        Assert.NotEmpty(result.Tree.Root.Children);
        Assert.True(result.HasErrors);
        Assert.NotEmpty(result.Diagnostics);
    }

    [Fact]
    public void ParsesArrayTypesIndexingWhileAndArrayReturnTypes()
    {
        const string source = """
            Scriptname Arrays
            Actor[] Property Cast Auto
            Actor[] Function Pick(Actor[] candidates, int index)
              Actor[] local = candidates
              While index > 0
                index -= 1
              EndWhile
              Return local[index]
            EndFunction
            """;

        var result = new PapyrusParser().Parse(source);
        var nodes = result.Tree.Root.DescendantsAndSelf().ToArray();

        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.Property
            && value.Value == "Actor[]");
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.Function
            && value.Value == "Actor[]");
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.Parameter
            && value.Name == "candidates" && value.Value == "Actor[]");
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.VariableDeclaration
            && value.Name == "local" && value.Value == "Actor[]");
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.While);
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.IndexExpression);
        Assert.DoesNotContain(result.Diagnostics,
            value => value.Severity == PapyrusDiagnosticSeverity.Error);
    }

    [Fact]
    public void FutureDialectSelectionIsExplicitlyRejected()
    {
        Assert.Throws<NotSupportedException>(() => new PapyrusParser().Parse(
            "Scriptname Test",
            PapyrusDialect.Fallout4));
    }

    [Fact]
    public void ParsesBraceCommentsNamedArgumentsContinuationsAndIndexedAssignments()
    {
        const string source = """
            Scriptname CorpusSample extends Quest
            { Documentation with apostrophe's, question marks?, and punctuation. }
            Actor[] Property Cast Auto
            Function Test(int index)
              Cast[index].SetRelationshipRank(akOther = Game.GetPlayer(), aiRank = 1)
              If index > 0 \
                && Cast[index] != None
                Cast[index] = Game.GetPlayer()
              EndIf
            EndFunction
            """;

        var result = new PapyrusParser().Parse(source);
        var nodes = result.Tree.Root.DescendantsAndSelf().ToArray();

        Assert.False(result.HasErrors);
        Assert.Contains(result.Tree.Tokens, value => value.Kind == PapyrusTokenKind.Comment
            && value.Text.StartsWith('{'));
        Assert.Contains(result.Tree.Tokens, value =>
            value.Kind == PapyrusTokenKind.LineContinuation);
        Assert.Equal(2, nodes.Count(value => value.Kind == PapyrusSyntaxKind.NamedArgument));
        Assert.Contains(nodes, value => value.Kind == PapyrusSyntaxKind.Assignment);
    }

    [Fact]
    public void InternalRecoveryNeverThrowsForMalformedSource()
    {
        var result = new PapyrusParser().Parse(
            "Scriptname Broken\nFunction F()\n(Thing as Quest).Value =\nEndFunction");

        Assert.NotNull(result.Tree);
        Assert.True(result.HasErrors);
    }
}
