using System.Text;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class AliasFoundationTests
{
    [Fact]
    public void NewQuestUsesGuidIdentityWithoutSourceIdentity()
    {
        var questId = AuthoringQuestId.Create();

        var document = NewQuest(questId);

        Assert.Equal(AuthoringQuestOrigin.NewQuest, document.Origin);
        Assert.Equal(questId, document.AuthoringQuestId);
        Assert.Null(document.SourceQuestIdentity);
        Assert.True(Guid.TryParse(document.AuthoringQuestId.Value, out _));
    }

    [Fact]
    public void NewQuestWithConnectionValidatesWithoutLosingDraftIdentity()
    {
        var questId = AuthoringQuestId.Create();
        var entryPins = AuthoringPinRegistry.Default.GetPins(
            AuthoringNodeKind.DialogueEntry,
            false,
            true);
        var responsePins = AuthoringPinRegistry.Default.GetPins(
            AuthoringNodeKind.NpcResponse,
            true,
            false);
        var entry = new NarrativeAuthoringNode(
            "entry",
            null,
            AuthoringNodeKind.DialogueEntry,
            "Greeting",
            new AuthoringPoint(0, 0),
            false,
            AuthoringChangeState.New,
            [],
            entryPins);
        var response = new NarrativeAuthoringNode(
            "response",
            null,
            AuthoringNodeKind.NpcResponse,
            "Response",
            new AuthoringPoint(200, 0),
            false,
            AuthoringChangeState.New,
            [],
            responsePins,
            dialogueText: "Hello.");
        var connection = new NarrativeAuthoringConnection(
            "connection",
            null,
            entry.AuthoringNodeId,
            entryPins.Single(pin =>
                pin.Direction == AuthoringPinDirection.Output).PinId,
            response.AuthoringNodeId,
            responsePins.Single(pin =>
                pin.Direction == AuthoringPinDirection.Input
                && pin.Semantic == AuthoringPinSemantic.Flow).PinId,
            null,
            false,
            AuthoringChangeState.New,
            []);
        var document = NewQuest(
            questId,
            nodes: [entry, response],
            connections: [connection]);

        var exception = Record.Exception(() =>
            new AuthoringValidationService().Validate(document));

        Assert.Null(exception);
        Assert.Equal(AuthoringQuestOrigin.NewQuest, document.Origin);
        Assert.Equal(questId, document.AuthoringQuestId);
        Assert.Null(document.SourceQuestIdentity);
    }

    [Fact]
    public void CastRoleAndAuthoredAliasLinkWithoutEngineIdentifiers()
    {
        var questId = AuthoringQuestId.Create();
        var castId = NarrativeCastMemberId.Create();
        var roleId = NarrativeRoleId.Create();
        var aliasId = AuthoringAliasId.Create();
        var role = new NarrativeRole(
            roleId,
            questId,
            castId,
            NarrativeRoleKind.PrimarySpeaker);
        var cast = new NarrativeCastMember(
            castId,
            questId,
            "Cayne",
            new NarrativeIdentityReference(
                "000123:Example.esp",
                "Cayne",
                NarrativeIdentityKind.ActorIdentity),
            [roleId]);
        var alias = new NarrativeBindingSlot(
            aliasId,
            questId,
            "PrimarySpeaker",
            NarrativeBindingTargetKind.Actor,
            NarrativeBindingIntent.ExistingActorIdentity,
            [
                NarrativeAliasPurpose.DialogueSpeaker,
                NarrativeAliasPurpose.ConditionSubject,
            ],
            NarrativeBindingOwnership.DraftOwned,
            castId,
            roleId,
            cast.ActorIdentity);
        var document = NewQuest(
            questId,
            castMembers: [cast],
            roles: [role],
            aliases: [alias]);

        var issues = new AuthoringValidationService().Validate(document);

        Assert.DoesNotContain(issues, issue =>
            issue.Severity == AuthoringDiagnosticSeverity.Error);
        Assert.Null(alias.SourceAlias);
        Assert.Equal(castId, alias.LinkedCastMemberId);
        Assert.Equal(roleId, alias.PrimaryRoleId);
        Assert.Equal(2, alias.Purposes.Count);
    }

    [Fact]
    public void AddingRoleUpdatesOwningCastMemberIndex()
    {
        var questId = AuthoringQuestId.Create();
        var castId = NarrativeCastMemberId.Create();
        var document = NewQuest(
            questId,
            castMembers:
            [
                new NarrativeCastMember(
                    castId,
                    questId,
                    "Cayne",
                    null,
                    []),
            ]);
        var role = new NarrativeRole(
            NarrativeRoleId.Create(),
            questId,
            castId,
            NarrativeRoleKind.PrimarySpeaker);
        var session = new AuthoringSession(document);
        session.EnterEditMode();

        Assert.True(session.AddRole(role));

        Assert.Contains(
            role.RoleId,
            Assert.Single(session.Document.CastMembers).RoleIds);
        Assert.DoesNotContain(
            session.Validate(),
            issue => issue.Code == "ROLE_CAST_LINK_MISSING");
    }

    [Fact]
    public void ValidationRejectsRoleMissingFromCastMemberIndex()
    {
        var questId = AuthoringQuestId.Create();
        var castId = NarrativeCastMemberId.Create();
        var role = new NarrativeRole(
            NarrativeRoleId.Create(),
            questId,
            castId,
            NarrativeRoleKind.PrimarySpeaker);
        var document = NewQuest(
            questId,
            castMembers:
            [
                new NarrativeCastMember(
                    castId,
                    questId,
                    "Cayne",
                    null,
                    []),
            ],
            roles: [role]);

        var issues = new AuthoringValidationService().Validate(document);

        Assert.Contains(issues, issue =>
            issue.Code == "ROLE_CAST_LINK_MISSING");
    }

    [Fact]
    public void ImportedAliasesAreImmutable()
    {
        var document = AuthoringDocumentTests.CreateDocument();
        var sourceReference = new SourceAliasReference(
            document.AuthoringQuestId,
            document.SourceQuestIdentity!,
            3,
            "03");
        var alias = new NarrativeBindingSlot(
            AuthoringAliasId.FromSource(document.AuthoringQuestId, 3),
            document.AuthoringQuestId,
            "Steward",
            NarrativeBindingTargetKind.Actor,
            NarrativeBindingIntent.RuntimeAssigned,
            [NarrativeAliasPurpose.DialogueSpeaker],
            NarrativeBindingOwnership.SourceBacked,
            sourceAlias: sourceReference);
        Assert.True(document.AddBindingSlot(alias));

        Assert.Throws<InvalidOperationException>(() =>
            document.ReplaceBindingSlot(new NarrativeBindingSlot(
                alias.AliasId,
                alias.OwningQuestId,
                "Changed",
                alias.TargetKind,
                alias.BindingIntent,
                alias.Purposes,
                alias.Ownership,
                sourceAlias: sourceReference)));
        Assert.Throws<InvalidOperationException>(() =>
            document.RemoveBindingSlot(alias.AliasId));
    }

    [Fact]
    public void DialogueAndConditionUseTypedDraftAliasReferences()
    {
        var questId = AuthoringQuestId.Create();
        var alias = DraftActorAlias(questId, "QuestGiver");
        var condition = AuthoringAliasConditionService.BindDraftAlias(
            AliasCondition(),
            "alias",
            alias);
        var response = DraftResponse(
            questId,
            new DraftAliasReference(questId, alias.AliasId),
            condition);
        var document = NewQuest(
            questId,
            nodes: [response],
            aliases: [alias]);

        var speaker = Assert.IsType<DraftAliasReference>(
            response.SpeakerAliasReference);
        var parameter = condition.Instance.GetParameter("alias");

        Assert.Equal(alias.AliasId, speaker.AliasId);
        Assert.IsType<DraftAliasReference>(parameter?.AliasReference);
        Assert.DoesNotContain(
            new AuthoringValidationService().Validate(document),
            issue => issue.Code.Contains("ALIAS_REFERENCE", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidationSeparatesPlanningWarningsFromErrors()
    {
        var questId = AuthoringQuestId.Create();
        var alias = new NarrativeBindingSlot(
            AuthoringAliasId.Create(),
            questId,
            "RuntimeSpeaker",
            NarrativeBindingTargetKind.Actor,
            NarrativeBindingIntent.RuntimeAssigned,
            [NarrativeAliasPurpose.DialogueSpeaker],
            NarrativeBindingOwnership.DraftOwned);
        var document = NewQuest(
            questId,
            nodes:
            [
                DraftResponse(
                    questId,
                    new DraftAliasReference(questId, alias.AliasId)),
            ],
            aliases: [alias]);

        var issues = new AuthoringValidationService().Validate(document);

        Assert.Contains(issues, issue =>
            issue.Code == "ALIAS_RUNTIME_PLAN_PENDING"
            && issue.Severity
                == AuthoringDiagnosticSeverity.PlanningWarning);
        Assert.DoesNotContain(issues, issue =>
            issue.Code == "DIALOGUE_SPEAKER_ALIAS_MISSING");
    }

    [Fact]
    public void ValidationRejectsCrossQuestAndDanglingReferences()
    {
        var questId = AuthoringQuestId.Create();
        var otherQuestId = AuthoringQuestId.Create();
        var document = NewQuest(
            questId,
            nodes:
            [
                DraftResponse(
                    questId,
                    new DraftAliasReference(
                        otherQuestId,
                        AuthoringAliasId.Create())),
            ]);

        var issues = new AuthoringValidationService().Validate(document);

        Assert.Contains(issues, issue =>
            issue.Code == "ALIAS_REFERENCE_CROSS_QUEST"
            && issue.Severity == AuthoringDiagnosticSeverity.Error);
    }

    [Fact]
    public void ValidationRejectsDuplicateAliasIdsAndNames()
    {
        var questId = AuthoringQuestId.Create();
        var first = DraftActorAlias(questId, "Speaker");
        var second = new NarrativeBindingSlot(
            first.AliasId,
            questId,
            "speaker",
            NarrativeBindingTargetKind.Actor,
            NarrativeBindingIntent.Player,
            [NarrativeAliasPurpose.DialogueSpeaker],
            NarrativeBindingOwnership.DraftOwned,
            boundIdentity: first.BoundIdentity);
        var document = NewQuest(
            questId,
            aliases: [first, second]);

        var issues = new AuthoringValidationService().Validate(document);

        Assert.Contains(issues, issue =>
            issue.Code == "ALIAS_ID_DUPLICATE");
        Assert.Contains(issues, issue =>
            issue.Code == "ALIAS_NAME_DUPLICATE");
    }

    [Fact]
    public async Task DraftCatalogKeepsValidEntriesWhenOneDraftIsCorrupt()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"NarrativeWorkbench-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            const string projectId = "project-1";
            var document = NewQuest(
                AuthoringQuestId.Create(),
                pluginBenchProjectId: projectId);
            await new NarrativeAuthoringDocumentWriter().WriteAsync(
                document,
                Path.Combine(directory, "valid.nwdraft"));
            await File.WriteAllTextAsync(
                Path.Combine(directory, "corrupt.nwdraft"),
                """{"formatVersion":6,"nodes":[""");

            var result = await new PluginBenchDraftCatalog().LoadAsync(
                directory,
                projectId);

            Assert.Single(result.Entries);
            Assert.Single(result.Diagnostics);
            Assert.Contains(
                "corrupt",
                result.Diagnostics[0].Message,
                StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void VersionSixRoundTripIsDeterministic()
    {
        var questId = AuthoringQuestId.Create();
        var alias = DraftActorAlias(questId, "Speaker");
        var node = DraftResponse(
            questId,
            new DraftAliasReference(questId, alias.AliasId),
            AuthoringAliasConditionService.BindDraftAlias(
                AliasCondition(),
                "alias",
                alias));
        var document = NewQuest(
            questId,
            nodes: [node],
            aliases: [alias]);
        var serializer = new NarrativeAuthoringDocumentSerializer();

        var first = serializer.Serialize(document);
        var restored = serializer.Deserialize(first, "memory");
        var second = serializer.Serialize(restored);

        Assert.Equal(first, second);
        Assert.Equal(NarrativeAuthoringFormatVersion.Current,
            restored.FormatVersion);
        Assert.Equal(AuthoringQuestOrigin.NewQuest, restored.Origin);
        Assert.IsType<DraftAliasReference>(
            restored.Nodes.Single().SpeakerAliasReference);
        Assert.IsType<DraftAliasReference>(
            restored.Nodes.Single().Condition?.Instance
                .GetParameter("alias")?.AliasReference);
    }

    [Fact]
    public void VersionFiveMigratesWithoutReadingSourcePlugin()
    {
        var document = AuthoringDocumentTests.CreateDocument();
        var conditionNode = DraftResponse(
            document.AuthoringQuestId,
            null,
            new AuthoringCondition(
                AuthoringConditionPreset.SpeakerMatchesQuestAlias,
                aliasId: 7),
            isSourceBacked: true);
        var sourceDocument = new NarrativeAuthoringDocument(
            document.DocumentId,
            document.SourceAdapterId,
            document.SourcePluginFilename,
            @"Z:\Missing\Test.esp",
            document.SourcePluginFingerprint,
            document.SourceQuestIdentity,
            document.CreatedUtc,
            document.ModifiedUtc,
            document.Nodes.Concat([conditionNode]),
            []);
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var json = Encoding.UTF8.GetString(serializer.Serialize(sourceDocument))
            .Replace(
                $"\"formatVersion\": {NarrativeAuthoringFormatVersion.Current}",
                "\"formatVersion\": 5",
                StringComparison.Ordinal);

        var migrated = serializer.Deserialize(
            Encoding.UTF8.GetBytes(json),
            "legacy-v5");
        var migratedAlias = migrated.FindNode("response")?.Condition
            ?.Instance.GetParameter("alias")?.AliasReference;

        Assert.Equal(AuthoringQuestOrigin.SourceBacked, migrated.Origin);
        var sourceAlias = Assert.IsType<SourceAliasReference>(migratedAlias);
        Assert.Equal(7, sourceAlias.NumericAliasId);
        Assert.Equal("7", sourceAlias.RawValue);
    }

    private static NarrativeAuthoringDocument NewQuest(
        AuthoringQuestId questId,
        IEnumerable<NarrativeAuthoringNode>? nodes = null,
        IEnumerable<NarrativeAuthoringConnection>? connections = null,
        IEnumerable<NarrativeCastMember>? castMembers = null,
        IEnumerable<NarrativeRole>? roles = null,
        IEnumerable<NarrativeBindingSlot>? aliases = null,
        string? pluginBenchProjectId = null) =>
        new(
            $"new-{questId.Value}",
            "test.adapter",
            "ProjectBaseline.esp",
            null,
            null,
            null,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            nodes ?? [],
            connections ?? [],
            pluginBenchProjectId: pluginBenchProjectId,
            pluginBenchManifestPath: pluginBenchProjectId is null
                ? null
                : Path.Combine(Path.GetTempPath(), "project.json"),
            pluginBenchBaselineRelativePath: pluginBenchProjectId is null
                ? null
                : Path.Combine("Source", "ProjectBaseline.esp"),
            authoringQuestId: questId,
            origin: AuthoringQuestOrigin.NewQuest,
            castMembers: castMembers,
            roles: roles,
            bindingSlots: aliases,
            authoringKey: $"Quest_{questId.Value[..8]}");

    private static NarrativeBindingSlot DraftActorAlias(
        AuthoringQuestId questId,
        string name) =>
        new(
            AuthoringAliasId.Create(),
            questId,
            name,
            NarrativeBindingTargetKind.Actor,
            NarrativeBindingIntent.Player,
            [NarrativeAliasPurpose.DialogueSpeaker],
            NarrativeBindingOwnership.DraftOwned,
            boundIdentity: new NarrativeIdentityReference(
                "canonical:player",
                "Player",
                NarrativeIdentityKind.Player));

    private static NarrativeAuthoringNode DraftResponse(
        AuthoringQuestId questId,
        AuthoringAliasReference? speaker,
        AuthoringCondition? condition = null,
        bool isSourceBacked = false) =>
        new(
            "response",
            isSourceBacked ? "source-response" : null,
            AuthoringNodeKind.NpcResponse,
            "Response",
            new AuthoringPoint(0, 0),
            isSourceBacked,
            AuthoringChangeState.Unchanged,
            [],
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.NpcResponse,
                false,
                false),
            dialogueText: "Hello.",
            condition: condition,
            speakerAliasReference: speaker);

    private static AuthoringCondition AliasCondition() =>
        new(
            new ConditionInstance(
                new ConditionDefinitionId("skyrim.alias.speaker-matches"),
                [
                    new ConditionParameterValue(
                        "alias",
                        ConditionParameterKind.QuestAlias,
                        null),
                ],
                ConditionRunOnTargetKind.Subject,
                AuthoringComparisonOperator.Equal,
                "true"));
}
