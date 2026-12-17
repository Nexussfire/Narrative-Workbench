using Mutagen.Bethesda.Plugins;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class TypedDialogueRelationshipTests
{
    [Theory]
    [InlineData(true, false, false, "Shared")]
    [InlineData(false, true, false, "SceneOwned")]
    [InlineData(false, false, true, "ExternalOrUnresolvedOwner")]
    [InlineData(false, false, false, "Unknown")]
    public void OmittedInfoClassificationIsExplicit(
        bool shared,
        bool sceneOwned,
        bool hasOwner,
        string expected)
    {
        Assert.Equal(expected, SkyrimOmittedInfoClassifier.Classify(
            shared, sceneOwned, hasOwner).ToString());
    }

    [Fact]
    public void PreviousDialogRejectsAbsentAndNullSentinel()
    {
        Assert.False(SkyrimPreviousDialogReference.TryGetRecorded(
            null,
            out _));
        Assert.False(SkyrimPreviousDialogReference.TryGetRecorded(
            FormKey.Null,
            out _));

        var expected = new FormKey(ModKey.FromNameAndExtension("Test.esp"), 1);
        Assert.True(SkyrimPreviousDialogReference.TryGetRecorded(
            expected,
            out var actual));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ProjectionPreservesEntryFacetsOrderAndGoodbyeContinuation()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var branch = Element("branch", SkyrimTopologyElementKind.DialogueBranch);
        var root = Element("root", SkyrimTopologyElementKind.DialogueTopic);
        var continuation = Element("continuation",
            SkyrimTopologyElementKind.DialogueTopic,
            new Dictionary<string, string>
            {
                ["TopicSubtype"] = "SharedInfo",
                ["SourcePattern"] = "Shared",
            });
        var late = Element("late", SkyrimTopologyElementKind.DialogueInfo,
            new Dictionary<string, string> { ["SourceOrder"] = "1" });
        var early = Element("early", SkyrimTopologyElementKind.DialogueInfo,
            new Dictionary<string, string>
            {
                ["SourceOrder"] = "0",
                ["Goodbye"] = bool.TrueString,
            });
        var topology = Topology(
            [quest, branch, root, continuation, late, early],
            [
                Link(branch, SkyrimTopologyRelationshipKind.LinksTo, root),
                Link(root, SkyrimTopologyRelationshipKind.Contains, late),
                Link(root, SkyrimTopologyRelationshipKind.Contains, early),
                Link(early, SkyrimTopologyRelationshipKind.LinksTo,
                    continuation),
            ]);

        var projection = SkyrimNarrativeProjectionMapper.Map(topology);
        var rootNode = projection.FindNode("dialogue-entry:root")!;
        var continuationNode = projection.FindNode(
            "dialogue-entry:continuation")!;
        var earlyNode = projection.FindNode("npc-response:early")!;

        Assert.True(rootNode.EntryRoles.HasFlag(
            SkyrimDialogueEntryRole.BranchRoot));
        Assert.True(continuationNode.EntryRoles.HasFlag(
            SkyrimDialogueEntryRole.ContinuationEntry));
        Assert.True(continuationNode.EntryRoles.HasFlag(
            SkyrimDialogueEntryRole.SharedEntry));
        Assert.Equal(SkyrimDialogueSourcePattern.Shared,
            continuationNode.SourcePattern);
        Assert.True(earlyNode.EndsConversationFlag);
        Assert.True(earlyNode.HasContinuation);
        Assert.Contains(projection.Connections, connection =>
            connection.SourceNodeIdentifier == "dialogue-entry:root"
            && connection.TargetNodeIdentifier == "npc-response:early");
        Assert.Contains(projection.Connections, connection =>
            connection.SourceNodeIdentifier == "npc-response:early"
            && connection.TargetNodeIdentifier == "dialogue-menu:early"
            && connection.Kind == SkyrimNarrativeConnectionKind.MenuTransition);
        Assert.Contains(projection.Connections, connection =>
            connection.TargetNodeIdentifier == "dialogue-entry:continuation"
            && connection.Kind == SkyrimNarrativeConnectionKind.ReturnOrLink);
    }

    [Fact]
    public void ImportPreservesTypedRelationshipAndSemanticPins()
    {
        var source = Identity("source");
        var projection = new SkyrimNarrativeProjection(
            "quest",
            [
                new SkyrimNarrativeNode("choice",
                    SkyrimNarrativeNodeKind.PlayerChoice, "Choice", [source],
                    SkyrimNarrativeSourceState.Resolved),
                new SkyrimNarrativeNode("entry",
                    SkyrimNarrativeNodeKind.DialogueEntry, "Continuation",
                    [source], SkyrimNarrativeSourceState.Resolved,
                    entryRoles: SkyrimDialogueEntryRole.ContinuationEntry),
            ],
            [new SkyrimNarrativeConnection("link", "choice", "entry",
                kind: SkyrimNarrativeConnectionKind.ReturnOrLink)],
            [],
            true);

        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection, "Test.esp", null, null,
            new Dictionary<string, AuthoringPoint>());
        var connection = Assert.Single(document.Connections);

        Assert.Equal(ConditionConnectionKind.ReturnOrLink, connection.Kind);
        Assert.Equal("selected-path", connection.SourcePinId);
        Assert.Equal("continue-into-topic", connection.TargetPinId);
        Assert.Equal(1, document.ImportAudit?.ValidTypedMappings);
        Assert.Equal(0, document.ImportAudit?.GrammarRejections);
    }

    [Fact]
    public void ImportMapsEntryCandidateToExistingAuthoringFlow()
    {
        var source = Identity("source");
        var projection = new SkyrimNarrativeProjection(
            "quest",
            [
                new SkyrimNarrativeNode("entry",
                    SkyrimNarrativeNodeKind.DialogueEntry, "Entry", [source],
                    SkyrimNarrativeSourceState.Resolved,
                    entryRoles: SkyrimDialogueEntryRole.BranchRoot),
                new SkyrimNarrativeNode("response",
                    SkyrimNarrativeNodeKind.NpcResponse, "Response", [source],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [new SkyrimNarrativeConnection(
                "entry-candidate",
                "entry",
                "response",
                kind: SkyrimNarrativeConnectionKind.EntryCandidate)],
            [],
            true);

        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection,
            "Test.esp",
            null,
            null,
            new Dictionary<string, AuthoringPoint>());

        var connection = Assert.Single(document.Connections);
        Assert.Equal(ConditionConnectionKind.Flow, connection.Kind);
        Assert.Equal("start", connection.SourcePinId);
        Assert.Equal("flow-in", connection.TargetPinId);
        Assert.Equal(1, document.ImportAudit?.ValidTypedMappings);
        Assert.Equal(0, document.ImportAudit?.GrammarRejections);
    }

    [Fact]
    public void ImportMismatchIsAuditedWithoutBlockingDocument()
    {
        var source = Identity("source");
        var projection = new SkyrimNarrativeProjection(
            "quest",
            [
                new SkyrimNarrativeNode("choice",
                    SkyrimNarrativeNodeKind.PlayerChoice, "Choice", [source],
                    SkyrimNarrativeSourceState.Resolved),
                new SkyrimNarrativeNode("root",
                    SkyrimNarrativeNodeKind.DialogueEntry, "Root", [source],
                    SkyrimNarrativeSourceState.Resolved,
                    entryRoles: SkyrimDialogueEntryRole.BranchRoot),
            ],
            [new SkyrimNarrativeConnection("bad-link", "choice", "root",
                kind: SkyrimNarrativeConnectionKind.ReturnOrLink)],
            [],
            true);

        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection, "Test.esp", null, null,
            new Dictionary<string, AuthoringPoint>());

        Assert.Equal(2, document.Nodes.Count);
        Assert.Empty(document.Connections);
        Assert.Equal(1, document.ImportAudit?.UnresolvedMappings);
        Assert.Contains(document.ImportAudit!.Diagnostics, diagnostic =>
            diagnostic.Code == "IMPORT_SEMANTIC_PIN_MISSING");
    }

    private static SkyrimQuestTopology Topology(
        IEnumerable<SkyrimTopologyElement> elements,
        IEnumerable<SkyrimTopologyRelationship> relationships) => new(
            "quest", elements, relationships,
            new SkyrimQuestTopologyCompleteness(true, "Synthetic", []), []);

    private static SkyrimTopologyElement Element(
        string id,
        SkyrimTopologyElementKind kind,
        IReadOnlyDictionary<string, string>? metadata = null) =>
        new(Identity(id), kind, id, metadata);

    private static SkyrimTopologySourceIdentity Identity(string id) => new(
        id, "Test.esp", SkyrimTopologySourceScope.PresentInSelectedPlugin);

    private static SkyrimTopologyRelationship Link(
        SkyrimTopologyElement source,
        SkyrimTopologyRelationshipKind kind,
        SkyrimTopologyElement target) => new(
            source.SourceIdentifier, kind, target.SourceIdentifier);
}
