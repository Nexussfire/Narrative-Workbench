namespace NarrativeWorkbench.Authoring;

/// <summary>
/// Applies manual narrative-flow edits as immutable aggregate replacements.
/// Identity allocation is performed by the caller before the transaction is committed.
/// </summary>
public sealed class NarrativeFlowAuthoringService
{
    public NarrativeFlowState AddConversation(
        NarrativeAuthoringDocument document,
        AuthoringConversation conversation)
    {
        RequireOwner(document, conversation.OwningQuestId, "Conversation");
        if (document.NarrativeFlow.Conversations.Any(value =>
            value.ConversationId == conversation.ConversationId))
        {
            throw new InvalidOperationException(
                $"Conversation '{conversation.ConversationId}' already exists.");
        }

        return Copy(document.NarrativeFlow,
            conversations: [.. document.NarrativeFlow.Conversations, conversation]);
    }

    public NarrativeFlowState ReplaceConversation(
        NarrativeAuthoringDocument document,
        AuthoringConversation conversation)
    {
        RequireOwner(document, conversation.OwningQuestId, "Conversation");
        RequireConversation(document.NarrativeFlow, conversation.ConversationId);
        return Copy(document.NarrativeFlow,
            conversations: document.NarrativeFlow.Conversations.Select(value =>
                value.ConversationId == conversation.ConversationId ? conversation : value));
    }

    public NarrativeFlowState MoveConversation(
        NarrativeAuthoringDocument document,
        ConversationId conversationId,
        int newIndex)
    {
        var ordered = document.NarrativeFlow.Conversations.ToList();
        var conversation = ordered.FirstOrDefault(value => value.ConversationId == conversationId)
            ?? throw new KeyNotFoundException($"Conversation '{conversationId}' does not exist.");
        ordered.Remove(conversation);
        ordered.Insert(Math.Clamp(newIndex, 0, ordered.Count), conversation);
        var normalized = ordered.Select((value, index) =>
            WithConversation(value, order: index * 10)).ToArray();
        return Copy(document.NarrativeFlow, conversations: normalized);
    }

    public NarrativeFlowState RemoveConversation(
        NarrativeAuthoringDocument document,
        ConversationId conversationId)
    {
        RequireConversation(document.NarrativeFlow, conversationId);
        var retainedScenes = document.NarrativeFlow.SceneIntents.Select(scene =>
            scene.ConversationId == conversationId
                ? new NarrativeSceneIntent(
                    scene.SceneIntentId, scene.OwningQuestId, scene.Purpose, null,
                    scene.Placement, scene.StoryBeatIds, scene.ParticipantCastMemberIds,
                    scene.ParticipantRoleIds, scene.RequirementIds,
                    scene.AvailabilityPredicateIds, scene.OutcomeIds,
                    scene.RequiresCreationKitCompletion, scene.AuthorNote)
                : scene);
        return Copy(
            document.NarrativeFlow,
            conversations: document.NarrativeFlow.Conversations.Where(value => value.ConversationId != conversationId),
            menus: document.NarrativeFlow.DialogueMenus.Where(value => value.ConversationId != conversationId),
            predicates: document.NarrativeFlow.AvailabilityPredicates.Where(value => value.ConversationId != conversationId),
            effects: document.NarrativeFlow.DialogueEffects.Where(value => value.ConversationId != conversationId),
            actions: document.NarrativeFlow.ActionIntents.Where(value => value.ConversationId != conversationId),
            scenes: retainedScenes);
    }

    public NarrativeFlowState AddNodeMembership(
        NarrativeAuthoringDocument document,
        ConversationId conversationId,
        string nodeId,
        int? index = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeId);
        var node = document.FindNode(nodeId)
            ?? throw new KeyNotFoundException($"Dialogue node '{nodeId}' does not exist.");
        if (node.IsSourceBacked)
        {
            var decision = NarrativeFlowSourceOverlayPolicy.Evaluate(node);
            if (!decision.IsAllowed)
            {
                throw new InvalidOperationException(decision.Reason);
            }
        }

