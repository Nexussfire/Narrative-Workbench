using System.Text.Json.Nodes;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class NarrativeFlow3B3ATests
{
    [Fact]
    public void Contracts_DefensivelyCopyCollectionsAndKeepNodeIdentity()
    {
        var questId = AuthoringQuestId.Create();
        var nodeIds = new List<string> { "node-b", "node-a" };
        var conversation = Conversation(questId, nodeIds);

        nodeIds.Clear();

        Assert.Equal(["node-b", "node-a"], conversation.OrderedNodeIds);
        Assert.Equal(questId, conversation.OwningQuestId);
        Assert.IsAssignableFrom<IReadOnlyList<string>>(conversation.OrderedNodeIds);
    }

    [Fact]
    public void V11_RoundTripPreservesEveryNarrativeFlowIdentity()
    {
        var document = DocumentWithCompleteFlow();
        var serializer = new NarrativeAuthoringDocumentSerializer();

        var reopened = serializer.Deserialize(serializer.Serialize(document), "round-trip.nwdraft");

        Assert.Equal(NarrativeAuthoringFormatVersion.Current, reopened.FormatVersion);
        Assert.Equal(document.NarrativeFlow.Conversations.Single().ConversationId,
            reopened.NarrativeFlow.Conversations.Single().ConversationId);
        Assert.Equal(document.NarrativeFlow.AvailabilityPredicates.Single().PredicateId,
            reopened.NarrativeFlow.AvailabilityPredicates.Single().PredicateId);
        Assert.Equal(document.NarrativeFlow.DialogueEffects.Single().EffectId,
            reopened.NarrativeFlow.DialogueEffects.Single().EffectId);
        Assert.Equal(document.NarrativeFlow.ActionIntents.Single().ActionIntentId,
            reopened.NarrativeFlow.ActionIntents.Single().ActionIntentId);
        Assert.Equal(document.NarrativeFlow.SceneIntents.Single().SceneIntentId,
            reopened.NarrativeFlow.SceneIntents.Single().SceneIntentId);
        Assert.Equal(
            document.NarrativeFlow.ResetTriggers.Select(value => value.ResetTriggerId),
            reopened.NarrativeFlow.ResetTriggers.Select(value => value.ResetTriggerId));
        Assert.Equal(document.Nodes.Select(node => node.AuthoringNodeId),
            reopened.Nodes.Select(node => node.AuthoringNodeId));
    }

    [Fact]
    public async Task V11_AtomicWriteAndReopenPreservesNarrativeFlow()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"nw-3b3a-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "flow.nwdraft");
        try
        {
            var document = DocumentWithCompleteFlow();

            var reopened = await new NarrativeAuthoringDocumentWriter()
                .WriteAsync(document, path);

            Assert.True(File.Exists(path));
            Assert.Equal(document.NarrativeFlow.Conversations.Single().ConversationId,
                reopened.NarrativeFlow.Conversations.Single().ConversationId);
            Assert.Equal(document.Nodes.Single().AuthoringNodeId,
                reopened.Nodes.Single().AuthoringNodeId);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void EquivalentFlowDocumentsSerializeDeterministically()
    {
        var first = DocumentWithCompleteFlow(reverseInputs: false);
        var second = DocumentWithCompleteFlow(reverseInputs: true);
        var serializer = new NarrativeAuthoringDocumentSerializer();

        Assert.Equal(serializer.Serialize(first), serializer.Serialize(second));
    }

    [Fact]
    public void V10MigrationUsesOnlyStableBranchRootAnchorAndPreservesNodeIds()
    {
        var questId = AuthoringQuestId.Create();
        var root = SourceNode("stable-root", DialogueEntryRole.BranchRoot);
        var response = SourceNode("response", DialogueEntryRole.Unknown,
            AuthoringNodeKind.NpcResponse);
        var v10 = DowngradeToV10(Document(questId, [root, response]));
        var serializer = new NarrativeAuthoringDocumentSerializer();

        var first = serializer.Deserialize(v10, "legacy.nwdraft");
        var second = serializer.Deserialize(v10, "legacy.nwdraft");

        var conversation = Assert.Single(first.NarrativeFlow.Conversations);
        Assert.Equal(ConversationId.FromSource(questId, "stable-root"), conversation.ConversationId);
        Assert.Equal([root.AuthoringNodeId], conversation.OrderedNodeIds);
        Assert.Equal(
            new[] { root.AuthoringNodeId, response.AuthoringNodeId }
                .OrderBy(value => value, StringComparer.Ordinal),
            first.Nodes.Select(node => node.AuthoringNodeId));
        Assert.Equal(conversation.ConversationId,
            second.NarrativeFlow.Conversations.Single().ConversationId);
    }

    [Fact]
    public void V10MigrationLeavesSharedOrAmbiguousNodesUngrouped()
    {
        var questId = AuthoringQuestId.Create();
        var shared = SourceNode("shared-root", DialogueEntryRole.BranchRoot,
            sourcePattern: AuthoringSourcePatternKind.Shared);
        var v10 = DowngradeToV10(Document(questId, [shared]));

        var migrated = new NarrativeAuthoringDocumentSerializer()
            .Deserialize(v10, "shared.nwdraft");
        var projection = new AuthoringNarrativeProjectionService().Project(migrated);

        Assert.Empty(migrated.NarrativeFlow.Conversations);
        Assert.Equal([shared.AuthoringNodeId], projection.UngroupedNodeIds);
        Assert.Contains(projection.Diagnostics,
            issue => issue.Code == "NARRATIVE_NODES_UNGROUPED");
    }

    [Fact]
    public void ValidationReportsStableConversationAndPredicateFocusTargets()
    {
        var questId = AuthoringQuestId.Create();
        var conversationId = ConversationId.Create();
        var predicateId = AvailabilityPredicateId.Create();
        var conversation = new AuthoringConversation(
            conversationId,
            questId,
            "Required conversation",
            new DialoguePlacement(DialoguePlacementKind.DuringBeat),
            DialogueNecessity.Required,
            DialogueOccurrence.OncePerBeat,
            availabilityPredicateIds: [predicateId]);
        var predicate = new ConversationAvailabilityPredicate(
            predicateId,
            questId,
            conversationId,
            AvailabilityPredicateKind.StoryBeatState);
        var document = Document(questId, [], new NarrativeFlowState(
            [conversation], [predicate]));

        var issues = new AuthoringValidationService().Validate(document);

        Assert.Contains(issues, issue => issue.Code == "PLACEMENT_BEAT_MISSING"
            && issue.ElementId == conversationId.Value);
        Assert.Contains(issues, issue => issue.Code == "CONVERSATION_SATISFACTION_MISSING"
            && issue.ElementId == conversationId.Value);
        Assert.Contains(issues, issue => issue.Code == "AVAILABILITY_TARGET_INVALID"
            && issue.ElementId == predicateId.Value);
    }

    [Fact]
    public void EmptyDraftNewQuestProducesValidEmptyNarrativeProjection()
    {
        var document = Document(AuthoringQuestId.Create(), []);

        var projection = new AuthoringNarrativeProjectionService().Project(document);

        Assert.True(projection.IsEmpty);
        Assert.Empty(projection.Nodes);
        Assert.Empty(projection.Connections);
        Assert.Empty(projection.UngroupedNodeIds);
    }

    [Fact]
    public void UndoRedoRestoresCapturedNarrativeFlowIds()
    {
        var document = Document(AuthoringQuestId.Create(), []);
        var session = new AuthoringSession(document);
        session.EnterEditMode();
        var conversation = Conversation(document.AuthoringQuestId, []);
        var flow = new NarrativeFlowState([conversation]);

        Assert.True(session.SetNarrativeFlow(flow));
        Assert.True(session.Undo());
        Assert.Empty(session.Document.NarrativeFlow.Conversations);
        Assert.True(session.Redo());
        Assert.Equal(conversation.ConversationId,
            session.Document.NarrativeFlow.Conversations.Single().ConversationId);
    }

    [Fact]
    public void StructuralValidationRejectsCrossQuestConversationOwnership()
    {
        var questId = AuthoringQuestId.Create();
        var otherQuestId = AuthoringQuestId.Create();
        var document = Document(questId, [], new NarrativeFlowState(
            [Conversation(otherQuestId, [])]));

        var exception = Assert.Throws<NarrativeAuthoringDraftException>(() =>
            new NarrativeAuthoringDocumentValidator().Validate(document));

        Assert.Contains("different authoring quest", exception.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    private static NarrativeAuthoringDocument DocumentWithCompleteFlow(bool reverseInputs = false)
    {
        var questId = new AuthoringQuestId("11111111-1111-1111-1111-111111111111");
        var beatId = new StoryBeatId("22222222-2222-2222-2222-222222222222");
        var objectiveId = new ObjectiveIntentId("33333333-3333-3333-3333-333333333333");
        var outcomeId = new OutcomePlaceholderId("44444444-4444-4444-4444-444444444444");
        var requirementId = new NarrativeRequirementId("55555555-5555-5555-5555-555555555555");
        var conversationId = new ConversationId("66666666-6666-6666-6666-666666666666");
        var predicateId = new AvailabilityPredicateId("77777777-7777-7777-7777-777777777777");
        var effectId = new DialogueEffectId("88888888-8888-8888-8888-888888888888");
        var actionId = new ActionIntentId("99999999-9999-9999-9999-999999999999");
        var sceneId = new SceneIntentId("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var resetId = new ResetTriggerId("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var secondResetId = new ResetTriggerId("cccccccc-cccc-cccc-cccc-cccccccccccc");
        var node = DraftNode("node-1");
        var conversation = new AuthoringConversation(
            conversationId, questId, "Conversation",
            new DialoguePlacement(DialoguePlacementKind.DuringBeat, beatId),
            DialogueNecessity.Required,
            DialogueOccurrence.RepeatableAfterNarrativeReset,
            [node.AuthoringNodeId], [beatId], availabilityPredicateIds: [predicateId],
            satisfaction: [new ConversationSatisfaction(
                ConversationSatisfactionKind.DialogueEffectExecuted, effectId.Value)],
            resetTriggerId: resetId);
        var predicate = new ConversationAvailabilityPredicate(predicateId, questId,
            conversationId, AvailabilityPredicateKind.ObjectiveState,
            objectiveId.Value, objectiveState: ObjectivePredicateState.Active);
        var effect = new DialogueEffect(effectId, questId, conversationId,
            DialogueEffectKind.SatisfyRequirement,
            new DialogueEffectTarget(DialogueEffectTargetKind.NarrativeRequirement,
                requirementId.Value), node.AuthoringNodeId);
        var action = new NarrativeActionIntent(actionId, questId, conversationId,
            "Request unsupported custom behavior", node.AuthoringNodeId);
        var scene = new NarrativeSceneIntent(sceneId, questId, "Stage a meeting",
            conversationId, storyBeatIds: [beatId], requirementIds: [requirementId],
            availabilityPredicateIds: [predicateId], outcomeIds: [outcomeId]);
        var reset = new NarrativeResetTrigger(resetId, questId, "Author-selected reset");
        var secondReset = new NarrativeResetTrigger(secondResetId, questId, "Second reset");
        var resets = reverseInputs
            ? new[] { secondReset, reset }
            : new[] { reset, secondReset };
        var flow = new NarrativeFlowState(
            [conversation], [predicate], [effect], [action], [scene], resets);
        return new NarrativeAuthoringDocument(
            "document", "test.adapter", "Test.esp", null, null, null,
            FixedTime, FixedTime, [node], [], authoringQuestId: questId,
            origin: AuthoringQuestOrigin.NewQuest, pluginBenchProjectId: "project",
            pluginBenchManifestPath: Path.Combine(Path.GetTempPath(), "project.json"),
            pluginBenchBaselineRelativePath: "Source/Test.esp",
            authoringKey: "TestQuest",
            storyBeats: [new StoryBeat(beatId, questId, "Beat")],
            objectiveIntents: [new ObjectiveIntent(objectiveId, questId, "Objective", storyBeatIds: [beatId])],
            narrativeRequirements: [new NarrativeRequirement(requirementId, questId, "Requirement")],
            outcomePlaceholders: [new OutcomePlaceholder(outcomeId, questId, "Outcome", storyBeatIds: [beatId])],
            narrativeFlow: flow);
    }

    private static AuthoringConversation Conversation(AuthoringQuestId questId,
        IEnumerable<string> nodeIds) => new(
        ConversationId.Create(), questId, "Conversation",
        new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
        orderedNodeIds: nodeIds);

    private static NarrativeAuthoringDocument Document(
        AuthoringQuestId questId,
        IEnumerable<NarrativeAuthoringNode> nodes,
        NarrativeFlowState? flow = null) => new(
            "document", "test.adapter", "Test.esp", null, null, null,
            FixedTime, FixedTime, nodes, [], authoringQuestId: questId,
            origin: AuthoringQuestOrigin.NewQuest,
            pluginBenchProjectId: "project",
            pluginBenchManifestPath: Path.Combine(Path.GetTempPath(), "project.json"),
            pluginBenchBaselineRelativePath: "Source/Test.esp",
            authoringKey: "TestQuest",
            narrativeFlow: flow);

    private static NarrativeAuthoringNode DraftNode(string id) => new(
        id, null, AuthoringNodeKind.DialogueEntry, "Entry", new AuthoringPoint(0, 0),
        false, AuthoringChangeState.New, [],
        AuthoringPinRegistry.Default.GetPins(AuthoringNodeKind.DialogueEntry,
            false, false, entryRoles: DialogueEntryRole.BranchRoot),
        entryRoles: DialogueEntryRole.BranchRoot);

    private static NarrativeAuthoringNode SourceNode(
        string sourceId,
        DialogueEntryRole roles,
        AuthoringNodeKind kind = AuthoringNodeKind.DialogueEntry,
        AuthoringSourcePatternKind sourcePattern = AuthoringSourcePatternKind.Ordinary) => new(
            $"node:{sourceId}", sourceId, kind, sourceId, new AuthoringPoint(0, 0),
            true, AuthoringChangeState.Unchanged,
            [new AuthoringSourceLink($"source:{sourceId}", "Test.esp")],
            AuthoringPinRegistry.Default.GetPins(kind, false, false, entryRoles: roles),
            entryRoles: roles, sourcePattern: sourcePattern);

    private static byte[] DowngradeToV10(NarrativeAuthoringDocument document)
    {
        var node = JsonNode.Parse(new NarrativeAuthoringDocumentSerializer().Serialize(document))!.AsObject();
        node["formatVersion"] = 10;
        node.Remove("narrativeFlow");
        return System.Text.Encoding.UTF8.GetBytes(node.ToJsonString());
    }

    private static readonly DateTimeOffset FixedTime =
        new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
}
