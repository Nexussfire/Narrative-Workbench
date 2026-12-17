using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimNarrativePinPlanTests
{
    [Fact]
    public void BuildsDeterministicExactBindingsForSupportedRelationships()
    {
        var projection = Projection();
        var builder = new SkyrimNarrativePinPlanBuilder();

        var first = builder.Build(projection);
        var second = builder.Build(projection);

        Assert.Equal(
            first.Nodes.Select(NodeSignature),
            second.Nodes.Select(NodeSignature));
        Assert.Equal(first.Connections, second.Connections);
        AssertBinding(first, "flow", "start", "flow-in");
        AssertBinding(first, "gate", "applies-to", "conditions");
        AssertBinding(first, "link", "selected-path", "continue-into-topic");
        AssertBinding(first, "return", "selected-path", "return-to-menu");
        AssertBinding(first, "transition", "selected-path", "enter-menu");
        AssertBinding(first, "scene", "complete", "scene-into-topic");
        AssertBinding(first, "terminal", "continue", "end-flow");
    }

    [Fact]
    public void UnresolvedMappingRetainsContextWithoutFallback()
    {
        var identity = Identity("source");
        var projection = new SkyrimNarrativeProjection(
            "quest",
            [
                Node("choice", SkyrimNarrativeNodeKind.PlayerChoice, identity),
                Node("root", SkyrimNarrativeNodeKind.DialogueEntry, identity,
                    SkyrimDialogueEntryRole.BranchRoot),
            ],
            [new SkyrimNarrativeConnection(
                "bad-link",
                "choice",
                "root",
                kind: SkyrimNarrativeConnectionKind.ReturnOrLink)],
            [],
            true);

        var binding = new SkyrimNarrativePinPlanBuilder()
            .Build(projection)
            .GetConnection("bad-link");

        Assert.Equal(SkyrimNarrativePinBindingStatus.Unresolved, binding.Status);
        Assert.Equal("selected-path", binding.SourcePinId);
        Assert.Null(binding.TargetPinId);
        Assert.Contains("ContinueIntoTopic", binding.Diagnostic,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("conditions:Conditions", binding.Diagnostic);
    }

    [Fact]
    public void DuplicateCompatiblePinsAreAmbiguous()
    {
        var projection = Projection();
        var binding = new SkyrimNarrativePinPlanBuilder(
                new DuplicateStartPinRegistry())
            .Build(projection)
            .GetConnection("flow");

        Assert.Equal(SkyrimNarrativePinBindingStatus.Ambiguous, binding.Status);
        Assert.Null(binding.SourcePinId);
        Assert.Contains("Multiple Output pins", binding.Diagnostic);
    }

    private static SkyrimNarrativeProjection Projection()
    {
        var identity = Identity("source");
        return new SkyrimNarrativeProjection(
            "quest",
            [
                Node("entry", SkyrimNarrativeNodeKind.DialogueEntry, identity,
                    SkyrimDialogueEntryRole.BranchRoot),
                Node("response", SkyrimNarrativeNodeKind.NpcResponse, identity),
                Node("condition", SkyrimNarrativeNodeKind.ConditionGate, identity),
                Node("choice", SkyrimNarrativeNodeKind.PlayerChoice, identity),
                Node("continuation", SkyrimNarrativeNodeKind.DialogueEntry,
                    identity, SkyrimDialogueEntryRole.ContinuationEntry),
                Node("menu", SkyrimNarrativeNodeKind.DialogueMenu, identity),
                Node("other-menu", SkyrimNarrativeNodeKind.DialogueMenu, identity),
                Node("scene-source", SkyrimNarrativeNodeKind.SceneTransition,
                    identity),
                Node("scene-entry", SkyrimNarrativeNodeKind.DialogueEntry,
                    identity, SkyrimDialogueEntryRole.SceneEntry),
                Node("terminal-node", SkyrimNarrativeNodeKind.Terminal, identity),
            ],
            [
                new SkyrimNarrativeConnection("flow", "entry", "response"),
                new SkyrimNarrativeConnection("gate", "condition", "response",
                    kind: SkyrimNarrativeConnectionKind.Gate),
                new SkyrimNarrativeConnection("link", "choice", "continuation",
                    kind: SkyrimNarrativeConnectionKind.ReturnOrLink),
                new SkyrimNarrativeConnection("return", "choice", "menu",
                    kind: SkyrimNarrativeConnectionKind.MenuReturn),
                new SkyrimNarrativeConnection("transition", "choice", "other-menu",
                    kind: SkyrimNarrativeConnectionKind.MenuTransition),
                new SkyrimNarrativeConnection("scene", "scene-source", "scene-entry",
                    kind: SkyrimNarrativeConnectionKind.Scene),
                new SkyrimNarrativeConnection(
                    "terminal", "response", "terminal-node"),
            ],
            [],
            true);
    }

    private static SkyrimNarrativeNode Node(
        string id,
        SkyrimNarrativeNodeKind kind,
        SkyrimTopologySourceIdentity identity,
        SkyrimDialogueEntryRole roles = SkyrimDialogueEntryRole.Unknown) =>
        new(id, kind, id, [identity], SkyrimNarrativeSourceState.Resolved,
            entryRoles: roles);

    private static SkyrimTopologySourceIdentity Identity(string id) => new(
        id,
        "Test.esp",
        SkyrimTopologySourceScope.PresentInSelectedPlugin);

    private static string NodeSignature(SkyrimNarrativeNodePinPlan node) =>
        $"{node.NodeIdentifier}|{node.NodeKind}|"
        + string.Join(",", node.Pins.Select(pin =>
            $"{pin.PinId}:{pin.Direction}:{pin.Semantic}"));

    private static void AssertBinding(
        SkyrimNarrativePinPlan plan,
        string id,
        string sourcePin,
        string targetPin)
    {
        var binding = plan.GetConnection(id);
        Assert.Equal(SkyrimNarrativePinBindingStatus.Resolved, binding.Status);
        Assert.Equal(sourcePin, binding.SourcePinId);
        Assert.Equal(targetPin, binding.TargetPinId);
        Assert.Null(binding.Diagnostic);
    }

    private sealed class DuplicateStartPinRegistry : IAuthoringPinRegistry
    {
        public IReadOnlyList<AuthoringPinDefinition> GetPins(
            AuthoringNodeKind kind,
            bool hasIncomingConnection,
            bool hasOutgoingConnection,
            bool hasConditionFailBranch = false,
            DialogueEntryRole entryRoles = DialogueEntryRole.BranchRoot)
        {
            var pins = AuthoringPinRegistry.Default.GetPins(
                kind,
                hasIncomingConnection,
                hasOutgoingConnection,
                hasConditionFailBranch,
                entryRoles).ToList();
            if (kind == AuthoringNodeKind.DialogueEntry)
            {
                pins.Add(new AuthoringPinDefinition(
                    "second-start",
                    "Second start",
                    AuthoringPinDirection.Output,
                    AuthoringPinSemantic.Start));
            }
            return pins.AsReadOnly();
        }
    }
}
