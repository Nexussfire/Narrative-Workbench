using System.Text.Json.Nodes;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class NewQuestEntryTests
{
    [Fact]
    public void CreatesEngineNeutralDraftOwnedQuest()
    {
        var session = new AuthoringProjectSession("project-1");

        var document = session.CreateQuest(Request("EOB_CayneIntro"));

        Assert.True(Guid.TryParse(document.AuthoringQuestId.Value, out _));
        Assert.Equal(AuthoringQuestOrigin.NewQuest, document.Origin);
        Assert.Equal("EOB_CayneIntro", document.AuthoringKey);
        Assert.Equal("A Guard Gone Missing", document.DisplayTitle);
        Assert.Equal("project-1", document.PluginBenchProjectId);
        Assert.Null(document.SourceQuestIdentity);
        Assert.Empty(document.Nodes);
        Assert.Empty(document.Connections);
        Assert.Empty(document.CastMembers);
        Assert.Empty(document.Roles);
        Assert.Empty(document.BindingSlots);
        Assert.Equal(
            AuthoringQuestOwnershipState.DraftOwned,
            document.Quest.OwnershipState);
    }

    [Fact]
    public void OptionalParticipantKeepsActorCastRoleAndAliasDistinct()
    {
        var session = new AuthoringProjectSession("project-1");
        var participant = new InitialQuestParticipant(
            new NarrativeIdentityReference(
                "actor:cayne",
                "Cayne",
                NarrativeIdentityKind.ActorIdentity),
            "Cayne",
            NarrativeRoleKind.QuestGiver,
            NarrativeBindingIntent.ExistingActorIdentity,
            RequiresAliasPlan: true,
            AliasName: "QuestGiver");

        var document = session.CreateQuest(
            Request("EOB_CayneIntro") with
            {
                InitialParticipant = participant,
            });

        var cast = Assert.Single(document.CastMembers);
        var role = Assert.Single(document.Roles);
        var alias = Assert.Single(document.BindingSlots);
        Assert.NotEqual(cast.CastMemberId.Value, role.RoleId.Value);
        Assert.NotEqual(role.RoleId.Value, alias.AliasId.Value);
        Assert.Equal(role.RoleId, Assert.Single(cast.RoleIds));
        Assert.Equal(cast.CastMemberId, alias.LinkedCastMemberId);
        Assert.Equal(role.RoleId, alias.PrimaryRoleId);
        Assert.Null(alias.SourceAlias);
        Assert.Equal(
            NarrativeBindingOwnership.DraftOwned,
            alias.Ownership);
    }

    [Fact]
    public void ParticipantDoesNotCreateAliasUnlessRequested()
    {
        var session = new AuthoringProjectSession("project-1");
        var participant = new InitialQuestParticipant(
            new NarrativeIdentityReference(
                "actor:cayne",
                "Cayne",
                NarrativeIdentityKind.ActorIdentity),
            "Cayne",
            NarrativeRoleKind.Participant,
            NarrativeBindingIntent.ExistingActorIdentity);

        var document = session.CreateQuest(
            Request("EOB_CayneIntro") with
            {
                InitialParticipant = participant,
            });

        Assert.Single(document.CastMembers);
        Assert.Single(document.Roles);
        Assert.Empty(document.BindingSlots);
    }

    [Fact]
    public async Task MasterParticipantRoundTripPreservesSourceIdentityWithoutClaimingOwnership()
    {
        var directory = TemporaryDirectory();
        try
        {
            var participant = new InitialQuestParticipant(
                new NarrativeIdentityReference(
                    "0001414D:Skyrim.esm",
                    "Nazeem",
                    NarrativeIdentityKind.ActorIdentity),
                "Nazeem",
                NarrativeRoleKind.PrimarySpeaker,
                NarrativeBindingIntent.ExistingActorIdentity,
                RequiresAliasPlan: true,
                AliasName: "PrimarySpeaker");
            var project = new AuthoringProjectSession("blank-project");
            var created = project.CreateQuest(
                Request("Blank_NazeemQuest") with
                {
                    PluginBenchProjectId = "blank-project",
                    InitialParticipant = participant,
                });
            var authoringSession = new AuthoringSession(created);
            var createdCastId = Assert.Single(created.CastMembers).CastMemberId;
            var createdRoleId = Assert.Single(created.Roles).RoleId;
            var createdAliasId = Assert.Single(created.BindingSlots).AliasId;
            authoringSession.EnterEditMode();
            var conversation = authoringSession.CreateConversationWithInitialNode(
                "First meeting",
                new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
                DialogueNecessity.Optional,
                DialogueOccurrence.Once,
                AuthoringNodeKind.DialogueEntry,
                new AuthoringPoint(20, 20));
            var path = Path.Combine(directory, "Blank_NazeemQuest.nwdraft");

            await new NarrativeAuthoringDocumentWriter().WriteAsync(
                authoringSession.Document, path);
            var reopened = await new NarrativeAuthoringDocumentReader().ReadAsync(path);

            var cast = Assert.Single(reopened.CastMembers);
            var alias = Assert.Single(reopened.BindingSlots);
            Assert.Equal(created.AuthoringQuestId, reopened.AuthoringQuestId);
            Assert.Equal(createdCastId, cast.CastMemberId);
            Assert.Equal(createdRoleId, Assert.Single(reopened.Roles).RoleId);
            Assert.Equal(createdAliasId, alias.AliasId);
            Assert.Equal("0001414D:Skyrim.esm", cast.ActorIdentity!.SourceIdentity);
            Assert.Equal(NarrativeIdentityKind.ActorIdentity, cast.ActorIdentity.Kind);
            Assert.Equal(NarrativeBindingIntent.ExistingActorIdentity, alias.BindingIntent);
            Assert.Equal("0001414D:Skyrim.esm", alias.BoundIdentity!.SourceIdentity);
            Assert.Null(alias.SourceAlias);
            Assert.Equal(NarrativeBindingOwnership.DraftOwned, alias.Ownership);
            Assert.Null(reopened.SourceQuestIdentity);
            Assert.Equal(conversation.Node.AuthoringNodeId,
                Assert.Single(reopened.Nodes).AuthoringNodeId);
            Assert.Equal(conversation.ConversationId,
                Assert.Single(reopened.NarrativeFlow.Conversations).ConversationId);
            Assert.Empty(reopened.Connections);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DuplicateAuthoringKeyIsRejectedCaseInsensitively()
    {
        var session = new AuthoringProjectSession("project-1");
        session.CreateQuest(Request("EOB_CayneIntro"));

        var exception = Assert.Throws<InvalidOperationException>(() =>
            session.CreateQuest(Request("eob_cayneintro")));

        Assert.Contains("already exists", exception.Message);
        Assert.Single(session.Catalog.Entries);
        Assert.Single(session.Catalog.Entries);
        Assert.Equal(1, session.HistoryCount);
    }

    [Fact]
    public void ValidationFailureLeavesCatalogAndHistoryEmpty()
    {
        var session = new AuthoringProjectSession("project-1");

        Assert.ThrowsAny<ArgumentException>(() =>
            session.CreateQuest(Request(" ")));

        Assert.Empty(session.Catalog.Entries);
        Assert.Equal(0, session.HistoryCount);
    }

    [Fact]
    public void UndoAndRedoRestoreExactAggregateIdentities()
    {
        var session = new AuthoringProjectSession("project-1");
        var participant = new InitialQuestParticipant(
            new NarrativeIdentityReference(
                "actor:cayne",
                "Cayne",
                NarrativeIdentityKind.ActorIdentity),
            "Cayne",
            NarrativeRoleKind.PrimarySpeaker,
            NarrativeBindingIntent.ExistingActorIdentity,
            RequiresAliasPlan: true);
        var created = session.CreateQuest(
            Request("EOB_CayneIntro") with
            {
                InitialParticipant = participant,
            });
        var questId = created.AuthoringQuestId;
        var castId = Assert.Single(created.CastMembers).CastMemberId;
        var roleId = Assert.Single(created.Roles).RoleId;
        var aliasId = Assert.Single(created.BindingSlots).AliasId;

        Assert.Equal(questId, session.Undo());
        Assert.Empty(session.Catalog.Entries);
        var restored = Assert.IsType<NarrativeAuthoringDocument>(
            session.Redo());

        Assert.Equal(questId, restored.AuthoringQuestId);
        Assert.Equal(castId, Assert.Single(restored.CastMembers).CastMemberId);
        Assert.Equal(roleId, Assert.Single(restored.Roles).RoleId);
        Assert.Equal(aliasId, Assert.Single(restored.BindingSlots).AliasId);
        Assert.Equal("EOB_CayneIntro", restored.AuthoringKey);
        Assert.Equal(1, session.HistoryCount);
    }

    [Fact]
    public void RenamePreservesQuestIdentityAndAllowsDuplicateTitles()
    {
        var first = new AuthoringProjectSession("project-1");
        var document = first.CreateQuest(Request("First"));
        var originalId = document.AuthoringQuestId;

        document.RenameQuest("Renamed", "A Guard Gone Missing");
        var second = first.CreateQuest(
            Request("Second") with
            {
                DisplayTitle = "A Guard Gone Missing",
            });

        Assert.Equal(originalId, document.AuthoringQuestId);
        Assert.Equal("Renamed", document.AuthoringKey);
        Assert.Equal(document.DisplayTitle, second.DisplayTitle);
    }

    [Fact]
    public async Task SaveAndReopenPreserveQuestAndNestedIdentities()
    {
        var directory = TemporaryDirectory();
        try
        {
            var participant = new InitialQuestParticipant(
                new NarrativeIdentityReference(
                    "actor:cayne",
                    "Cayne",
                    NarrativeIdentityKind.ActorIdentity),
                "Cayne",
                NarrativeRoleKind.QuestGiver,
                NarrativeBindingIntent.ExistingActorIdentity,
                RequiresAliasPlan: true);
            var created = new AuthoringProjectSession("project-1")
                .CreateQuest(Request("EOB_CayneIntro") with
                {
                    InitialParticipant = participant,
                });
            var path = Path.Combine(directory, "EOB_CayneIntro.nwdraft");

            await new NarrativeAuthoringDocumentWriter().WriteAsync(
                created,
                path);
            var reopened = await new NarrativeAuthoringDocumentReader()
                .ReadAsync(path);
            var discovered = await new PluginBenchDraftCatalog().LoadAsync(
                directory,
                "project-1");
            var reopenedProject = new AuthoringProjectSession(
                "project-1",
                discovered.Entries.Select(entry =>
                    new AuthoringProjectCatalogEntry(
                        entry.Document,
                        entry.DraftPath)));

            Assert.Equal(created.AuthoringQuestId, reopened.AuthoringQuestId);
            Assert.Equal(created.AuthoringKey, reopened.AuthoringKey);
            Assert.Equal(created.DisplayTitle, reopened.DisplayTitle);
            Assert.Equal(created.Origin, reopened.Origin);
            Assert.Equal(
                created.PluginBenchProjectId,
                reopened.PluginBenchProjectId);
            Assert.Equal(
                created.CastMembers.Select(value => value.CastMemberId),
                reopened.CastMembers.Select(value => value.CastMemberId));
            Assert.Equal(
                created.Roles.Select(value => value.RoleId),
                reopened.Roles.Select(value => value.RoleId));
            Assert.Equal(
                created.BindingSlots.Select(value => value.AliasId),
                reopened.BindingSlots.Select(value => value.AliasId));
            Assert.Equal(
                created.BindingSlots.Select(value => value.BindingIntent),
                reopened.BindingSlots.Select(value => value.BindingIntent));
            var catalogQuest = Assert.Single(
                reopenedProject.Catalog.Entries).Document;
            Assert.Equal(created.AuthoringQuestId, catalogQuest.AuthoringQuestId);
            Assert.Equal(created.AuthoringKey, catalogQuest.AuthoringKey);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task DraftCatalogRejectsDuplicateProjectAuthoringKey()
    {
        var directory = TemporaryDirectory();
        try
        {
            var first = new AuthoringQuestCreationService().Create(
                Request("Duplicate"));
            var second = new AuthoringQuestCreationService().Create(
                Request("duplicate"));
            var writer = new NarrativeAuthoringDocumentWriter();
            await writer.WriteAsync(first, Path.Combine(directory, "a.nwdraft"));
            await writer.WriteAsync(second, Path.Combine(directory, "b.nwdraft"));

            var catalog = await new PluginBenchDraftCatalog().LoadAsync(
                directory,
                "project-1");

            Assert.Single(catalog.Entries);
            var diagnostic = Assert.Single(catalog.Diagnostics);
            Assert.Equal(AuthoringDiagnosticSeverity.Error, diagnostic.Severity);
            Assert.Contains("AuthoringKey", diagnostic.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void VersionEightNewQuestGetsDeterministicMigrationKey()
    {
        var created = new AuthoringProjectSession("project-1")
            .CreateQuest(Request("Original"));
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var root = JsonNode.Parse(serializer.Serialize(created))!.AsObject();
        root["formatVersion"] = 8;
        root.Remove("authoringKey");
        root.Remove("displayTitle");

        var first = serializer.Deserialize(
            System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()),
            "legacy-v8");
        var second = serializer.Deserialize(
            System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()),
            "legacy-v8");

        Assert.Equal(
            $"DraftQuest_{created.AuthoringQuestId.Value[..8]}",
            first.AuthoringKey);
        Assert.Equal(first.AuthoringKey, second.AuthoringKey);
        Assert.Equal(created.AuthoringQuestId, first.AuthoringQuestId);
    }

    [Fact]
    public void CurrentVersionNewQuestWithoutKeyIsCorrupt()
    {
        var created = new AuthoringProjectSession("project-1")
            .CreateQuest(Request("Original"));
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var root = JsonNode.Parse(serializer.Serialize(created))!.AsObject();
        root.Remove("authoringKey");
        var deserialized = serializer.Deserialize(
            System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()),
            "current-v9");

        var exception = Assert.Throws<NarrativeAuthoringDraftException>(() =>
            new NarrativeAuthoringDocumentValidator().Validate(deserialized));

        Assert.Contains("AuthoringKey", exception.Message);
    }

    private static AuthoringQuestCreationRequest Request(string key) => new(
        "project-1",
        Path.Combine(Path.GetTempPath(), "PluginBench", "project.json"),
        Path.Combine("Source", "Baseline.esp"),
        "test.adapter",
        "Baseline.esp",
        Path.Combine(Path.GetTempPath(), "PluginBench", "Source", "Baseline.esp"),
        new AuthoringSourceFingerprint(
            4,
            DateTimeOffset.UnixEpoch,
            new string('A', 64)),
        key,
        "A Guard Gone Missing");

    private static string TemporaryDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"NarrativeWorkbench-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
