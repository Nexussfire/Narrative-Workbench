using System.Text;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class NarrativeFlow3B3BTests
{
    [Fact]
    public void CompositeConversationCreationUndoRedoPreservesEveryIdentity()
    {
        var session = Session();
        var result = session.CreateConversationWithInitialNode(
            "Opening", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Required, DialogueOccurrence.Once,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(20, 30));

        Assert.Single(session.Document.NarrativeFlow.Conversations);
        Assert.Single(session.Document.Nodes);
        Assert.True(session.Undo());
        Assert.Empty(session.Document.NarrativeFlow.Conversations);
        Assert.Empty(session.Document.Nodes);
        Assert.True(session.Redo());
        Assert.Equal(result.ConversationId,
            Assert.Single(session.Document.NarrativeFlow.Conversations).ConversationId);
        Assert.Equal(result.Node.AuthoringNodeId,
            Assert.Single(session.Document.Nodes).AuthoringNodeId);
    }

    [Fact]
    public void ConversationOrderIsExplicitAndRoundTripsInVersion13()
    {
        var session = Session();
        var editor = new NarrativeFlowAuthoringService();
        var first = Conversation(session.Document, "First", order: 0);
        var second = Conversation(session.Document, "Second", order: 10);
        session.EditNarrativeFlow(document => editor.AddConversation(document, first));
        session.EditNarrativeFlow(document => editor.AddConversation(document, second));
        session.EditNarrativeFlow(document => editor.MoveConversation(document, second.ConversationId, 0));

        var bytes = new NarrativeAuthoringDocumentSerializer().Serialize(session.Document);
        var reopened = new NarrativeAuthoringDocumentSerializer().Deserialize(bytes, "memory.nwdraft");

        Assert.Equal(13, reopened.FormatVersion);
        Assert.Equal([second.ConversationId, first.ConversationId],
            reopened.NarrativeFlow.Conversations.Select(value => value.ConversationId));
        Assert.Equal([0, 10], reopened.NarrativeFlow.Conversations.Select(value => value.Order));
    }

    [Fact]
    public void Version11MigratesConversationOrderDeterministically()
    {
        var session = Session();
        var editor = new NarrativeFlowAuthoringService();
        session.EditNarrativeFlow(document => editor.AddConversation(document,
            Conversation(document, "One", order: 40)));
        session.EditNarrativeFlow(document => editor.AddConversation(document,
            Conversation(document, "Two", order: 80)));
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var json = Encoding.UTF8.GetString(serializer.Serialize(session.Document))
            .Replace("\"formatVersion\": 13", "\"formatVersion\": 11", StringComparison.Ordinal);

        var migrated = serializer.Deserialize(Encoding.UTF8.GetBytes(json), "v11.nwdraft");

        Assert.Equal([0, 10], migrated.NarrativeFlow.Conversations.Select(value => value.Order));
    }

    [Fact]
    public void FlatPredicateRetainsIdentityAcrossEditUndoAndRedo()
    {
        var session = Session();
        var editor = new NarrativeFlowAuthoringService();
        var conversation = Conversation(session.Document, "Gate");
        session.EditNarrativeFlow(document => editor.AddConversation(document, conversation));
        var predicateId = AvailabilityPredicateId.Create();
        var predicate = new ConversationAvailabilityPredicate(
            predicateId, session.Document.AuthoringQuestId, conversation.ConversationId,
            AvailabilityPredicateKind.UnresolvedIntent, description: "Initial evidence");
        session.EditNarrativeFlow(document => editor.UpsertPredicate(document, predicate));
        var edited = new ConversationAvailabilityPredicate(
            predicateId, session.Document.AuthoringQuestId, conversation.ConversationId,
            AvailabilityPredicateKind.UnresolvedIntent, description: "Clarified evidence");
        session.EditNarrativeFlow(document => editor.UpsertPredicate(document, edited));

        Assert.Equal("Clarified evidence", Assert.Single(session.Document.NarrativeFlow.AvailabilityPredicates).Description);
        Assert.True(session.Undo());
        Assert.Equal(predicateId, Assert.Single(session.Document.NarrativeFlow.AvailabilityPredicates).PredicateId);
        Assert.Equal("Initial evidence", Assert.Single(session.Document.NarrativeFlow.AvailabilityPredicates).Description);
        Assert.True(session.Redo());
        Assert.Equal(predicateId, Assert.Single(session.Document.NarrativeFlow.AvailabilityPredicates).PredicateId);
    }

    [Theory]
    [InlineData(AuthoringSourcePatternKind.Shared)]
    [InlineData(AuthoringSourcePatternKind.SceneOwned)]
    [InlineData(AuthoringSourcePatternKind.ExternalOrUnresolved)]
    [InlineData(AuthoringSourcePatternKind.Unknown)]
    public void ProtectedSourcePatternsCannotBeClaimedByAuthoredConversation(
        AuthoringSourcePatternKind pattern)
    {
        var node = SourceNode(pattern, orphaned: false);
        var decision = NarrativeFlowSourceOverlayPolicy.Evaluate(node);
        Assert.False(decision.IsAllowed);
        Assert.False(string.IsNullOrWhiteSpace(decision.Reason));
    }

    [Fact]
    public void OrphanedSourceOverlayRemainsExplicitAndRejected()
    {
        var node = SourceNode(AuthoringSourcePatternKind.Ordinary, orphaned: true);
        var decision = NarrativeFlowSourceOverlayPolicy.Evaluate(node);
        Assert.False(decision.IsAllowed);
        Assert.Contains("orphan", decision.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RemovingConversationRetainsDialogueNodesAsRecoverableUngroupedNodes()
    {
        var session = Session();
        var created = session.CreateConversationWithInitialNode(
            "Temporary", new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            nodeKind: AuthoringNodeKind.NpcResponse,
            necessity: DialogueNecessity.Optional,
            occurrence: DialogueOccurrence.Unspecified,
            position: new AuthoringPoint(0, 0));
        var editor = new NarrativeFlowAuthoringService();
        session.EditNarrativeFlow(document => editor.RemoveConversation(document, created.ConversationId));

        Assert.Empty(session.Document.NarrativeFlow.Conversations);
        Assert.Equal(created.Node.AuthoringNodeId, Assert.Single(session.Document.Nodes).AuthoringNodeId);
        Assert.Contains(created.Node.AuthoringNodeId,
            new AuthoringNarrativeProjectionService().Project(session.Document).UngroupedNodeIds);
    }

    [Fact]
    public void TypedEffectActionAndSceneRoundTripWithoutEngineState()
    {
        var session = Session();
        var editor = new NarrativeFlowAuthoringService();
        var conversation = Conversation(session.Document, "Declarations");
        session.EditNarrativeFlow(document => editor.AddConversation(document, conversation));
        var effect = new DialogueEffect(DialogueEffectId.Create(), session.Document.AuthoringQuestId,
            conversation.ConversationId, DialogueEffectKind.MakeConversationAvailable,
            new DialogueEffectTarget(DialogueEffectTargetKind.Conversation, conversation.ConversationId.Value));
        var action = new NarrativeActionIntent(ActionIntentId.Create(), session.Document.AuthoringQuestId,
            conversation.ConversationId, "Request custom behavior");
        var scene = new NarrativeSceneIntent(SceneIntentId.Create(), session.Document.AuthoringQuestId,
            "Actor exits after the exchange", conversation.ConversationId);
        session.EditNarrativeFlow(document => editor.UpsertEffect(document, effect));
        session.EditNarrativeFlow(document => editor.UpsertAction(document, action));
        session.EditNarrativeFlow(document => editor.UpsertScene(document, scene));

        var serializer = new NarrativeAuthoringDocumentSerializer();
        var reopened = serializer.Deserialize(serializer.Serialize(session.Document), "flow.nwdraft");
        Assert.Equal(effect.EffectId, Assert.Single(reopened.NarrativeFlow.DialogueEffects).EffectId);
        Assert.Equal(action.ActionIntentId, Assert.Single(reopened.NarrativeFlow.ActionIntents).ActionIntentId);
        Assert.Equal(scene.SceneIntentId, Assert.Single(reopened.NarrativeFlow.SceneIntents).SceneIntentId);
        Assert.Null(reopened.Nodes.FirstOrDefault()?.SourceProjectionId);
    }

    private static AuthoringSession Session()
    {
        var session = new AuthoringSession(Document());
        session.EnterEditMode();
        return session;
    }

    private static NarrativeAuthoringDocument Document() => new(
        "draft", "test.adapter", "Test.esp", null, null, null,
        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, [], [],
        authoringQuestId: AuthoringQuestId.Create(),
        origin: AuthoringQuestOrigin.NewQuest,
        pluginBenchProjectId: "project",
        authoringKey: "TestQuest");

    private static AuthoringConversation Conversation(
        NarrativeAuthoringDocument document, string title, int order = 0) => new(
        ConversationId.Create(), document.AuthoringQuestId, title,
        new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
        order: order);

    private static NarrativeAuthoringNode SourceNode(
        AuthoringSourcePatternKind pattern, bool orphaned) => new(
        "source-node", "source-projection", AuthoringNodeKind.NpcResponse,
        "Source response", new AuthoringPoint(0, 0), true,
        AuthoringChangeState.Unchanged,
        [new AuthoringSourceLink("INFO:1", "Master.esm")],
        AuthoringPinRegistry.Default.GetPins(AuthoringNodeKind.NpcResponse, true, false),
        isOrphanedSourceLink: orphaned,
        sourcePattern: pattern);
}
