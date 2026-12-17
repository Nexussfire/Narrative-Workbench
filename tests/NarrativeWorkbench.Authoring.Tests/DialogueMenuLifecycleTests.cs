using NarrativeWorkbench.Authoring;
using System.Text;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class DialogueMenuLifecycleTests
{
    [Fact]
    public void MenuChoicesRoundTripInAuthorOrderWithoutReplacingNodeIdentity()
    {
        var session = Session();
        var conversation = session.CreateConversationWithInitialNode(
            "Opening", new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            conversation.ConversationId, new AuthoringPoint(300, 0));
        var first = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        var second = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 120));
        var editor = new NarrativeFlowAuthoringService();
        session.EditNarrativeFlow(document => editor.MoveMenuChoice(
            document.NarrativeFlow, menu.MenuId,
            second.AuthoringNodeId, 0));

        var serializer = new NarrativeAuthoringDocumentSerializer();
        var reopened = serializer.Deserialize(
            serializer.Serialize(session.Document), "menu.nwdraft");

        Assert.Equal(13, reopened.FormatVersion);
        var restored = Assert.Single(reopened.NarrativeFlow.DialogueMenus);
        Assert.Equal(menu.MenuId.Value, restored.MenuNodeId);
        Assert.Equal(
            [second.AuthoringNodeId, first.AuthoringNodeId],
            restored.Choices.Select(choice => choice.ChoiceNodeId));
        Assert.All(restored.Choices, choice => Assert.Equal(
            AuthoringNodeKind.PlayerChoice,
            reopened.FindNode(choice.ChoiceNodeId)?.Kind));
    }

    [Theory]
    [InlineData(DialogueChoiceReofferPolicy.RemainAvailable, true, true, true)]
    [InlineData(DialogueChoiceReofferPolicy.HideAfterSelection, false, false, false)]
    [InlineData(DialogueChoiceReofferPolicy.DisableAfterSelection, true, false, true)]
    [InlineData(DialogueChoiceReofferPolicy.ReofferAfterReset, true, false, true)]
    [InlineData(DialogueChoiceReofferPolicy.Unspecified, true, true, true)]
    public void PreviewKeepsChoiceLifecycleSessionOnly(
        DialogueChoiceReofferPolicy policy,
        bool visible,
        bool enabled,
        bool faded)
    {
        var session = Session();
        var initial = session.CreateConversationWithInitialNode(
            "Preview", new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            initial.ConversationId, new AuthoringPoint(300, 0));
        var choice = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        var editor = new NarrativeFlowAuthoringService();
        var definition = new AuthoringDialogueMenuChoice(
            choice.AuthoringNodeId, policy);
        var replacement = new AuthoringDialogueMenu(
            menu.MenuId, menu.OwningQuestId, menu.ConversationId,
            [definition], menu.OrderBasis);
        session.EditNarrativeFlow(document =>
            editor.ReplaceMenu(document, replacement));
        session.CreateConnection(choice.AuthoringNodeId, "selected-path",
            menu.MenuNodeId, "return-to-menu");
        var preview = new DialogueChoicePreviewSession(session.Document);
        preview.Activate(menu.MenuId);

        var result = preview.Select(choice.AuthoringNodeId);
        var presentation = preview.GetPresentation(definition);

        Assert.Equal(DialogueChoicePreviewTraversalStatus.Completed,
            result.Status);
        Assert.Equal(visible, presentation.IsVisible);
        Assert.Equal(enabled, presentation.IsEnabled);
        Assert.Equal(faded, presentation.IsFaded);
        Assert.Null(Assert.Single(session.Document.NarrativeFlow.DialogueMenus)
            .Choices.Single().AuthorNote);
    }

    [Fact]
    public void PreviewPreservesUnknownAndAnyOfSemantics()
    {
        var session = Session();
        var initial = session.CreateConversationWithInitialNode(
            "Preview conditions", new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            initial.ConversationId, new AuthoringPoint(300, 0));
        var choice = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        var passing = session.CreateNode(
            AuthoringNodeKind.Condition, new AuthoringPoint(450, 0));
        var missing = session.CreateNode(
            AuthoringNodeKind.Condition, new AuthoringPoint(450, 100));
        session.UpdateNode(
            passing.AuthoringNodeId,
            null,
            null,
            null,
            AuthoringTerminalKind.Unspecified,
            new AuthoringCondition(new ConditionInstance(
                new ConditionDefinitionId("test.pass"),
                [],
                ConditionRunOnTargetKind.Subject,
                AuthoringComparisonOperator.Equal,
                "true")));
        session.UpdateNode(
            missing.AuthoringNodeId,
            null,
            null,
            null,
            AuthoringTerminalKind.Unspecified,
            new AuthoringCondition(new ConditionInstance(
                new ConditionDefinitionId("test.unknown"),
                [],
                ConditionRunOnTargetKind.Subject,
                AuthoringComparisonOperator.Equal,
                "unknown")));
        session.CreateConnection(
            passing.AuthoringNodeId,
            "applies-to",
            choice.AuthoringNodeId,
            "conditions");
        session.CreateConnection(
            missing.AuthoringNodeId,
            "applies-to",
            choice.AuthoringNodeId,
            "conditions");
        session.CreateConnection(
            choice.AuthoringNodeId,
            "selected-path",
            menu.MenuNodeId,
            "return-to-menu");
        session.SetConditionGroupOperator(
            choice.AuthoringNodeId,
            ConditionLogicOperator.AnyOf);
        Assert.Equal(2, session.Document.Connections.Count(connection =>
            connection.Kind == ConditionConnectionKind.Gate
            && connection.TargetNodeId == choice.AuthoringNodeId));

        var before = new NarrativeAuthoringDocumentSerializer()
            .Serialize(session.Document);
        var preview = new DialogueChoicePreviewSession(
            session.Document,
            new TestEvaluator());
        preview.Activate(menu.MenuId);

        var result = preview.Select(choice.AuthoringNodeId);
        var presentation = preview.GetPresentation(
            Assert.Single(session.Document.NarrativeFlow.DialogueMenus)
                .Choices.Single());

        Assert.Equal(DialogueChoicePreviewTraversalStatus.Completed,
            result.Status);
        Assert.Equal(
            ConditionPreviewResultKind.True,
            result.ConditionEvaluation?.Evaluation.Result);
        Assert.Equal(DialogueChoicePreviewAvailability.Available,
            presentation.Availability);
        Assert.True(presentation.IsEnabled);
        Assert.Equal(
            before,
            new NarrativeAuthoringDocumentSerializer().Serialize(session.Document));

        session.SetConditionGroupOperator(
            choice.AuthoringNodeId,
            ConditionLogicOperator.AllOf);
        var allOf = new DialogueChoicePreviewSession(
            session.Document,
            new TestEvaluator());
        allOf.Activate(menu.MenuId);
        var allOfResult = allOf.Select(choice.AuthoringNodeId);

        Assert.Equal(DialogueChoicePreviewTraversalStatus.ConditionUnknown,
            allOfResult.Status);
        Assert.Equal(
            ConditionPreviewResultKind.Unknown,
            allOfResult.ConditionEvaluation?.Evaluation.Result);
    }

    [Fact]
    public void CreateMenuUndoRedoRestoresExactIdentity()
    {
        var session = Session();
        var initial = session.CreateConversationWithInitialNode(
            "Undo", new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            initial.ConversationId, new AuthoringPoint(300, 0));

        Assert.True(session.Undo());
        Assert.Empty(session.Document.NarrativeFlow.DialogueMenus);
        Assert.Null(session.Document.FindNode(menu.MenuNodeId));
        Assert.True(session.Redo());
        Assert.Equal(menu.MenuId,
            Assert.Single(session.Document.NarrativeFlow.DialogueMenus).MenuId);
        Assert.Equal(menu.MenuNodeId,
            session.Document.FindNode(menu.MenuNodeId)?.AuthoringNodeId);
    }

    [Fact]
    public void InspectorChoiceOperationsPersistAndUndoWithoutReplacingIdentity()
    {
        var session = Session();
        var initial = session.CreateConversationWithInitialNode(
            "Choice editing", new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            initial.ConversationId, new AuthoringPoint(300, 0));
        var first = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        var second = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 120));

        Assert.True(session.UpdateDialogueMenuChoice(
            first.AuthoringNodeId,
            DialogueChoiceReofferPolicy.DisableAfterSelection,
            AvailabilityMatchKind.AnyOf,
            [],
            null,
            "Keep visible so the player can see the exhausted option."));
        Assert.True(session.MoveDialogueMenuChoice(first.AuthoringNodeId, 1));

        var edited = Assert.Single(session.Document.NarrativeFlow.DialogueMenus);
        Assert.Equal([second.AuthoringNodeId, first.AuthoringNodeId],
            edited.Choices.Select(choice => choice.ChoiceNodeId));
        var editedChoice = edited.Choices[1];
        Assert.Equal(DialogueChoiceReofferPolicy.DisableAfterSelection,
            editedChoice.ReofferPolicy);
        Assert.Equal(AvailabilityMatchKind.AnyOf,
            editedChoice.AvailabilityMatch);
        Assert.Equal(first.AuthoringNodeId,
            session.Document.FindNode(first.AuthoringNodeId)?.AuthoringNodeId);

        Assert.True(session.Undo());
        Assert.Equal(first.AuthoringNodeId,
            Assert.Single(session.Document.NarrativeFlow.DialogueMenus)
                .Choices[0].ChoiceNodeId);
        Assert.True(session.Redo());
        Assert.Equal(first.AuthoringNodeId,
            Assert.Single(session.Document.NarrativeFlow.DialogueMenus)
                .Choices[1].ChoiceNodeId);

        var serializer = new NarrativeAuthoringDocumentSerializer();
        var reopened = serializer.Deserialize(
            serializer.Serialize(session.Document), "choice-options.nwdraft");
        var restored = Assert.Single(reopened.NarrativeFlow.DialogueMenus)
            .Choices[1];
        Assert.Equal(first.AuthoringNodeId, restored.ChoiceNodeId);
        Assert.Equal(DialogueChoiceReofferPolicy.DisableAfterSelection,
            restored.ReofferPolicy);
        Assert.Equal(AvailabilityMatchKind.AnyOf, restored.AvailabilityMatch);
        Assert.Contains("exhausted option", restored.AuthorNote,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Version12UniquePresenterMigratesWithoutReplacingChoiceIds()
    {
        var session = Session();
        var initial = session.CreateConversationWithInitialNode(
            "Legacy", new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.NpcResponse, new AuthoringPoint(0, 0));
        var first = session.CreateConversationNode(initial.ConversationId,
            AuthoringNodeKind.PlayerChoice, new AuthoringPoint(300, 0));
        var second = session.CreateConversationNode(initial.ConversationId,
            AuthoringNodeKind.PlayerChoice, new AuthoringPoint(300, 100));
        session.CreateConnection(initial.Node.AuthoringNodeId, "continue",
            first.AuthoringNodeId, "presented-by");
        session.CreateConnection(initial.Node.AuthoringNodeId, "continue",
            second.AuthoringNodeId, "presented-by");
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var legacyJson = Encoding.UTF8.GetString(
                serializer.Serialize(session.Document))
            .Replace("\"formatVersion\": 13", "\"formatVersion\": 12",
                StringComparison.Ordinal);

        var firstRead = serializer.Deserialize(
            Encoding.UTF8.GetBytes(legacyJson), "legacy.nwdraft");
        var secondRead = serializer.Deserialize(
            Encoding.UTF8.GetBytes(legacyJson), "legacy.nwdraft");

        var migrated = Assert.Single(firstRead.NarrativeFlow.DialogueMenus);
        Assert.Equal([first.AuthoringNodeId, second.AuthoringNodeId],
            migrated.Choices.Select(value => value.ChoiceNodeId));
        Assert.Equal(migrated.MenuId,
            Assert.Single(secondRead.NarrativeFlow.DialogueMenus).MenuId);
        Assert.Equal(first.AuthoringNodeId,
            firstRead.FindNode(first.AuthoringNodeId)?.AuthoringNodeId);
        Assert.DoesNotContain(firstRead.Connections, connection =>
            connection.TargetPinId == "presented-by");
    }

    [Fact]
    public void ResetPolicyRequiresExistingResetTrigger()
    {
        var session = Session();
        var initial = session.CreateConversationWithInitialNode(
            "Reset", new DialoguePlacement(
                DialoguePlacementKind.CustomOrUndecided),
            DialogueNecessity.Optional, DialogueOccurrence.Unspecified,
            AuthoringNodeKind.DialogueEntry, new AuthoringPoint(0, 0));
        var menu = session.CreateDialogueMenu(
            initial.ConversationId, new AuthoringPoint(300, 0));
        var choice = session.CreateDialogueMenuChoice(
            menu.MenuId, new AuthoringPoint(600, 0));
        var editor = new NarrativeFlowAuthoringService();
        var replacement = new AuthoringDialogueMenu(
            menu.MenuId, menu.OwningQuestId, menu.ConversationId,
            [new AuthoringDialogueMenuChoice(
                choice.AuthoringNodeId,
                DialogueChoiceReofferPolicy.ReofferAfterReset,
                resetTriggerId: ResetTriggerId.Create())],
            menu.OrderBasis);
        session.EditNarrativeFlow(document =>
            editor.ReplaceMenu(document, replacement));

        var issues = session.Validate();

        Assert.Contains(issues, issue =>
            issue.Code == "DIALOGUE_MENU_RESET_MISSING");
    }

    private static AuthoringSession Session()
    {
        var now = DateTimeOffset.UtcNow;
        var document = new NarrativeAuthoringDocument(
            "dialogue-menu-test", "test.adapter", "Empty.esp",
            null, null, null, now, now, [], [],
            authoringQuestId: AuthoringQuestId.Create(),
            origin: AuthoringQuestOrigin.NewQuest,
            pluginBenchProjectId: "project",
            pluginBenchManifestPath: Path.Combine(
                Path.GetTempPath(), "project.json"),
            pluginBenchBaselineRelativePath: "Source/Empty.esp",
            authoringKey: "DialogueMenuTest");
        document.MarkSaved(now);
        var session = new AuthoringSession(document);
        session.EnterEditMode();
        return session;
    }

    private sealed class TestEvaluator : IConditionPreviewEvaluator
    {
        public ConditionPreviewEvaluation Evaluate(
            AuthoringConditionGroupMember condition) =>
            condition.Condition?.DefinitionId.Value switch
            {
                "test.pass" => new(
                    ConditionPreviewResultKind.True,
                    "True because test state passes."),
                _ => new(
                    ConditionPreviewResultKind.Unknown,
                    "Unknown because test state was not supplied."),
            };
    }
}
