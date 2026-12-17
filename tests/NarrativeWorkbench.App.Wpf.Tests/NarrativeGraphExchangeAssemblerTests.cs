using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class NarrativeGraphExchangeAssemblerTests
{
    [Fact]
    public void SourceInfoBundlePreservesCandidateEvidenceAndProvenMembers()
    {
        var nodes = new[]
        {
            Node("menu", SkyrimNarrativeNodeKind.DialogueMenu, "Choices"),
            Node("choice", SkyrimNarrativeNodeKind.PlayerChoice,
                "Where can we find Alduin's Wall?"),
            Node("entry", SkyrimNarrativeNodeKind.DialogueEntry,
                "Alduin's Wall location"),
            Node("response", SkyrimNarrativeNodeKind.NpcResponse,
                "It is in Sky Haven Temple."),
            Node("condition", SkyrimNarrativeNodeKind.ConditionGate,
                "GetStage >= 30"),
        };
        var connections = new[]
        {
            Connection("entry-response", "entry", "response",
                SkyrimNarrativeConnectionKind.EntryCandidate),
            Connection("gate", "condition", "response",
                SkyrimNarrativeConnectionKind.Gate),
            Connection("response-menu", "response", "menu"),
        };
        var context = Context(
            nodes,
            [
                new SkyrimNarrativeTurnConnectionContext(
                    "entry-response",
                    SkyrimNarrativeTurnRelationshipKind.EntryCandidate,
                    SkyrimNarrativeEvidenceStatus.Unproven,
                    0),
                new SkyrimNarrativeTurnConnectionContext(
                    "gate",
                    SkyrimNarrativeTurnRelationshipKind.ConditionGate,
                    SkyrimNarrativeEvidenceStatus.Proven),
                new SkyrimNarrativeTurnConnectionContext(
                    "response-menu",
                    SkyrimNarrativeTurnRelationshipKind.MenuTransition,
                    SkyrimNarrativeEvidenceStatus.Proven),
            ]);
        var menu = new SkyrimDialogueMenuProjection(
            "menu",
            "response",
            [new SkyrimDialogueMenuChoiceProjection(
                "choice",
                0,
                "Where can we find Alduin's Wall?",
                "DIAL Topic Text")],
            SkyrimDialogueMenuOrderStatus.Unproven,
            "Explicit route; presentation order is unproven.");
        var projection = new SkyrimNarrativeProjection(
            "quest",
            nodes,
            connections,
            [],
            true,
            [menu],
            context);

        var presentation = NarrativeGraphExchangeAssembler.Build(
            projection,
            context);
        var exchange = presentation.Exchanges.Single(value =>
            value.AnchorNodeIdentifier == "response");

        Assert.Equal("It is in Sky Haven Temple.", exchange.HeaderText);
        Assert.Contains("INFO candidate order unproven", exchange.EvidenceText);
        Assert.Contains("response", exchange.MemberNodeIdentifiers);
        Assert.Contains("condition", exchange.MemberNodeIdentifiers);
        Assert.Contains("menu", exchange.MemberNodeIdentifiers);
        Assert.DoesNotContain("entry", exchange.MemberNodeIdentifiers);
        Assert.DoesNotContain("choice", exchange.MemberNodeIdentifiers);
        Assert.Equal("menu", presentation.ChoiceMenuByNode["choice"]);
    }

    [Fact]
    public void PartialMenuTransitionDoesNotForceMenuIntoInfoBundle()
    {
        var nodes = new[]
        {
            Node("response", SkyrimNarrativeNodeKind.NpcResponse,
                "Resolved response"),
            Node("menu", SkyrimNarrativeNodeKind.DialogueMenu,
                "Unresolved menu"),
        };
        var connection = Connection(
            "response-menu",
            "response",
            "menu");
        var context = Context(
            nodes,
            [new SkyrimNarrativeTurnConnectionContext(
                "response-menu",
                SkyrimNarrativeTurnRelationshipKind.MenuTransition,
                SkyrimNarrativeEvidenceStatus.Partial)]);
        var menu = new SkyrimDialogueMenuProjection(
            "menu",
            "response",
            [],
            SkyrimDialogueMenuOrderStatus.Unproven,
            "Ownership evidence is partial.");
        var projection = new SkyrimNarrativeProjection(
            "quest",
            nodes,
            [connection],
            [],
            false,
            [menu],
            context);

        var exchange = Assert.Single(
            NarrativeGraphExchangeAssembler.Build(projection, context)
                .Exchanges);

        Assert.Equal("Resolved response", exchange.HeaderText);
        Assert.Equal(["response"], exchange.MemberNodeIdentifiers);
        Assert.DoesNotContain("menu", exchange.MemberNodeIdentifiers);
    }

    private static SkyrimNarrativeConversationContext Context(
        IEnumerable<SkyrimNarrativeNode> nodes,
        IEnumerable<SkyrimNarrativeTurnConnectionContext> connections)
    {
        var nodeContexts = nodes.Select(node =>
            new SkyrimNarrativeTurnNodeContext(
                node.ProjectionIdentifier,
                node.Kind switch
                {
                    SkyrimNarrativeNodeKind.DialogueEntry =>
                        SkyrimNarrativeTurnNodeRole.Prompt,
                    SkyrimNarrativeNodeKind.DialogueMenu =>
                        SkyrimNarrativeTurnNodeRole.ChoiceSet,
                    SkyrimNarrativeNodeKind.PlayerChoice =>
                        SkyrimNarrativeTurnNodeRole.Choice,
                    SkyrimNarrativeNodeKind.NpcResponse =>
                        SkyrimNarrativeTurnNodeRole.Response,
                    SkyrimNarrativeNodeKind.ConditionGate =>
                        SkyrimNarrativeTurnNodeRole.Condition,
                    _ => SkyrimNarrativeTurnNodeRole.Unknown,
                },
                "region:test",
                node.ProjectionIdentifier,
                node.Kind == SkyrimNarrativeNodeKind.NpcResponse
                    ? SkyrimNarrativeEvidenceStatus.Unproven
                    : SkyrimNarrativeEvidenceStatus.Proven));
        return new SkyrimNarrativeConversationContext(
            [new SkyrimNarrativeRegionDescriptor(
                "region:test",
                "Conversation",
                SkyrimNarrativeRegionEvidenceKind.DialogueView,
                SkyrimNarrativeEvidenceStatus.Proven,
                nodes.Select(node => node.ProjectionIdentifier))],
            nodeContexts,
            connections,
            []);
    }

    private static SkyrimNarrativeNode Node(
        string id,
        SkyrimNarrativeNodeKind kind,
        string label) => new(
            id,
            kind,
            label,
            [new SkyrimTopologySourceIdentity(
                $"source:{id}",
                "Test.esp",
                SkyrimTopologySourceScope.PresentInSelectedPlugin)],
            SkyrimNarrativeSourceState.Resolved);

    private static SkyrimNarrativeConnection Connection(
        string id,
        string source,
        string target,
        SkyrimNarrativeConnectionKind kind =
            SkyrimNarrativeConnectionKind.Flow) => new(
                id,
                source,
                target,
                kind: kind);
}
