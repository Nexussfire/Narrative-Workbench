using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class ActorSourceDialogueTreeBuilderTests
{
    [Fact]
    public void BuildsStableTreeAndRepresentsCycleAsReference()
    {
        var source = new SkyrimTopologySourceIdentity(
            "info:1",
            "Skyrim.esm",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var projection = new SkyrimNarrativeProjection(
            "quest:1",
            [
                new SkyrimNarrativeNode(
                    "entry",
                    SkyrimNarrativeNodeKind.DialogueEntry,
                    "Greeting",
                    [source],
                    SkyrimNarrativeSourceState.Resolved),
                new SkyrimNarrativeNode(
                    "response",
                    SkyrimNarrativeNodeKind.NpcResponse,
                    "Hello",
                    [source],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [
                new SkyrimNarrativeConnection("a", "entry", "response"),
                new SkyrimNarrativeConnection(
                    "b",
                    "response",
                    "entry",
                    kind: SkyrimNarrativeConnectionKind.ReturnOrLink),
            ],
            [],
            false);

        var roots = ActorSourceDialogueTreeBuilder.Build(projection);

        var root = Assert.Single(roots);
        Assert.Equal("entry", root.Identifier);
        var response = Assert.Single(root.Children);
        Assert.Equal("response", response.Identifier);
        var cycle = Assert.Single(response.Children);
        Assert.Equal("Reference", cycle.Kind);
        Assert.Contains("Greeting", cycle.Label);
    }
}
