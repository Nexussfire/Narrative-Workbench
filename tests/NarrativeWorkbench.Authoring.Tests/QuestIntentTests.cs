using System.Text.Json.Nodes;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class QuestIntentTests
{
    [Fact]
    public async Task GuardGoneMissingRoundTripPreservesAllIntentIdentities()
    {
        var document = CreateQuest();
        var session = new AuthoringSession(document);
        session.EnterEditMode();
        session.SetQuestIntent(new QuestIntentMetadata(
            "The guard captain is missing.", "Find what happened.",
            "Find the missing guard captain.",
            "The player investigates the disappearance and reports the result.",
            "The quest giver needs help.", "No Skyrim records exist yet."));

        var binding = new NarrativeBindingRequirement(
            NarrativeBindingRequirementId.Create(), document.AuthoringQuestId,
            "The quest giver requests the search.",
            document.CastMembers.Single().CastMemberId,
            document.Roles.Single().RoleId,
            document.BindingSlots.Single().AliasId);
        session.AddBindingRequirement(binding);
        var entry = new NarrativeRequirement(NarrativeRequirementId.Create(), document.AuthoringQuestId,
            "Search accepted", "The player agrees to investigate.");
        var completion = new NarrativeRequirement(NarrativeRequirementId.Create(), document.AuthoringQuestId,
            "Captain's fate known");
        session.AddNarrativeRequirement(entry);
        session.AddNarrativeRequirement(completion);

        var start = new StoryBeat(StoryBeatId.Create(), document.AuthoringQuestId,
            "Search begins", "The quest giver asks for help.", presentationOrder: 0,
            requiredBindingIds: [binding.BindingRequirementId], entryRequirementIds: [entry.RequirementId]);
        var found = new StoryBeat(StoryBeatId.Create(), document.AuthoringQuestId,
            "Captain found", "The player learns the captain's fate.", presentationOrder: 1,
            completionRequirementIds: [completion.RequirementId]);
        var turnIn = new StoryBeat(StoryBeatId.Create(), document.AuthoringQuestId,
            "Report the outcome", "Return to the quest giver.", NarrativeProgressState.Terminal, 2);
        session.AddStoryBeat(start); session.AddStoryBeat(found); session.AddStoryBeat(turnIn);
        session.AddStoryBeatRelationship(new(start.StoryBeatId, StoryBeatRelationshipKind.Precedes, found.StoryBeatId));
        session.AddStoryBeatRelationship(new(found.StoryBeatId, StoryBeatRelationshipKind.Precedes, turnIn.StoryBeatId));

        var objective = new ObjectiveIntent(ObjectiveIntentId.Create(), document.AuthoringQuestId,
            "Find the guard captain", "Discover whether the captain is alive.",
            storyBeatIds: [start.StoryBeatId, found.StoryBeatId],
            requiredBindingIds: [binding.BindingRequirementId],
            completionRequirementIds: [completion.RequirementId]);
        session.AddObjectiveIntent(objective);
        var outcome = new OutcomePlaceholder(OutcomePlaceholderId.Create(), document.AuthoringQuestId,
            "Captain found alive", OutcomeDirection.Success, storyBeatIds: [found.StoryBeatId]);
        session.AddOutcomePlaceholder(outcome);
        var journal = new JournalIntent(JournalIntentId.Create(), document.AuthoringQuestId,
            "I should find the missing guard captain.", "Progress reminder",
            [start.StoryBeatId], [objective.ObjectiveId], [outcome.OutcomeId]);
        session.AddJournalIntent(journal);

        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.nwdraft");
        try
        {
            await new NarrativeAuthoringDocumentWriter().WriteAsync(session.Document, path);
            var reopened = await new NarrativeAuthoringDocumentReader().ReadAsync(path);

            Assert.Equal(NarrativeAuthoringFormatVersion.Current, reopened.FormatVersion);
            Assert.Equal(document.AuthoringQuestId, reopened.AuthoringQuestId);
            Assert.Equal("Find the missing guard captain.", reopened.QuestIntent.PrimaryGoal);
            Assert.Equal([start.StoryBeatId, found.StoryBeatId, turnIn.StoryBeatId],
                reopened.StoryBeats.Select(value => value.StoryBeatId));
            Assert.Equal(objective.ObjectiveId, Assert.Single(reopened.ObjectiveIntents).ObjectiveId);
            Assert.Equal(journal.JournalIntentId, Assert.Single(reopened.JournalIntents).JournalIntentId);
            Assert.Equal(outcome.OutcomeId, Assert.Single(reopened.OutcomePlaceholders).OutcomeId);
            Assert.Equal(binding.BindingRequirementId, Assert.Single(reopened.BindingRequirements).BindingRequirementId);
            Assert.Equal(2, reopened.StoryBeatRelationships.Count);
            Assert.Empty(reopened.Nodes);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void UndoRedoRestoresExactStoryBeatIdentity()
    {
        var session = EditSession();
        var beat = new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "Opening");
        session.AddStoryBeat(beat);
        Assert.True(session.Undo());
        Assert.Empty(session.Document.StoryBeats);
        Assert.True(session.Redo());
        Assert.Equal(beat.StoryBeatId, Assert.Single(session.Document.StoryBeats).StoryBeatId);
    }

    [Fact]
    public void RelationshipGrammarRejectsSelfDuplicateDanglingAndCycles()
    {
        var session = EditSession();
        var a = new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "A");
        var b = new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "B");
        session.AddStoryBeat(a); session.AddStoryBeat(b);
        Assert.Throws<ArgumentException>(() => new StoryBeatRelationship(a.StoryBeatId, StoryBeatRelationshipKind.Precedes, a.StoryBeatId));
        Assert.Throws<KeyNotFoundException>(() => session.AddStoryBeatRelationship(
            new(a.StoryBeatId, StoryBeatRelationshipKind.Precedes, StoryBeatId.Create())));
        Assert.True(session.AddStoryBeatRelationship(new(a.StoryBeatId, StoryBeatRelationshipKind.Precedes, b.StoryBeatId)));
        Assert.False(session.AddStoryBeatRelationship(new(a.StoryBeatId, StoryBeatRelationshipKind.Precedes, b.StoryBeatId)));
        Assert.Throws<InvalidOperationException>(() => session.AddStoryBeatRelationship(
            new(b.StoryBeatId, StoryBeatRelationshipKind.Precedes, a.StoryBeatId)));
    }

    [Fact]
    public void AlternativeRelationshipTreatsReverseAsDuplicate()
    {
        var session = EditSession();
        var a = new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "A");
        var b = new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "B");
        session.AddStoryBeat(a); session.AddStoryBeat(b);
        Assert.True(session.AddStoryBeatRelationship(new(a.StoryBeatId, StoryBeatRelationshipKind.AlternativeTo, b.StoryBeatId)));
        Assert.False(session.AddStoryBeatRelationship(new(b.StoryBeatId, StoryBeatRelationshipKind.AlternativeTo, a.StoryBeatId)));
    }

    [Fact]
    public void PresentationReorderDoesNotChangeProgression()
    {
        var session = EditSession();
        var a = new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "A", presentationOrder: 0);
        var b = new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "B", presentationOrder: 1);
        session.AddStoryBeat(a); session.AddStoryBeat(b);
        var relationship = new StoryBeatRelationship(a.StoryBeatId, StoryBeatRelationshipKind.Precedes, b.StoryBeatId);
        session.AddStoryBeatRelationship(relationship);
        session.ReplaceStoryBeat(new StoryBeat(a.StoryBeatId, a.OwningQuestId, a.Title, presentationOrder: 9));
        Assert.Equal(relationship, Assert.Single(session.Document.StoryBeatRelationships));
    }

    [Fact]
    public void CastAlignmentRemainsDistinctFromNarrativeRole()
    {
        var session = EditSession();
        var member = session.Document.CastMembers.Single();
        session.ReplaceCastMember(new NarrativeCastMember(member.CastMemberId, member.OwningQuestId,
            member.DisplayName, member.ActorIdentity, member.RoleIds, member.AuthorNote, NarrativeAlignment.Neutral));
        Assert.Equal(NarrativeAlignment.Neutral, session.Document.CastMembers.Single().Alignment);
        Assert.Equal(NarrativeRoleKind.QuestGiver, session.Document.Roles.Single().Kind);
    }

    [Fact]
    public void ValidationReportsMissingPremiseAndUnspecifiedOutcome()
    {
        var session = EditSession();
        session.AddOutcomePlaceholder(new OutcomePlaceholder(OutcomePlaceholderId.Create(),
            session.Document.AuthoringQuestId, "Unknown ending"));
        var issues = session.Validate();
        Assert.Contains(issues, value => value.Code == "QUEST_PREMISE_MISSING");
        Assert.Contains(issues, value => value.Code == "STORY_BEATS_MISSING");
        Assert.Contains(issues, value => value.Code == "OUTCOME_DIRECTION_UNSPECIFIED");
    }

    [Fact]
    public void OldV9DraftMigratesToEmptyQuestIntent()
    {
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var json = JsonNode.Parse(serializer.Serialize(CreateQuest()))!.AsObject();
        json["formatVersion"] = 9;
        foreach (var name in new[] { "questIntent", "storyBeats", "storyBeatRelationships", "objectiveIntents",
            "journalIntents", "narrativeRequirements", "bindingRequirements", "outcomePlaceholders" }) json.Remove(name);
        var restored = serializer.Deserialize(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()), "v9-test");
        Assert.Equal(NarrativeAuthoringFormatVersion.Current, restored.FormatVersion);
        Assert.Equal(QuestIntentMetadata.Empty, restored.QuestIntent);
        Assert.Empty(restored.StoryBeats);
    }

    [Fact]
    public void CurrentV10MissingStoryBeatIdentityIsCorrupt()
    {
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var session = EditSession();
        session.AddStoryBeat(new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "A"));
        var json = JsonNode.Parse(serializer.Serialize(session.Document))!.AsObject();
        json["storyBeats"]!.AsArray()[0]!.AsObject().Remove("storyBeatId");
        Assert.Throws<NarrativeAuthoringDraftException>(() => serializer.Deserialize(
            System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()), "v10-test"));
    }

    [Fact]
    public void SerializationIsDeterministic()
    {
        var session = EditSession();
        session.AddStoryBeat(new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "Beat"));
        var serializer = new NarrativeAuthoringDocumentSerializer();
        Assert.Equal(serializer.Serialize(session.Document), serializer.Serialize(session.Document));
    }

    [Theory]
    [InlineData(StoryBeatRelationshipKind.BranchesTo)]
    [InlineData(StoryBeatRelationshipKind.OptionalFrom)]
    [InlineData(StoryBeatRelationshipKind.ConvergesAt)]
    public void BranchingRelationshipKindsAreRepresentable(StoryBeatRelationshipKind kind)
    {
        var session = EditSession();
        var a = new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "A");
        var b = new StoryBeat(StoryBeatId.Create(), session.Document.AuthoringQuestId, "B");
        session.AddStoryBeat(a); session.AddStoryBeat(b);
        Assert.True(session.AddStoryBeatRelationship(new(a.StoryBeatId, kind, b.StoryBeatId)));
        Assert.Equal(kind, Assert.Single(session.Document.StoryBeatRelationships).Kind);
    }

    [Fact]
    public void StructuralValidationRejectsDanglingObjectiveBeat()
    {
        var document = CreateQuest();
        var invalid = new NarrativeAuthoringDocument(document.DocumentId, document.SourceAdapterId,
            document.SourcePluginFilename, document.SourcePluginPath, document.SourcePluginFingerprint,
            document.SourceQuestIdentity, document.CreatedUtc, document.ModifiedUtc, [], [],
            authoringQuestId: document.AuthoringQuestId, origin: document.Origin,
            castMembers: document.CastMembers, roles: document.Roles, bindingSlots: document.BindingSlots,
            pluginBenchProjectId: document.PluginBenchProjectId,
            pluginBenchManifestPath: document.PluginBenchManifestPath,
            pluginBenchBaselineRelativePath: document.PluginBenchBaselineRelativePath,
            authoringKey: document.AuthoringKey, displayTitle: document.DisplayTitle,
            objectiveIntents: [new ObjectiveIntent(ObjectiveIntentId.Create(), document.AuthoringQuestId,
                "Impossible", storyBeatIds: [StoryBeatId.Create()])]);
        Assert.Throws<NarrativeAuthoringDraftException>(() =>
            new NarrativeAuthoringDocumentValidator().Validate(invalid));
    }

    private static AuthoringSession EditSession()
    {
        var session = new AuthoringSession(CreateQuest());
        session.EnterEditMode();
        return session;
    }

    private static NarrativeAuthoringDocument CreateQuest()
    {
        var participant = new InitialQuestParticipant(
            new NarrativeIdentityReference("actor:captain", "Guard Captain", NarrativeIdentityKind.ActorIdentity),
            "Guard Captain", NarrativeRoleKind.QuestGiver,
            NarrativeBindingIntent.ExistingActorIdentity, true, "GuardCaptain");
        return new AuthoringProjectSession("project-1").CreateQuest(new AuthoringQuestCreationRequest(
            "project-1", Path.Combine(Path.GetTempPath(), "project.json"), "Source/Test.esp",
            "SkyrimSE", "Test.esp", Path.Combine(Path.GetTempPath(), "Test.esp"),
            new AuthoringSourceFingerprint(10, DateTimeOffset.UnixEpoch, new string('A', 64)),
            "NW_GuardGoneMissing", "A Guard Gone Missing", participant));
    }
}