        RequireConversation(document.NarrativeFlow, conversationId);
        var conversations = document.NarrativeFlow.Conversations.Select(conversation =>
        {
            var ids = conversation.OrderedNodeIds.Where(value =>
                !string.Equals(value, nodeId, StringComparison.Ordinal)).ToList();
            if (conversation.ConversationId == conversationId)
            {
                ids.Insert(Math.Clamp(index ?? ids.Count, 0, ids.Count), nodeId);
            }
            return WithConversation(conversation, orderedNodeIds: ids);
        });
        return Copy(document.NarrativeFlow, conversations: conversations);
    }

    public NarrativeFlowState RemoveNodeMembership(
        NarrativeFlowState state,
        string nodeId) =>
        Copy(
            state,
            conversations: state.Conversations.Select(conversation =>
                WithConversation(conversation, orderedNodeIds:
                    conversation.OrderedNodeIds.Where(value => value != nodeId))),
            menus: state.DialogueMenus
                .Where(menu => menu.MenuNodeId != nodeId)
                .Select(menu => WithMenu(menu, choices: menu.Choices.Where(
                    choice => choice.ChoiceNodeId != nodeId))));

    public NarrativeFlowState AddMenu(
        NarrativeAuthoringDocument document,
        AuthoringDialogueMenu menu)
    {
        RequireOwner(document, menu.OwningQuestId, "Dialogue menu");
        RequireConversation(document.NarrativeFlow, menu.ConversationId);
        if (document.NarrativeFlow.DialogueMenus.Any(value =>
            value.MenuId == menu.MenuId))
        {
            throw new InvalidOperationException(
                $"Dialogue menu '{menu.MenuId}' already exists.");
        }

        RequireMenuNode(document, menu);
        return Copy(document.NarrativeFlow,
            menus: [.. document.NarrativeFlow.DialogueMenus, menu]);
    }

    public NarrativeFlowState ReplaceMenu(
        NarrativeAuthoringDocument document,
        AuthoringDialogueMenu menu)
    {
        RequireOwner(document, menu.OwningQuestId, "Dialogue menu");
        RequireConversation(document.NarrativeFlow, menu.ConversationId);
        RequireMenuNode(document, menu);
        if (!document.NarrativeFlow.DialogueMenus.Any(value =>
            value.MenuId == menu.MenuId))
        {
            throw new KeyNotFoundException(
                $"Dialogue menu '{menu.MenuId}' does not exist.");
        }

        return Copy(document.NarrativeFlow,
            menus: document.NarrativeFlow.DialogueMenus.Select(value =>
                value.MenuId == menu.MenuId ? menu : value));
    }

    public NarrativeFlowState RemoveMenu(
        NarrativeFlowState state,
        DialogueMenuId menuId) =>
        Copy(state, menus: state.DialogueMenus.Where(value =>
            value.MenuId != menuId));

    public NarrativeFlowState AddChoiceToMenu(
        NarrativeAuthoringDocument document,
        DialogueMenuId menuId,
        AuthoringDialogueMenuChoice choice,
        int? index = null)
    {
        var choiceNode = document.FindNode(choice.ChoiceNodeId)
            ?? throw new KeyNotFoundException(
                $"Dialogue choice node '{choice.ChoiceNodeId}' does not exist.");
        if (choiceNode.Kind != AuthoringNodeKind.PlayerChoice)
        {
            throw new InvalidOperationException(
                "Only player-choice nodes can belong to a dialogue menu.");
        }
        if (document.NarrativeFlow.DialogueMenus.Any(menu => menu.Choices.Any(
            value => value.ChoiceNodeId == choice.ChoiceNodeId)))
        {
            throw new InvalidOperationException(
                $"Dialogue choice '{choice.ChoiceNodeId}' already belongs to a menu.");
        }

        var menu = RequireMenu(document.NarrativeFlow, menuId);
        var choices = menu.Choices.ToList();
        choices.Insert(Math.Clamp(index ?? choices.Count, 0, choices.Count), choice);
        return Copy(document.NarrativeFlow,
            menus: document.NarrativeFlow.DialogueMenus.Select(value =>
                value.MenuId == menuId ? WithMenu(value, choices: choices) : value));
    }

    public NarrativeFlowState MoveMenuChoice(
        NarrativeFlowState state,
        DialogueMenuId menuId,
        string choiceNodeId,
        int newIndex)
    {
        var menu = RequireMenu(state, menuId);
        var choices = menu.Choices.ToList();
        var choice = choices.FirstOrDefault(value =>
            value.ChoiceNodeId == choiceNodeId)
            ?? throw new KeyNotFoundException(
                $"Dialogue choice '{choiceNodeId}' is not in menu '{menuId}'.");
        choices.Remove(choice);
        choices.Insert(Math.Clamp(newIndex, 0, choices.Count), choice);
        return Copy(state, menus: state.DialogueMenus.Select(value =>
            value.MenuId == menuId ? WithMenu(value, choices: choices) : value));
    }

    public NarrativeFlowState RemoveChoiceFromMenu(
        NarrativeFlowState state,
        DialogueMenuId menuId,
        string choiceNodeId)
    {
        RequireMenu(state, menuId);
        return Copy(state, menus: state.DialogueMenus.Select(value =>
            value.MenuId == menuId
                ? WithMenu(value, choices: value.Choices.Where(choice =>
                    choice.ChoiceNodeId != choiceNodeId))
                : value));
    }

    public NarrativeFlowState UpsertPredicate(
        NarrativeAuthoringDocument document,
        ConversationAvailabilityPredicate predicate)
    {
        RequireOwner(document, predicate.OwningQuestId, "Availability predicate");
        RequireConversation(document.NarrativeFlow, predicate.ConversationId);
        var predicates = Upsert(document.NarrativeFlow.AvailabilityPredicates,
            predicate, value => value.PredicateId == predicate.PredicateId);
        var conversations = document.NarrativeFlow.Conversations.Select(conversation =>
            conversation.ConversationId == predicate.ConversationId
                ? WithConversation(conversation,
                    availabilityPredicateIds: [.. conversation.AvailabilityPredicateIds, predicate.PredicateId])
                : conversation);
        return Copy(document.NarrativeFlow, conversations: conversations, predicates: predicates);
    }

    public NarrativeFlowState RemovePredicate(
        NarrativeFlowState state,
        AvailabilityPredicateId predicateId) =>
        Copy(state,
            conversations: state.Conversations.Select(conversation =>
                WithConversation(conversation,
                    availabilityPredicateIds: conversation.AvailabilityPredicateIds.Where(value => value != predicateId))),
            menus: state.DialogueMenus.Select(menu => WithMenu(menu,
                choices: menu.Choices.Select(choice => new AuthoringDialogueMenuChoice(
                    choice.ChoiceNodeId,
                    choice.ReofferPolicy,
                    choice.AvailabilityMatch,
                    choice.AvailabilityPredicateIds.Where(value => value != predicateId),
                    choice.ResetTriggerId,
                    choice.AuthorNote)))),
            predicates: state.AvailabilityPredicates.Where(value => value.PredicateId != predicateId));

    public NarrativeFlowState UpsertEffect(
        NarrativeAuthoringDocument document,
        DialogueEffect effect)
    {
        RequireOwner(document, effect.OwningQuestId, "Dialogue effect");
        RequireConversation(document.NarrativeFlow, effect.ConversationId);
        return Copy(document.NarrativeFlow, effects: Upsert(
            document.NarrativeFlow.DialogueEffects, effect,
            value => value.EffectId == effect.EffectId));
    }

    public NarrativeFlowState UpsertAction(
        NarrativeAuthoringDocument document,
        NarrativeActionIntent action)
    {
        RequireOwner(document, action.OwningQuestId, "Action intent");
        RequireConversation(document.NarrativeFlow, action.ConversationId);
        return Copy(document.NarrativeFlow, actions: Upsert(
            document.NarrativeFlow.ActionIntents, action,
            value => value.ActionIntentId == action.ActionIntentId));
    }

    public NarrativeFlowState UpsertScene(
        NarrativeAuthoringDocument document,
        NarrativeSceneIntent scene)
    {
        RequireOwner(document, scene.OwningQuestId, "Scene intent");
        if (scene.ConversationId is { } conversationId)
        {
            RequireConversation(document.NarrativeFlow, conversationId);
        }
        return Copy(document.NarrativeFlow, scenes: Upsert(
            document.NarrativeFlow.SceneIntents, scene,
            value => value.SceneIntentId == scene.SceneIntentId));
    }

    public NarrativeFlowState UpsertResetTrigger(
        NarrativeAuthoringDocument document,
        NarrativeResetTrigger trigger)
    {
        RequireOwner(document, trigger.OwningQuestId, "Reset trigger");
        return Copy(document.NarrativeFlow, resets: Upsert(
            document.NarrativeFlow.ResetTriggers, trigger,
            value => value.ResetTriggerId == trigger.ResetTriggerId));
    }

    private static AuthoringConversation WithConversation(
        AuthoringConversation value,
        IEnumerable<string>? orderedNodeIds = null,
        IEnumerable<AvailabilityPredicateId>? availabilityPredicateIds = null,
        int? order = null) => new(
            value.ConversationId, value.OwningQuestId, value.Title, value.Placement,
            value.Necessity, value.Occurrence,
            orderedNodeIds ?? value.OrderedNodeIds,
            value.RelatedStoryBeatIds, value.ParticipantCastMemberIds,
            value.ParticipantRoleIds, value.BindingRequirementIds,
            value.AvailabilityMatch,
            availabilityPredicateIds ?? value.AvailabilityPredicateIds,
            value.Satisfaction, value.OccurrenceStoryBeatId, value.ResetTriggerId,
            value.UnresolvedResetDescription, value.AuthorNote, order ?? value.Order);

    private static AuthoringDialogueMenu WithMenu(
        AuthoringDialogueMenu value,
        IEnumerable<AuthoringDialogueMenuChoice>? choices = null,
        int? order = null) => new(
            value.MenuId,
            value.OwningQuestId,
            value.ConversationId,
            choices ?? value.Choices,
            value.OrderBasis,
            value.AuthorNote,
            order ?? value.Order);

    private static NarrativeFlowState Copy(
        NarrativeFlowState state,
        IEnumerable<AuthoringConversation>? conversations = null,
        IEnumerable<ConversationAvailabilityPredicate>? predicates = null,
        IEnumerable<DialogueEffect>? effects = null,
        IEnumerable<NarrativeActionIntent>? actions = null,
        IEnumerable<NarrativeSceneIntent>? scenes = null,
        IEnumerable<NarrativeResetTrigger>? resets = null,
        IEnumerable<AuthoringDialogueMenu>? menus = null) => new(
            conversations ?? state.Conversations,
            predicates ?? state.AvailabilityPredicates,
            effects ?? state.DialogueEffects,
            actions ?? state.ActionIntents,
        scenes ?? state.SceneIntents,
            resets ?? state.ResetTriggers,
            menus ?? state.DialogueMenus);

    private static IEnumerable<T> Upsert<T>(
        IEnumerable<T> values,
        T replacement,
        Func<T, bool> match) => values.Any(match)
            ? values.Select(value => match(value) ? replacement : value)
            : [.. values, replacement];

    private static void RequireOwner(
        NarrativeAuthoringDocument document,
        AuthoringQuestId owner,
        string element)
    {
        if (owner != document.AuthoringQuestId)
        {
            throw new InvalidOperationException(
                $"{element} belongs to another authored quest.");
        }
    }

    private static void RequireConversation(
        NarrativeFlowState state,
        ConversationId conversationId)
    {
        if (!state.Conversations.Any(value => value.ConversationId == conversationId))
        {
            throw new KeyNotFoundException(
                $"Conversation '{conversationId}' does not exist.");
        }
    }

    private static AuthoringDialogueMenu RequireMenu(
        NarrativeFlowState state,
        DialogueMenuId menuId) =>
        state.DialogueMenus.FirstOrDefault(value => value.MenuId == menuId)
        ?? throw new KeyNotFoundException(
            $"Dialogue menu '{menuId}' does not exist.");

    private static void RequireMenuNode(
        NarrativeAuthoringDocument document,
        AuthoringDialogueMenu menu)
    {
        var node = document.FindNode(menu.MenuNodeId);
        if (node?.Kind != AuthoringNodeKind.DialogueMenu)
        {
            throw new InvalidOperationException(
                $"Dialogue menu '{menu.MenuId}' requires a matching menu node.");
        }
    }
}

public sealed record NarrativeFlowSourceOverlayDecision(bool IsAllowed, string Reason);

public static class NarrativeFlowSourceOverlayPolicy
{
    public static NarrativeFlowSourceOverlayDecision Evaluate(NarrativeAuthoringNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!node.IsSourceBacked)
        {
            return new(true, "Draft-owned node can be assigned to an authored conversation.");
        }

        return node.SourcePattern switch
        {
            AuthoringSourcePatternKind.Ordinary when !node.IsOrphanedSourceLink =>
                new(true, "Source ownership and attachment are explicit."),
            AuthoringSourcePatternKind.Shared =>
                new(false, "Shared source dialogue cannot be claimed by one authored conversation."),
            AuthoringSourcePatternKind.SceneOwned =>
                new(false, "Scene-owned source dialogue remains protected from manual conversation membership."),
            AuthoringSourcePatternKind.ExternalOrUnresolved =>
                new(false, "External or unresolved source dialogue has no safe authored attachment."),
            _ when node.IsOrphanedSourceLink =>
                new(false, "The source-backed overlay is detached or orphaned and must be repaired explicitly."),
            _ => new(false, "Source dialogue ownership is not proven."),
        };
    }
}
