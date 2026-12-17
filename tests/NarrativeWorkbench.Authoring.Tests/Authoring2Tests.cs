using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class Authoring2Tests
{
    [Theory]
    [InlineData(AuthoringNodeKind.DialogueEntry, "New Dialogue Entry")]
    [InlineData(AuthoringNodeKind.NpcResponse, "New NPC Response")]
    [InlineData(AuthoringNodeKind.PlayerChoice, "New Player Choice")]
    [InlineData(AuthoringNodeKind.Condition, "New Condition")]
    [InlineData(AuthoringNodeKind.Terminal, "New Terminal")]
    public void CreationUsesStableDraftIdentityAndDefaults(
        AuthoringNodeKind kind,
        string title)
    {
        var session = new AuthoringSession(
            AuthoringDocumentTests.CreateDocument());
        session.EnterEditMode();

        var node = session.CreateNode(kind, new AuthoringPoint(30, 40));

        Assert.StartsWith("draft-node:", node.AuthoringNodeId);
        Assert.Null(node.SourceProjectionId);
        Assert.False(node.IsSourceBacked);
        Assert.Equal(AuthoringChangeState.New, node.ChangeState);
        Assert.Equal(title, node.Title);
        Assert.NotEmpty(node.Pins);
        Assert.True(session.IsDirty);
    }

    [Fact]
    public void PlacementSelectConsumeAndCancelAreDeterministic()
    {
        var placement = new AuthoringPlacementController();
        placement.Select(AuthoringNodeKind.PlayerChoice);

        Assert.Equal(
            AuthoringNodeKind.PlayerChoice,
            placement.Consume());
        Assert.False(placement.IsPlacementActive);

        placement.Select(AuthoringNodeKind.NpcResponse);
        placement.Cancel();
        Assert.False(placement.IsPlacementActive);
    }

    [Fact]
    public void DialoguePathSupportsEditingConnectionsAndValidation()
    {
        var session = new AuthoringSession(
            AuthoringDocumentTests.CreateDocument());
        session.EnterEditMode();
        var choice = session.CreateNode(
            AuthoringNodeKind.PlayerChoice,
            new AuthoringPoint(100, 0));
        var response = session.CreateNode(
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(200, 0));
        var terminal = session.CreateNode(
            AuthoringNodeKind.Terminal,
            new AuthoringPoint(300, 0));
        session.UpdateNode(
            choice.AuthoringNodeId,
            "What happens next?",
            "Authored path",
            null,
            AuthoringTerminalKind.Unspecified,
            null);
        session.UpdateNode(
            response.AuthoringNodeId,
            "We continue from here.",
            null,
            null,
            AuthoringTerminalKind.Unspecified,
            null);

        session.CreateConnection(
            "entry", "start",
            choice.AuthoringNodeId, "presented-by");
        session.CreateConnection(
            choice.AuthoringNodeId, "selected-path",
            response.AuthoringNodeId, "flow-in");
        session.CreateConnection(
            response.AuthoringNodeId, "continue",
            terminal.AuthoringNodeId, "end-flow");

        var issues = session.Validate();

        Assert.DoesNotContain(
            issues,
            issue => issue.Severity == AuthoringDiagnosticSeverity.Error);
    }

    [Fact]
    public void GrammarRejectsDuplicateSelfAndTerminalOutput()
    {
        var document = AuthoringDocumentTests.CreateDocument();
        var choice = document.CreateNode(
            AuthoringNodeKind.PlayerChoice,
            new AuthoringPoint(1, 1));
        var terminal = document.CreateNode(
            AuthoringNodeKind.Terminal,
            new AuthoringPoint(2, 2));
        var grammar = AuthoringGraphGrammar.Default;

        Assert.Equal(
            "CONNECTION_SELF",
            grammar.Validate(
                document,
                choice.AuthoringNodeId,
                "selected-path",
                choice.AuthoringNodeId,
                "presented-by").Code);
        Assert.Equal(
            "CONNECTION_TERMINAL_OUTPUT",
            grammar.Validate(
                document,
                terminal.AuthoringNodeId,
                "continue",
                choice.AuthoringNodeId,
                "presented-by").Code);

        document.AddConnection(new NarrativeAuthoringConnection(
            "new-connection",
            null,
            "entry",
            "start",
            choice.AuthoringNodeId,
            "presented-by",
            null,
            false,
            AuthoringChangeState.New,
            []));
        Assert.Equal(
            "CONNECTION_DUPLICATE",
            grammar.Validate(
                document,
                "entry",
                "start",
                choice.AuthoringNodeId,
                "presented-by").Code);
    }

    [Fact]
    public void SourceDialogueIsDirectlyEditableWhileDeletionIsProtected()
    {
        var original = AuthoringDocumentTests.CreateDocument();
        var sourceResponse = new NarrativeAuthoringNode(
            "source-response",
            "projection-response",
            AuthoringNodeKind.NpcResponse,
            "Imported response",
            new AuthoringPoint(2, 3),
            true,
            AuthoringChangeState.Unchanged,
            [new AuthoringSourceLink("000002:Test.esp", "Test.esp")],
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.NpcResponse,
                false,
                false),
            dialogueText: "Original");
        var document = new NarrativeAuthoringDocument(
            original.DocumentId,
            original.SourceAdapterId,
            original.SourcePluginFilename,
            original.SourcePluginPath,
            original.SourcePluginFingerprint,
            original.SourceQuestIdentity,
            original.CreatedUtc,
            original.ModifiedUtc,
            original.Nodes.Concat([sourceResponse]),
            original.Connections);
        var session = new AuthoringSession(document);
        session.EnterEditMode();
        Assert.True(session.UpdateNode(
            "source-response",
            "Revised existing response",
            "Draft note",
            null,
            AuthoringTerminalKind.Unspecified,
            null));
        var revised = session.Document.FindNode("source-response");
        Assert.Equal("Revised existing response", revised?.DialogueText);
        Assert.Equal("Original", revised?.OriginalDialogueText);
        Assert.Equal("000002:Test.esp", revised?.SourceLinks.Single().Identity);
        Assert.Equal(AuthoringChangeState.Modified, revised?.ChangeState);
        Assert.True(session.RevertSourceBackedNode("source-response"));
        var reverted = session.Document.FindNode("source-response");
        Assert.Equal("Original", reverted?.DialogueText);
        Assert.True(reverted?.IsEditableInDraft);
        Assert.False(session.ModifySourceBackedNode("source-response"));
        Assert.Throws<InvalidOperationException>(
            () => session.ModifySourceBackedNode("entry"));
        Assert.Throws<InvalidOperationException>(
            () => session.DeleteDraftNode("entry"));

        var created = session.CreateNode(
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(4, 5));
        Assert.True(session.DeleteDraftNode(created.AuthoringNodeId));
        Assert.Null(session.Document.FindNode(created.AuthoringNodeId));
    }

    [Fact]
    public void UndoRedoTracksSavedMarkerAndSessionsAreIsolated()
    {
        var first = new AuthoringSession(
            AuthoringDocumentTests.CreateDocument());
        var second = new AuthoringSession(
            AuthoringDocumentTests.CreateDocument("quest-b"));
        first.EnterEditMode();
        second.EnterEditMode();
        first.CreateNode(
            AuthoringNodeKind.Terminal,
            new AuthoringPoint(8, 9));

        Assert.True(first.CanUndo);
        Assert.False(second.CanUndo);
        Assert.True(first.Undo());
        Assert.False(first.IsDirty);
        Assert.True(first.Redo());
        Assert.True(first.IsDirty);
        first.MarkSaved("authoring2.nwdraft");
        Assert.False(first.IsDirty);
    }

    [Fact]
    public async Task VersionTwoRoundTripPreservesConditionAndConnections()
    {
        var session = new AuthoringSession(
            AuthoringDocumentTests.CreateDocument());
        session.EnterEditMode();
        var condition = session.CreateNode(
            AuthoringNodeKind.Condition,
            new AuthoringPoint(10, 11));
        session.UpdateNode(
            condition.AuthoringNodeId,
            null,
            "Relationship gate",
            "Friendly Gate",
            AuthoringTerminalKind.Unspecified,
            new AuthoringCondition(
                AuthoringConditionPreset.RelationshipRank,
                "RunOn",
                "000014:Skyrim.esm",
                AuthoringComparisonOperator.GreaterThanOrEqual,
                "1"));
        var path = Path.Combine(
            Path.GetTempPath(),
            $"{Guid.NewGuid():N}.nwdraft");
        try
        {
            await new NarrativeAuthoringDocumentWriter().WriteAsync(
                session.Document,
                path);
            var restored =
                await new NarrativeAuthoringDocumentReader().ReadAsync(path);

            Assert.Equal(
                NarrativeAuthoringFormatVersion.Current,
                restored.FormatVersion);
            var restoredNode = restored.FindNode(
                condition.AuthoringNodeId);
            Assert.Equal(
                AuthoringConditionPreset.RelationshipRank,
                restoredNode?.Condition?.Preset);
            Assert.Equal("Friendly Gate", restoredNode?.TitleOverride);
            Assert.Equal("Relationship gate", restoredNode?.AuthorNote);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AttachmentDetectsChangedSourceWrongQuestAndOrphans()
    {
        var document = AuthoringDocumentTests.CreateDocument();
        var service = new AuthoringDraftAttachmentService();
        var changed = new AuthoringSourceFingerprint(
            11,
            DateTimeOffset.UnixEpoch,
            new string('B', 64));

        var changedResult = service.Evaluate(
            document,
            "test.adapter",
            "Test.esp",
            "quest-a",
            changed,
            []);
        var wrongQuest = service.Evaluate(
            document,
            "test.adapter",
            "Test.esp",
            "other",
            document.SourcePluginFingerprint,
            ["projection-entry"]);

        Assert.Equal(
            AuthoringDraftAttachmentStatus.SourceChanged,
            changedResult.Status);
        Assert.Contains("entry", changedResult.OrphanedNodeIds);
        Assert.Equal(
            AuthoringDraftAttachmentStatus.WrongQuest,
            wrongQuest.Status);
    }

    [Fact]
    public void ValidationMapsBlankUnreachableAndIncompleteIssuesToNodes()
    {
        var document = AuthoringDocumentTests.CreateDocument();
        var response = document.CreateNode(
            AuthoringNodeKind.NpcResponse,
            new AuthoringPoint(1, 2));
        var condition = document.CreateNode(
            AuthoringNodeKind.Condition,
            new AuthoringPoint(3, 4));

        var issues = new AuthoringValidationService().Validate(document);

        Assert.Contains(issues, issue =>
            issue.Code == "NPC_RESPONSE_BLANK"
            && issue.ElementId == response.AuthoringNodeId);
        Assert.Contains(issues, issue =>
            issue.Code == "NODE_UNREACHABLE"
            && issue.ElementId == condition.AuthoringNodeId);
        Assert.Contains(issues, issue =>
            issue.Code == "CONDITION_INCOMPLETE"
            && issue.ElementId == condition.AuthoringNodeId);
    }
}
