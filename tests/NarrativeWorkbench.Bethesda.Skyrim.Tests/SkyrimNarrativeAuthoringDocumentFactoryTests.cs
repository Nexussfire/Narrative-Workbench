using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimNarrativeAuthoringDocumentFactoryTests
{
    [Fact]
    public void CopiesProjectionWithoutMutatingSourceAndPreservesLinks()
    {
        var source = new SkyrimTopologySourceIdentity(
            "000123:Test.esp",
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var projection = new SkyrimNarrativeProjection(
            "000001:Test.esp",
            [
                new SkyrimNarrativeNode(
                    "entry",
                    SkyrimNarrativeNodeKind.DialogueEntry,
                    "Start conversation",
                    [source],
                    SkyrimNarrativeSourceState.Resolved),
                new SkyrimNarrativeNode(
                    "terminal",
                    SkyrimNarrativeNodeKind.Terminal,
                    "Conversation ends",
                    [source],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [
                new SkyrimNarrativeConnection(
                    "entry-terminal",
                    "entry",
                    "terminal"),
            ],
            [],
            true);
        var originalNodes = projection.Nodes.ToArray();
        var originalConnections = projection.Connections.ToArray();

        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection,
            "Test.esp",
            @"C:\Games\Data\Test.esp",
            null,
            new Dictionary<string, AuthoringPoint>
            {
                ["entry"] = new(10, 20),
                ["terminal"] = new(300, 20),
            },
            DateTimeOffset.UnixEpoch);

        Assert.Equal(
            SkyrimNarrativeAuthoringDocumentFactory.SourceAdapterId,
            document.SourceAdapterId);
        Assert.Equal(2, document.Nodes.Count);
        Assert.Single(document.Connections);
        Assert.All(document.Nodes, node =>
        {
            Assert.True(node.IsSourceBacked);
            Assert.Equal(
                AuthoringChangeState.Unchanged,
                node.ChangeState);
            Assert.NotNull(node.SourceProjectionId);
            Assert.Contains(
                node.SourceLinks,
                link => link.Identity == source.Identifier);
        });
        Assert.Equal(
            new AuthoringPoint(10, 20),
            document.FindNode("entry")?.Position);
        Assert.Equal(originalNodes, projection.Nodes);
        Assert.Equal(originalConnections, projection.Connections);
        Assert.False(document.IsDirty);
    }

    [Fact]
    public void ExistingConnectionUsesStableDeclaredPins()
    {
        var source = new SkyrimTopologySourceIdentity(
            "source",
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var projection = new SkyrimNarrativeProjection(
            "quest",
            [
                new SkyrimNarrativeNode(
                    "entry",
                    SkyrimNarrativeNodeKind.DialogueEntry,
                    "Entry",
                    [source],
                    SkyrimNarrativeSourceState.Resolved),
                new SkyrimNarrativeNode(
                    "response",
                    SkyrimNarrativeNodeKind.NpcResponse,
                    "Response",
                    [source],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [
                new SkyrimNarrativeConnection(
                    "connection",
                    "entry",
                    "response"),
            ],
            [],
            true);

        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection,
            "Test.esp",
            null,
            null,
            new Dictionary<string, AuthoringPoint>());
        var connection = Assert.Single(document.Connections);

        Assert.Contains(
            document.FindNode(connection.SourceNodeId)!.Pins,
            pin => pin.PinId == connection.SourcePinId
                && pin.Direction == AuthoringPinDirection.Output);
        Assert.Contains(
            document.FindNode(connection.TargetNodeId)!.Pins,
            pin => pin.PinId == connection.TargetPinId
                && pin.Direction == AuthoringPinDirection.Input);
        var response = document.FindNode("response");
        Assert.True(response?.IsEditableInDraft);
        Assert.True(response?.SupportsDirectSourceDialogueEditing);
        Assert.Equal("Response", response?.DialogueText);
        Assert.Equal("Response", response?.OriginalDialogueText);
        Assert.Equal(source.Identifier, response?.SourceLinks.Single().Identity);
    }

    [Fact]
    public void SourceMenuProjectionPopulatesAuthoringFlowWithoutReplacingChoices()
    {
        var source = new SkyrimTopologySourceIdentity(
            "source", "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var projection = new SkyrimNarrativeProjection(
            "quest",
            [
                new SkyrimNarrativeNode("response",
                    SkyrimNarrativeNodeKind.NpcResponse, "Response", [source],
                    SkyrimNarrativeSourceState.Resolved),
                new SkyrimNarrativeNode("menu",
                    SkyrimNarrativeNodeKind.DialogueMenu, "Choices", [source],
                    SkyrimNarrativeSourceState.Resolved),
                new SkyrimNarrativeNode("choice",
                    SkyrimNarrativeNodeKind.PlayerChoice, "Ask", [source],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [new SkyrimNarrativeConnection("response-menu", "response", "menu",
                kind: SkyrimNarrativeConnectionKind.MenuTransition)],
            [], true,
            [new SkyrimDialogueMenuProjection(
                "menu", "response",
                [new SkyrimDialogueMenuChoiceProjection(
                    "choice", 0, "Ask", "DIAL Topic Text")],
                SkyrimDialogueMenuOrderStatus.Unproven,
                "Order is not proven.")]);

        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection, "Test.esp", null, null,
            new Dictionary<string, AuthoringPoint>());

        var menu = Assert.Single(document.NarrativeFlow.DialogueMenus);
        Assert.True(Guid.TryParse(menu.MenuId.Value, out _));
        Assert.Equal(menu.MenuId.Value, menu.MenuNodeId);
        Assert.Equal("menu",
            document.FindNode(menu.MenuNodeId)?.SourceProjectionId);
        Assert.Equal(DialogueMenuOrderBasis.ImportedUnproven,
            menu.OrderBasis);
        Assert.Equal("choice", Assert.Single(menu.Choices).ChoiceNodeId);
        Assert.Equal("choice", document.FindNode("choice")?.AuthoringNodeId);
        Assert.All(document.Nodes, node => Assert.True(node.IsSourceBacked));
    }
}
