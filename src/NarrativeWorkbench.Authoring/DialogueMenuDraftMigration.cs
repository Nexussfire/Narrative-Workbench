namespace NarrativeWorkbench.Authoring;

internal sealed record DialogueMenuMigrationResult(
    IReadOnlyList<NarrativeAuthoringNode> Nodes,
    IReadOnlyList<NarrativeAuthoringConnection> Connections,
    NarrativeFlowState NarrativeFlow,
    IReadOnlyList<AuthoringValidationIssue> Diagnostics);

internal static class DialogueMenuDraftMigration
{
    public static DialogueMenuMigrationResult MigrateV12(
        AuthoringQuestId questId,
        IReadOnlyList<NarrativeAuthoringNode> originalNodes,
        IReadOnlyList<NarrativeAuthoringConnection> originalConnections,
        NarrativeFlowState originalFlow)
    {
        var nodes = originalNodes.ToList();
        var connections = originalConnections.ToList();
        var menus = originalFlow.DialogueMenus.ToList();
        var conversations = new List<AuthoringConversation>();
        var diagnostics = new List<AuthoringValidationIssue>();

        foreach (var conversation in originalFlow.Conversations)
        {
            var choiceIds = conversation.OrderedNodeIds
                .Where(nodeId => nodes.FirstOrDefault(node =>
                    node.AuthoringNodeId == nodeId)?.Kind
                    == AuthoringNodeKind.PlayerChoice)
                .ToArray();
            if (choiceIds.Length == 0
                || menus.Any(menu => menu.ConversationId
                    == conversation.ConversationId))
            {
                conversations.Add(conversation);
                continue;
            }

            var membershipEdges = connections
                .Where(connection => choiceIds.Contains(
                        connection.TargetNodeId,
                        StringComparer.Ordinal)
                    && connection.TargetPinId == "presented-by"
                    && connection.Kind == ConditionConnectionKind.Flow
                    && !connection.IsSourceBacked)
                .ToArray();
            var presenterIds = membershipEdges
                .Select(connection => connection.SourceNodeId)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (presenterIds.Length != 1
                || membershipEdges.Select(connection => connection.TargetNodeId)
                    .Distinct(StringComparer.Ordinal).Count() != choiceIds.Length)
            {
                diagnostics.Add(Ambiguous(conversation));
                conversations.Add(conversation);
                continue;
            }

            var presenter = nodes.FirstOrDefault(node =>
                node.AuthoringNodeId == presenterIds[0]);
            var presenterOutput = presenter?.Pins.FirstOrDefault(pin =>
                pin.Direction == AuthoringPinDirection.Output
                && pin.Semantic is AuthoringPinSemantic.Continue
                    or AuthoringPinSemantic.SelectedPath
                    or AuthoringPinSemantic.Complete);
            if (presenter is null || presenterOutput is null)
            {
                diagnostics.Add(Ambiguous(conversation));
                conversations.Add(conversation);
                continue;
            }

            var menuId = DialogueMenuId.FromStableIdentity(
                questId,
                conversation.ConversationId,
                $"v12:{presenter.AuthoringNodeId}");
            var choiceNodes = choiceIds.Select(id => nodes.First(node =>
                node.AuthoringNodeId == id)).ToArray();
            var menuPosition = new AuthoringPoint(
                choiceNodes.Min(node => node.Position.X),
                choiceNodes.Min(node => node.Position.Y));
            var menuNode = new NarrativeAuthoringNode(
                menuId.Value,
                null,
                AuthoringNodeKind.DialogueMenu,
                conversation.Title,
                menuPosition,
                false,
                AuthoringChangeState.New,
                [],
                AuthoringPinRegistry.Default.GetPins(
                    AuthoringNodeKind.DialogueMenu,
                    true,
                    false),
                isEditableInDraft: true);
            nodes.Add(menuNode);
            menus.Add(new AuthoringDialogueMenu(
                menuId,
                questId,
                conversation.ConversationId,
                choiceIds.Select(id => new AuthoringDialogueMenuChoice(id)),
                DialogueMenuOrderBasis.AuthorDefined,
                order: menus.Count(value => value.ConversationId
                    == conversation.ConversationId) * 10));

            connections.RemoveAll(connection => membershipEdges.Contains(connection));
            connections.Add(new NarrativeAuthoringConnection(
                $"migration-menu-entry:{menuId.Value}",
                null,
                presenter.AuthoringNodeId,
                presenterOutput.PinId,
                menuId.Value,
                "enter-menu",
                "Present choices",
                false,
                AuthoringChangeState.New,
                [],
                ConditionConnectionKind.MenuTransition));

            var ordered = conversation.OrderedNodeIds.ToList();
            var presenterIndex = ordered.IndexOf(presenter.AuthoringNodeId);
            ordered.Insert(presenterIndex < 0 ? 0 : presenterIndex + 1, menuId.Value);
            conversations.Add(CopyConversation(conversation, ordered));
        }

        return new DialogueMenuMigrationResult(
            nodes.OrderBy(node => node.AuthoringNodeId, StringComparer.Ordinal).ToArray(),
            connections.OrderBy(connection => connection.AuthoringConnectionId,
                StringComparer.Ordinal).ToArray(),
            new NarrativeFlowState(
                conversations,
                originalFlow.AvailabilityPredicates,
                originalFlow.DialogueEffects,
                originalFlow.ActionIntents,
                originalFlow.SceneIntents,
                originalFlow.ResetTriggers,
                menus),
            diagnostics.AsReadOnly());
    }

    private static AuthoringValidationIssue Ambiguous(
        AuthoringConversation conversation) => new(
        AuthoringDiagnosticSeverity.PlanningWarning,
        "Legacy player choices could not be grouped into a dialogue menu without inventing ownership.",
        conversation.ConversationId.Value,
        "DIALOGUE_MENU_MIGRATION_AMBIGUOUS",
        "Group these choices explicitly in Narrative Flow.");

    private static AuthoringConversation CopyConversation(
        AuthoringConversation value,
        IEnumerable<string> orderedNodeIds) => new(
            value.ConversationId,
            value.OwningQuestId,
            value.Title,
            value.Placement,
            value.Necessity,
            value.Occurrence,
            orderedNodeIds,
            value.RelatedStoryBeatIds,
            value.ParticipantCastMemberIds,
            value.ParticipantRoleIds,
            value.BindingRequirementIds,
            value.AvailabilityMatch,
            value.AvailabilityPredicateIds,
            value.Satisfaction,
            value.OccurrenceStoryBeatId,
            value.ResetTriggerId,
            value.UnresolvedResetDescription,
            value.AuthorNote,
            value.Order);
}
