using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class GuidedNarrativeFlow3B3CTests
{
    [Fact]
    public void PreparingThenCancellingDoesNotChangeDocumentOrHistory()
    {
        var session = Session(NewQuestDocument());
        var service = new GuidedNarrativeFlowService();

        var plan = service.Prepare(session.Document, Request());

        Assert.NotNull(plan);
        Assert.Empty(session.Document.Nodes);
        Assert.Empty(session.Document.NarrativeFlow.Conversations);
        Assert.False(session.CanUndo);
        Assert.False(session.IsDirty);
    }

    [Fact]
    public void GuidedCommitIsOneTransactionAndRedoPreservesEveryIdentity()
    {
        var session = Session(NewQuestDocument());
        var service = new GuidedNarrativeFlowService();
        var plan = service.Prepare(session.Document, Request(
            choices:
            [
                new GuidedDialogueChoice("Yes.", "Then we begin."),
                new GuidedDialogueChoice("Not now."),
            ],
            satisfyOnEnd: true));
        var expectedNodeIds = plan.Nodes.Select(value => value.AuthoringNodeId)
            .OrderBy(value => value, StringComparer.Ordinal).ToArray();
        var expectedConnectionIds = plan.Connections
            .Select(value => value.AuthoringConnectionId)
            .OrderBy(value => value, StringComparer.Ordinal).ToArray();
        var expectedAliasIds = plan.BindingSlots.Select(value => value.AliasId)
            .OrderBy(value => value.Value, StringComparer.Ordinal).ToArray();

        session.CommitGuidedNarrativeFlow(plan);

        Assert.Single(session.Document.NarrativeFlow.Conversations);
        Assert.Equal(expectedNodeIds, session.Document.Nodes
            .Select(value => value.AuthoringNodeId));
        Assert.True(session.CanUndo);
        Assert.True(session.Undo());
        Assert.Empty(session.Document.Nodes);
        Assert.Empty(session.Document.Connections);
        Assert.Empty(session.Document.NarrativeFlow.Conversations);
        Assert.Empty(session.Document.BindingSlots);
        Assert.False(session.CanUndo);

        Assert.True(session.Redo());
        Assert.Equal(plan.Conversation.ConversationId,
            Assert.Single(session.Document.NarrativeFlow.Conversations).ConversationId);
        Assert.Equal(expectedNodeIds, session.Document.Nodes
            .Select(value => value.AuthoringNodeId));
        Assert.Equal(expectedConnectionIds, session.Document.Connections
            .Select(value => value.AuthoringConnectionId));
        Assert.Equal(expectedAliasIds, session.Document.BindingSlots
            .Select(value => value.AliasId));
    }

    [Fact]
    public void BlankPluginQuestCreatesValidConversationGraph()
    {
        var session = Session(NewQuestDocument());
        var plan = new GuidedNarrativeFlowService().Prepare(
            session.Document, Request());

        session.CommitGuidedNarrativeFlow(plan);

        var conversation = Assert.Single(session.Document.NarrativeFlow.Conversations);
        Assert.Equal(plan.EntryNodeId, conversation.OrderedNodeIds[0]);
        Assert.Contains(session.Document.Nodes,
            value => value.Kind == AuthoringNodeKind.DialogueEntry);
        Assert.Contains(session.Document.Nodes,
            value => value.Kind == AuthoringNodeKind.NpcResponse);
        Assert.Contains(session.Document.Nodes,
            value => value.Kind == AuthoringNodeKind.Terminal);
        Assert.DoesNotContain(
            new AuthoringValidationService().Validate(session.Document),
            issue => issue.Severity == AuthoringDiagnosticSeverity.Error);
    }

    [Fact]
    public void ReferenceBackedParticipantRemainsDraftCastWithSourceIdentity()
    {
        var document = NewQuestDocument();
        var session = Session(document);
        var participant = Participant("0001A6D7:Skyrim.esm", "Nazeem");
        var request = Request(participant: participant);
        var plan = new GuidedNarrativeFlowService().Prepare(document, request);

        session.CommitGuidedNarrativeFlow(plan);

        var cast = Assert.Single(session.Document.CastMembers);
        Assert.Equal("0001A6D7:Skyrim.esm", cast.ActorIdentity?.SourceIdentity);
        Assert.Equal(NarrativeBindingOwnership.DraftOwned,
            Assert.Single(session.Document.BindingSlots).Ownership);
        Assert.All(session.Document.Nodes, node => Assert.False(node.IsSourceBacked));
        Assert.All(session.Document.Nodes, node => Assert.Null(node.SourceProjectionId));
    }

    [Fact]
    public void SourceBackedQuestCanAddGuidedDraftFlowWithoutChangingSourceEvidence()
    {
        var source = SourceBackedDocument();
        var original = Assert.Single(source.Nodes);
        var session = Session(source);
        var plan = new GuidedNarrativeFlowService().Prepare(
            session.Document, Request());

        session.CommitGuidedNarrativeFlow(plan);

        var retained = session.Document.FindNode(original.AuthoringNodeId)!;
        Assert.True(retained.IsSourceBacked);
        Assert.Equal(original.SourceProjectionId, retained.SourceProjectionId);
        Assert.Equal(original.DialogueText, retained.DialogueText);
        Assert.DoesNotContain(original.AuthoringNodeId,
            plan.Conversation.OrderedNodeIds);
        Assert.All(plan.Nodes, node => Assert.False(node.IsSourceBacked));
    }

    [Fact]
    public void PlanForAnotherQuestFailsAtomically()
    {
        var first = Session(NewQuestDocument("First"));
        var second = Session(NewQuestDocument("Second"));
        var plan = new GuidedNarrativeFlowService().Prepare(
            first.Document, Request());

        Assert.Throws<InvalidOperationException>(() =>
            second.CommitGuidedNarrativeFlow(plan));

        Assert.Empty(second.Document.Nodes);
        Assert.Empty(second.Document.CastMembers);
        Assert.False(second.CanUndo);
    }

    [Fact]
    public void GuidedStructureRoundTripsInVersion13WithPermanentIds()
    {
        var session = Session(NewQuestDocument());
        var plan = new GuidedNarrativeFlowService().Prepare(
            session.Document,
            Request(
                choices: [new GuidedDialogueChoice("Agreed.", "Good.")],
                satisfyOnEnd: true,
                availability: new GuidedAvailabilityIntent(
                    AvailabilityPredicateKind.UnresolvedIntent,
                    Description: "Only after the signal."),
                action: "Request the guard to leave.",
                scene: "The guard walks to the gate."));
        session.CommitGuidedNarrativeFlow(plan);
        var serializer = new NarrativeAuthoringDocumentSerializer();

        var reopened = serializer.Deserialize(
            serializer.Serialize(session.Document), "guided.nwdraft");

        Assert.Equal(13, reopened.FormatVersion);
        Assert.Equal(plan.Conversation.ConversationId,
            Assert.Single(reopened.NarrativeFlow.Conversations).ConversationId);
        Assert.Equal(plan.Nodes.Select(value => value.AuthoringNodeId)
                .OrderBy(value => value, StringComparer.Ordinal),
            reopened.Nodes.Select(value => value.AuthoringNodeId));
        Assert.Equal(plan.Connections.Select(value => value.AuthoringConnectionId)
                .OrderBy(value => value, StringComparer.Ordinal),
            reopened.Connections.Select(value => value.AuthoringConnectionId));
        Assert.Equal(plan.BindingSlots.Select(value => value.AliasId),
            reopened.BindingSlots.Select(value => value.AliasId));
        Assert.Single(reopened.NarrativeFlow.AvailabilityPredicates);
        Assert.Single(reopened.NarrativeFlow.ActionIntents);
        Assert.Single(reopened.NarrativeFlow.SceneIntents);
    }

    [Fact]
    public void ExistingCastIsReusedAndNotDuplicated()
    {
        var document = NewQuestDocument();
        var participant = Participant("0001A6D7:Skyrim.esm", "Nazeem");
        var seed = new GuidedNarrativeFlowService().Prepare(
            document, Request(participant: participant));
        var session = Session(document);
        session.CommitGuidedNarrativeFlow(seed);
        var existingCast = Assert.Single(session.Document.CastMembers);
        var secondRequest = Request(
            participantSelection: GuidedParticipantSelection.Existing(
                existingCast.CastMemberId));
        var second = new GuidedNarrativeFlowService().Prepare(
            session.Document, secondRequest);

        session.CommitGuidedNarrativeFlow(second);

        Assert.Single(session.Document.CastMembers);
        Assert.Equal(2, session.Document.NarrativeFlow.Conversations.Count);
    }

    [Fact]
    public void GuidedResultIsImmediatelyEditableThroughManualSessionCommands()
    {
        var session = Session(NewQuestDocument());
        var plan = new GuidedNarrativeFlowService().Prepare(
            session.Document, Request());
        session.CommitGuidedNarrativeFlow(plan);

        Assert.True(session.UpdateNode(
            plan.OpeningResponseNodeId,
            "Manually revised response.",
            "Edited after guided creation.",
            null,
            AuthoringTerminalKind.Unspecified,
            null));
        var editor = new NarrativeFlowAuthoringService();
        Assert.True(session.EditNarrativeFlow(document =>
            editor.ReplaceConversation(document, new AuthoringConversation(
                plan.Conversation.ConversationId,
                document.AuthoringQuestId,
                "Manually revised conversation",
                plan.Conversation.Placement,
                plan.Conversation.Necessity,
                plan.Conversation.Occurrence,
                plan.Conversation.OrderedNodeIds,
                plan.Conversation.RelatedStoryBeatIds,
                plan.Conversation.ParticipantCastMemberIds,
                plan.Conversation.ParticipantRoleIds,
                plan.Conversation.BindingRequirementIds,
                plan.Conversation.AvailabilityMatch,
                plan.Conversation.AvailabilityPredicateIds,
                plan.Conversation.Satisfaction,
                plan.Conversation.OccurrenceStoryBeatId,
                plan.Conversation.ResetTriggerId,
                plan.Conversation.UnresolvedResetDescription,
                plan.Conversation.AuthorNote,
                plan.Conversation.Order))));

        Assert.Equal("Manually revised response.",
            session.Document.FindNode(plan.OpeningResponseNodeId)?.DialogueText);
        Assert.Equal("Manually revised conversation",
            Assert.Single(session.Document.NarrativeFlow.Conversations).Title);
    }

    [Fact]
    public void GuidedIntentKeepsPlacementOccurrenceAvailabilityAndProgressionDistinct()
    {
        var document = NewQuestDocument();
        var placementBeat = new StoryBeat(
            StoryBeatId.Create(), document.AuthoringQuestId, "Approach");
        var occurrenceBeat = new StoryBeat(
            StoryBeatId.Create(), document.AuthoringQuestId, "Investigation",
            presentationOrder: 10);
        var requirement = new NarrativeRequirement(
            NarrativeRequirementId.Create(), document.AuthoringQuestId,
            "The witness agreed");
        document.AddStoryBeat(placementBeat);
        document.AddStoryBeat(occurrenceBeat);
        document.AddNarrativeRequirement(requirement);
        document.MarkSaved(document.ModifiedUtc);
        var participant = GuidedParticipantSelection.New(
            "speaker", Participant("000123:Test.esm", "Speaker"));
        var request = new GuidedNarrativeFlowRequest(
            "Witness report",
            new DialoguePlacement(
                DialoguePlacementKind.BeforeBeat,
                placementBeat.StoryBeatId),
            DialogueNecessity.Gate,
            DialogueOccurrence.OncePerBeat,
            [participant],
            participant.Key,
            "I saw what happened.",
            [new GuidedDialogueChoice("Tell me everything.", "It began at dusk.")],
            Availability: new GuidedAvailabilityIntent(
                AvailabilityPredicateKind.StoryBeatState,
                placementBeat.StoryBeatId.Value,
                StoryBeatPredicateState.Available),
            SatisfyWhenEndingReached: true,
            Progression: new GuidedProgressionIntent(
                DialogueEffectKind.SatisfyRequirement,
                DialogueEffectTargetKind.NarrativeRequirement,
                requirement.RequirementId.Value),
            ActionIntent: "Request a later follow-up.",
            SceneIntent: "The witness points toward the road.",
            OccurrenceStoryBeatId: occurrenceBeat.StoryBeatId);
        var session = Session(document);
        var plan = new GuidedNarrativeFlowService().Prepare(document, request);

        session.CommitGuidedNarrativeFlow(plan);

        var conversation = Assert.Single(session.Document.NarrativeFlow.Conversations);
        Assert.Equal(placementBeat.StoryBeatId, conversation.Placement.StoryBeatId);
        Assert.Equal(occurrenceBeat.StoryBeatId, conversation.OccurrenceStoryBeatId);
        Assert.Equal(DialogueNecessity.Gate, conversation.Necessity);
        Assert.Equal(StoryBeatPredicateState.Available,
            Assert.Single(session.Document.NarrativeFlow.AvailabilityPredicates)
                .StoryBeatState);
        Assert.Equal(requirement.RequirementId.Value,
            Assert.Single(session.Document.NarrativeFlow.DialogueEffects)
                .Target.AuthoringId);
        Assert.Single(conversation.Satisfaction);
        Assert.Single(session.Document.NarrativeFlow.ActionIntents);
        Assert.True(Assert.Single(session.Document.NarrativeFlow.SceneIntents)
            .RequiresCreationKitCompletion);
    }

    [Fact]
    public void ChoiceBranchesPreserveAuthoredLocalOrderAndConvergeAtEnding()
    {
        var session = Session(NewQuestDocument());
        var plan = new GuidedNarrativeFlowService().Prepare(
            session.Document,
            Request(choices:
            [
                new GuidedDialogueChoice("First choice", "First response"),
                new GuidedDialogueChoice("Second choice", "Second response"),
            ]));
        session.CommitGuidedNarrativeFlow(plan);

        var conversation = Assert.Single(session.Document.NarrativeFlow.Conversations);
        var ordered = conversation.OrderedNodeIds
            .Select(id => session.Document.FindNode(id)!).ToArray();
        Assert.Equal(
            [
                AuthoringNodeKind.DialogueEntry,
                AuthoringNodeKind.NpcResponse,
                AuthoringNodeKind.DialogueMenu,
                AuthoringNodeKind.PlayerChoice,
                AuthoringNodeKind.NpcResponse,
                AuthoringNodeKind.PlayerChoice,
                AuthoringNodeKind.NpcResponse,
                AuthoringNodeKind.Terminal,
            ],
            ordered.Select(value => value.Kind));
        Assert.Equal(2, session.Document.Connections.Count(connection =>
            connection.TargetNodeId == plan.TerminalNodeId));
        Assert.Contains(session.Document.Connections, connection =>
            connection.Kind == ConditionConnectionKind.MenuTransition);
        Assert.All(session.Document.Connections.Where(connection =>
                connection.Kind != ConditionConnectionKind.MenuTransition),
            connection => Assert.Equal(
                ConditionConnectionKind.Flow, connection.Kind));
    }

    [Fact]
    public void GuidedChoiceCanTransitionToNewEmptyMenuWithoutFakeEngineIdentity()
    {
        var targetMenuId = DialogueMenuId.Create();
        var session = Session(NewQuestDocument());
        var plan = new GuidedNarrativeFlowService().Prepare(
            session.Document,
            Request(choices:
            [
                new GuidedDialogueChoice(
                    "Ask about another subject.",
                    "What would you like to know?",
                    DialogueChoiceReofferPolicy.RemainAvailable,
                    GuidedChoiceDestinationKind.EnterAnotherMenu,
                    targetMenuId.Value),
            ]));

        session.CommitGuidedNarrativeFlow(plan);

        Assert.Equal(2, session.Document.NarrativeFlow.DialogueMenus.Count);
        var target = Assert.Single(
            session.Document.NarrativeFlow.DialogueMenus,
            menu => menu.MenuId == targetMenuId);
        Assert.Empty(target.Choices);
        Assert.Contains(session.Document.Connections, connection =>
            connection.Kind == ConditionConnectionKind.MenuTransition
            && connection.TargetNodeId == target.MenuNodeId);
        Assert.Null(session.Document.FindNode(target.MenuNodeId)?.SourceProjectionId);
    }

    private static AuthoringSession Session(NarrativeAuthoringDocument document)
    {
        document.MarkSaved(document.ModifiedUtc);
        var session = new AuthoringSession(document);
        session.EnterEditMode();
        return session;
    }

    private static GuidedNarrativeFlowRequest Request(
        InitialQuestParticipant? participant = null,
        GuidedParticipantSelection? participantSelection = null,
        IReadOnlyList<GuidedDialogueChoice>? choices = null,
        bool satisfyOnEnd = false,
        GuidedAvailabilityIntent? availability = null,
        string? action = null,
        string? scene = null)
    {
        participant ??= Participant("000123:Test.esm", "Speaker");
        participantSelection ??= GuidedParticipantSelection.New(
            "speaker", participant);
        return new GuidedNarrativeFlowRequest(
            "Opening exchange",
            new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided,
                customDescription: "At the first meeting"),
            DialogueNecessity.Optional,
            DialogueOccurrence.Once,
            [participantSelection],
            participantSelection.Key,
            "We need to talk.",
            choices ?? [],
            Availability: availability,
            SatisfyWhenEndingReached: satisfyOnEnd,
            ActionIntent: action,
            SceneIntent: scene);
    }

    private static InitialQuestParticipant Participant(
        string sourceIdentity,
        string displayName) => new(
            new NarrativeIdentityReference(
                sourceIdentity,
                displayName,
                NarrativeIdentityKind.ActorIdentity),
            displayName,
            NarrativeRoleKind.PrimarySpeaker,
            NarrativeBindingIntent.ExistingActorIdentity,
            true,
            $"{displayName} Speaker");

    private static NarrativeAuthoringDocument NewQuestDocument(
        string key = "NewQuest") => new(
            $"draft-{key}", "test.adapter", "Empty.esp", null, null, null,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, [], [],
            authoringQuestId: AuthoringQuestId.Create(),
            origin: AuthoringQuestOrigin.NewQuest,
            pluginBenchProjectId: "project",
            pluginBenchManifestPath: Path.Combine(
                Path.GetTempPath(), "project.json"),
            pluginBenchBaselineRelativePath: "Source/Empty.esp",
            authoringKey: key);

    private static NarrativeAuthoringDocument SourceBackedDocument()
    {
        var sourceNode = new NarrativeAuthoringNode(
            "source-node", "projection:source", AuthoringNodeKind.NpcResponse,
            "Existing response", new AuthoringPoint(0, 0), true,
            AuthoringChangeState.Unchanged,
            [new AuthoringSourceLink("000010:Test.esp", "Test.esp")],
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.NpcResponse, false, false),
            dialogueText: "Existing immutable text",
            sourcePattern: AuthoringSourcePatternKind.Ordinary);
        return new NarrativeAuthoringDocument(
            "source-draft", "test.adapter", "Test.esp", null, null,
            "000800:Test.esp", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            [sourceNode], [],
            authoringQuestId: AuthoringQuestId.FromSource(
                "test.adapter", "Test.esp", "000800:Test.esp"),
            origin: AuthoringQuestOrigin.SourceBacked,
            pluginBenchProjectId: "project",
            pluginBenchManifestPath: Path.Combine(
                Path.GetTempPath(), "project.json"),
            pluginBenchBaselineRelativePath: "Source/Test.esp",
            authoringKey: "SourceQuest");
    }
}
