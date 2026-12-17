namespace NarrativeWorkbench.Authoring;

public sealed class AuthoringValidationService
{
    private readonly IAuthoringConnectionPolicy _connectionPolicy;

    public AuthoringValidationService(
        IAuthoringConnectionPolicy? connectionPolicy = null)
    {
        _connectionPolicy =
            connectionPolicy ?? AuthoringGraphGrammar.Default;
    }

    public IReadOnlyList<AuthoringValidationIssue> Validate(
        NarrativeAuthoringDocument document,
        bool sourceFingerprintChanged = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        var issues = new List<AuthoringValidationIssue>();
        var nodeIds = document.Nodes
            .Select(node => node.AuthoringNodeId)
            .ToHashSet(StringComparer.Ordinal);

        AddDuplicateIssues(document, issues);
        foreach (var connection in document.Connections)
        {
            if (!nodeIds.Contains(connection.SourceNodeId)
                || !nodeIds.Contains(connection.TargetNodeId))
            {
                issues.Add(Error(
                    "CONNECTION_NODE_MISSING",
                    "Connection references a missing node.",
                    connection.AuthoringConnectionId,
                    "Delete or repair the invalid connection."));
                continue;
            }

            var result = _connectionPolicy.Validate(
                WithoutConnection(document, connection),
                connection.SourceNodeId,
                connection.SourcePinId,
                connection.TargetNodeId,
                connection.TargetPinId,
                connection.Kind);
            if (!result.IsValid)
            {
                issues.Add(Error(
                    result.Code,
                    result.Message,
                    connection.AuthoringConnectionId,
                    "Reconnect using compatible pins."));
            }
        }

        var outgoing = document.Connections
            .Where(connection =>
                IsNarrativeFlow(connection.Kind))
            .GroupBy(connection => connection.SourceNodeId)
            .ToDictionary(
                group => group.Key,
                group => group.ToArray(),
                StringComparer.Ordinal);
        foreach (var node in document.Nodes)
        {
            var isAuthored = !node.IsSourceBacked
                || node.ChangeState != AuthoringChangeState.Unchanged;
            if (node.Kind == AuthoringNodeKind.DialogueEntry
                && isAuthored
                && !outgoing.ContainsKey(node.AuthoringNodeId))
            {
                issues.Add(Error(
                    "ENTRY_NO_OUTGOING",
                    "Dialogue Entry has no outgoing connection.",
                    node.AuthoringNodeId,
                    "Connect its Start pin to a dialogue node."));
            }

            if (isAuthored
                && node.Kind != AuthoringNodeKind.Terminal
                && node.Kind != AuthoringNodeKind.Condition
                && !outgoing.ContainsKey(node.AuthoringNodeId))
            {
                issues.Add(Error(
                    "PATH_NO_CONTINUATION",
                    "This authored non-terminal node has no continuation.",
                    node.AuthoringNodeId,
                    "Connect an output pin or add a Terminal node."));
            }

            if (isAuthored
                && node.Kind == AuthoringNodeKind.NpcResponse
                && string.IsNullOrWhiteSpace(node.DialogueText))
            {
                issues.Add(Error(
                    "NPC_RESPONSE_BLANK",
                    "NPC Response dialogue text is blank.",
                    node.AuthoringNodeId,
                    "Enter the NPC response text."));
            }

            if (isAuthored
                && node.Kind == AuthoringNodeKind.PlayerChoice
                && string.IsNullOrWhiteSpace(node.DialogueText))
            {
                issues.Add(Error(
                    "PLAYER_CHOICE_BLANK",
                    "Player Choice text is blank.",
                    node.AuthoringNodeId,
                    "Enter the player-facing choice text."));
            }

            if (isAuthored
                && node.Kind == AuthoringNodeKind.Condition
                && node.Condition is null)
            {
                issues.Add(Error(
                    "CONDITION_DEFINITION_MISSING",
                    "Condition has no selected library definition.",
                    node.AuthoringNodeId,
                    "Select a supported condition definition."));
            }
            else if (isAuthored
                && node.Kind == AuthoringNodeKind.Condition
                && node.Condition?.Instance.DefinitionId.Value.StartsWith(
                    "legacy.",
                    StringComparison.Ordinal) == true
                && !AuthoringConditionPresetRegistry.IsComplete(
                    node.Condition))
            {
                issues.Add(Error(
                    "CONDITION_INCOMPLETE",
                    "Condition preset is incomplete.",
                    node.AuthoringNodeId,
                    "Complete every required condition field."));
            }
            else if (node.Kind == AuthoringNodeKind.Condition
                && node.Condition?.Instance.SupportLevel
                    == ConditionSupportLevel.PartiallyRecognized)
            {
                issues.Add(new AuthoringValidationIssue(
                    AuthoringDiagnosticSeverity.Warning,
                    "Imported condition is only partially recognized and "
                        + "remains read-only.",
                    node.AuthoringNodeId,
                    "CONDITION_PARTIAL"));
            }
            else if (node.Kind == AuthoringNodeKind.Condition
                && node.Condition?.Instance.SupportLevel
                    == ConditionSupportLevel.Unsupported)
            {
                issues.Add(new AuthoringValidationIssue(
                    AuthoringDiagnosticSeverity.Warning,
                    "Imported condition function is unsupported and remains "
                        + "read-only.",
                    node.AuthoringNodeId,
                    "CONDITION_UNSUPPORTED"));
            }

            if (node.IsOrphanedSourceLink)
            {
                issues.Add(new AuthoringValidationIssue(
                    AuthoringDiagnosticSeverity.Warning,
                    "The source-backed node no longer matches the current projection.",
                    node.AuthoringNodeId,
                    "SOURCE_LINK_ORPHANED",
                    "Locate the matching source or retain it for inspection only."));
            }

            if (node.Kind == AuthoringNodeKind.Condition
                && node.Condition?.HasFailBranch == true
                && !document.Connections.Any(connection =>
                    connection.SourceNodeId == node.AuthoringNodeId
                    && connection.SourcePinId == "fail"))
            {
                issues.Add(new AuthoringValidationIssue(
                    AuthoringDiagnosticSeverity.Warning,
                    "The explicitly enabled Condition Fail output is unused.",
                    node.AuthoringNodeId,
                    "CONDITION_FAIL_UNUSED",
                    "Connect the Fail output or disable the fail branch."));
            }
        }

        AddConditionGroupIssues(document, issues);
        AddAliasFoundationIssues(document, issues);
        AddQuestIntentIssues(document, issues);
        AddNarrativeFlowIssues(document, issues);
        AddReachabilityIssues(document, issues);
        var entryCount = document.Nodes.Count(node =>
            node.Kind == AuthoringNodeKind.DialogueEntry);
        if (entryCount > 1)
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.Warning,
                $"The draft contains {entryCount} dialogue entries.",
                code: "MULTIPLE_ENTRIES",
                fixHint: "Confirm that every entry point is intentional."));
        }

        foreach (var connection in document.Connections)
        {
            var source = document.FindNode(connection.SourceNodeId);
            var target = document.FindNode(connection.TargetNodeId);
            if (source?.Kind == AuthoringNodeKind.PlayerChoice
                && target?.Kind == AuthoringNodeKind.Terminal)
            {
                issues.Add(new AuthoringValidationIssue(
                    AuthoringDiagnosticSeverity.Warning,
                    "Player Choice leads directly to Terminal without an NPC response.",
                    source.AuthoringNodeId,
                    "CHOICE_DIRECT_TERMINAL",
                    "Add an NPC Response if the path should include a reply."));
            }
        }

        if (sourceFingerprintChanged)
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.Warning,
                "The draft source fingerprint differs from the current plugin.",
                code: "SOURCE_FINGERPRINT_CHANGED",
                fixHint: "Review source links before relying on this draft."));
        }

        var unchanged = document.Nodes.Count(node =>
            node.IsSourceBacked
            && node.ChangeState == AuthoringChangeState.Unchanged);
        if (unchanged > 0)
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.Information,
                $"{unchanged} imported source-backed nodes remain unchanged.",
                code: "SOURCE_NODES_UNCHANGED"));
        }

        issues.Add(new AuthoringValidationIssue(
            AuthoringDiagnosticSeverity.Information,
            "Quest Alias plans are draft-only. No engine alias record or "
                + "numeric Alias ID has been allocated.",
            code: "ALIAS_EXPORT_UNAVAILABLE"));
        var ordered = issues
            .OrderByDescending(issue => issue.Severity)
            .ThenBy(issue => issue.Code, StringComparer.Ordinal)
            .ThenBy(issue => issue.ElementId, StringComparer.Ordinal)
            .ToArray();
        document.SetValidationIssues(ordered);
        return ordered;
    }

    private static void AddNarrativeFlowIssues(
        NarrativeAuthoringDocument document,
        ICollection<AuthoringValidationIssue> issues)
    {
        var flow = document.NarrativeFlow;
        AddFlowDuplicateIssues(flow, issues);
        var conversations = flow.Conversations
            .GroupBy(value => value.ConversationId)
            .ToDictionary(group => group.Key, group => group.First());
        var nodeIds = document.Nodes.Select(value => value.AuthoringNodeId)
            .ToHashSet(StringComparer.Ordinal);
        var beatIds = document.StoryBeats.Select(value => value.StoryBeatId).ToHashSet();
        var objectiveIds = document.ObjectiveIntents.Select(value => value.ObjectiveId).ToHashSet();
        var outcomeIds = document.OutcomePlaceholders.Select(value => value.OutcomeId).ToHashSet();
        var requirementIds = document.NarrativeRequirements.Select(value => value.RequirementId).ToHashSet();
        var predicateIds = flow.AvailabilityPredicates.Select(value => value.PredicateId).ToHashSet();
        var resetIds = flow.ResetTriggers.Select(value => value.ResetTriggerId).ToHashSet();
        var castIds = document.CastMembers.Select(value => value.CastMemberId).ToHashSet();
        var roleIds = document.Roles.Select(value => value.RoleId).ToHashSet();
        var bindingIds = document.BindingRequirements.Select(value => value.BindingRequirementId).ToHashSet();
        var memberships = new Dictionary<string, ConversationId>(StringComparer.Ordinal);

        foreach (var conversation in flow.Conversations)
        {
            var elementId = conversation.ConversationId.Value;
            if (conversation.OwningQuestId != document.AuthoringQuestId)
            {
                issues.Add(Error("CONVERSATION_CROSS_QUEST", "Conversation belongs to another quest.", elementId, "Move it to the owning quest or remove it."));
            }
            foreach (var beatId in conversation.RelatedStoryBeatIds.Where(id => !beatIds.Contains(id)))
                issues.Add(Error("CONVERSATION_BEAT_MISSING", "Conversation references a missing Story Beat.", elementId, "Restore or remove the Story Beat reference."));
            foreach (var castId in conversation.ParticipantCastMemberIds.Where(id => !castIds.Contains(id)))
                issues.Add(Error("CONVERSATION_CAST_MISSING", "Conversation references a missing cast member.", elementId, "Restore or replace the participant."));
            foreach (var roleId in conversation.ParticipantRoleIds.Where(id => !roleIds.Contains(id)))
                issues.Add(Error("CONVERSATION_ROLE_MISSING", "Conversation references a missing narrative role.", elementId, "Restore or replace the participant role."));
            foreach (var bindingId in conversation.BindingRequirementIds.Where(id => !bindingIds.Contains(id)))
                issues.Add(Error("CONVERSATION_BINDING_MISSING", "Conversation references a missing binding requirement.", elementId, "Restore or remove the binding requirement."));
            foreach (var nodeId in conversation.OrderedNodeIds)
            {
                if (!nodeIds.Contains(nodeId))
                {
                    issues.Add(Error("CONVERSATION_NODE_MISSING", $"Conversation references missing dialogue node '{nodeId}'.", elementId, "Restore the node or remove its membership."));
                }
                else if (!memberships.TryAdd(nodeId, conversation.ConversationId))
                {
                    issues.Add(Error("CONVERSATION_NODE_MULTIPLE_MEMBERSHIP", $"Dialogue node '{nodeId}' belongs to multiple conversations.", nodeId, "Keep one authored conversation membership."));
                }
            }
            foreach (var predicateId in conversation.AvailabilityPredicateIds.Where(id => !predicateIds.Contains(id)))
            {
                issues.Add(Error("AVAILABILITY_PREDICATE_MISSING", $"Conversation references missing availability predicate '{predicateId}'.", elementId, "Restore or remove the predicate reference."));
            }
            ValidatePlacement(conversation.Placement, beatIds, elementId, issues);
            if (conversation.Occurrence == DialogueOccurrence.OncePerBeat
                && (conversation.OccurrenceStoryBeatId is null || !beatIds.Contains(conversation.OccurrenceStoryBeatId)))
            {
                issues.Add(Error("OCCURRENCE_BEAT_MISSING", "Once-per-beat dialogue requires an existing Story Beat.", elementId, "Select the Story Beat that resets occurrence."));
            }
            if (conversation.Occurrence == DialogueOccurrence.RepeatableAfterNarrativeReset
                && conversation.ResetTriggerId is null
                && string.IsNullOrWhiteSpace(conversation.UnresolvedResetDescription))
            {
                issues.Add(Error("RESET_TRIGGER_MISSING", "Repeatable-after-reset dialogue requires a reset trigger or unresolved trigger description.", elementId, "Select or describe the narrative reset trigger."));
            }
            if (conversation.ResetTriggerId is { } resetId && !resetIds.Contains(resetId))
            {
                issues.Add(Error("RESET_TRIGGER_REFERENCE_MISSING", "Conversation references a missing reset trigger.", elementId, "Restore or replace the reset trigger."));
            }
            if (conversation.Placement.Kind == DialoguePlacementKind.PersistentAmbient
                && conversation.Occurrence == DialogueOccurrence.Once)
            {
                issues.Add(new AuthoringValidationIssue(AuthoringDiagnosticSeverity.PlanningWarning,
                    "Persistent ambient dialogue is configured to occur once.", elementId,
                    "PERSISTENT_DIALOGUE_ONCE", "Confirm this unusual authoring intent."));
            }
            if (conversation.Necessity is DialogueNecessity.Required or DialogueNecessity.Gate or DialogueNecessity.Alternative
                && conversation.Satisfaction.Count == 0)
            {
                issues.Add(Error("CONVERSATION_SATISFACTION_MISSING",
                    $"{conversation.Necessity} dialogue has no explicit satisfaction declaration.",
                    elementId, "Choose a completion node, choice, effect, or narrative requirement."));
            }
            if (conversation.Necessity == DialogueNecessity.Gate
                && !flow.DialogueEffects.Any(effect => effect.ConversationId == conversation.ConversationId
                    && effect.Kind == DialogueEffectKind.MakeConversationAvailable))
            {
                issues.Add(Error("GATE_TARGET_MISSING", "Gate dialogue does not expose a later conversation.", elementId, "Add a declarative conversation-availability effect."));
            }
            foreach (var satisfaction in conversation.Satisfaction)
            {
                var exists = satisfaction.Kind switch
                {
                    ConversationSatisfactionKind.CompletionNodeReached =>
                        conversation.OrderedNodeIds.Contains(satisfaction.TargetAuthoringId, StringComparer.Ordinal),
                    ConversationSatisfactionKind.DialogueChoiceSelected =>
                        conversation.OrderedNodeIds.Contains(satisfaction.TargetAuthoringId, StringComparer.Ordinal)
                        && document.FindNode(satisfaction.TargetAuthoringId)?.Kind == AuthoringNodeKind.PlayerChoice,
                    ConversationSatisfactionKind.DialogueEffectExecuted => flow.DialogueEffects.Any(effect =>
                        effect.EffectId.Value == satisfaction.TargetAuthoringId
                        && effect.ConversationId == conversation.ConversationId),
                    ConversationSatisfactionKind.NarrativeRequirementSatisfied => requirementIds.Any(id => id.Value == satisfaction.TargetAuthoringId),
                    _ => false,
                };
                if (!exists)
                {
                    issues.Add(Error("CONVERSATION_SATISFACTION_TARGET_MISSING", "Conversation satisfaction references a missing authored element.", elementId, "Restore or replace the satisfaction target."));
                }
            }
        }

        var menuChoiceMembership = new Dictionary<string, DialogueMenuId>(
            StringComparer.Ordinal);
        foreach (var menu in flow.DialogueMenus)
        {
            var menuId = menu.MenuId.Value;
            if (menu.OwningQuestId != document.AuthoringQuestId
                || !conversations.ContainsKey(menu.ConversationId))
            {
                issues.Add(Error("DIALOGUE_MENU_OWNERSHIP_INVALID",
                    "Dialogue menu has invalid quest or conversation ownership.",
                    menuId, "Attach the menu to a conversation owned by this quest."));
                continue;
            }
            var conversation = conversations[menu.ConversationId];
            if (document.FindNode(menu.MenuNodeId)?.Kind
                != AuthoringNodeKind.DialogueMenu)
            {
                issues.Add(Error("DIALOGUE_MENU_NODE_INVALID",
                    "Dialogue menu has no matching menu node.", menuId,
                    "Restore the menu node or remove the menu definition."));
            }
            else if (!conversation.OrderedNodeIds.Contains(menu.MenuNodeId,
                         StringComparer.Ordinal))
            {
                issues.Add(Error("DIALOGUE_MENU_NOT_IN_CONVERSATION",
                    "Dialogue menu node is not indexed by its conversation.",
                    menuId, "Add the menu node to its owning conversation."));
            }
            if (menu.Choices.Count == 0)
            {
                issues.Add(new AuthoringValidationIssue(
                    AuthoringDiagnosticSeverity.PlanningWarning,
                    "Dialogue menu has no player choices.", menuId,
                    "DIALOGUE_MENU_EMPTY",
                    "Add at least one choice or use a linear conversation."));
            }
            if (menu.OrderBasis == DialogueMenuOrderBasis.ImportedUnproven)
            {
                issues.Add(new AuthoringValidationIssue(
                    AuthoringDiagnosticSeverity.PlanningWarning,
                    "Dialogue menu membership is known, but source order is not proven.",
                    menuId, "DIALOGUE_MENU_ORDER_UNPROVEN",
                    "Review and establish an author-defined order before export planning."));
            }

            var localChoices = new HashSet<string>(StringComparer.Ordinal);
            foreach (var choice in menu.Choices)
            {
                if (!localChoices.Add(choice.ChoiceNodeId)
                    || !menuChoiceMembership.TryAdd(choice.ChoiceNodeId,
                        menu.MenuId))
                {
                    issues.Add(Error("DIALOGUE_MENU_CHOICE_DUPLICATE",
                        "A player choice belongs to more than one menu position.",
                        choice.ChoiceNodeId,
                        "Keep one menu membership for each player-choice node."));
                    continue;
                }
                if (document.FindNode(choice.ChoiceNodeId)?.Kind
                    != AuthoringNodeKind.PlayerChoice)
                {
                    issues.Add(Error("DIALOGUE_MENU_CHOICE_INVALID",
                        "Dialogue menu references a missing or non-choice node.",
                        choice.ChoiceNodeId,
                        "Restore the player-choice node or remove this menu row."));
                    continue;
                }
                if (!conversation.OrderedNodeIds.Contains(choice.ChoiceNodeId,
                        StringComparer.Ordinal))
                {
                    issues.Add(Error("DIALOGUE_MENU_CHOICE_NOT_IN_CONVERSATION",
                        "Menu choice is not indexed by the owning conversation.",
                        choice.ChoiceNodeId,
                        "Attach the choice to the same conversation."));
                }
                foreach (var predicateId in choice.AvailabilityPredicateIds)
                {
                    var predicate = flow.AvailabilityPredicates.FirstOrDefault(
                        value => value.PredicateId == predicateId);
                    if (predicate?.ConversationId != menu.ConversationId)
                    {
                        issues.Add(Error("DIALOGUE_MENU_PREDICATE_INVALID",
                            "Choice availability references a predicate outside its conversation.",
                            choice.ChoiceNodeId,
                            "Use an availability predicate owned by this conversation."));
                    }
                }
                if (choice.ReofferPolicy
                        == DialogueChoiceReofferPolicy.ReofferAfterReset
                    && (choice.ResetTriggerId is null
                        || !resetIds.Contains(choice.ResetTriggerId)))
                {
                    issues.Add(Error("DIALOGUE_MENU_RESET_MISSING",
                        "Choice reoffer policy requires an existing reset trigger.",
                        choice.ChoiceNodeId,
                        "Select or create a narrative reset trigger."));
                }
                if (choice.ReofferPolicy
                    == DialogueChoiceReofferPolicy.Unspecified)
                {
                    issues.Add(new AuthoringValidationIssue(
                        AuthoringDiagnosticSeverity.PlanningWarning,
                        "Player choice reoffer behavior is undecided.",
                        choice.ChoiceNodeId,
                        "DIALOGUE_CHOICE_REOFFER_UNSPECIFIED",
                        "Choose whether the option remains, hides, disables, or resets."));
                }
                var outgoing = document.Connections.Where(connection =>
                    connection.SourceNodeId == choice.ChoiceNodeId
                    && connection.Kind != ConditionConnectionKind.Gate)
                    .ToArray();
                if (outgoing.Length == 0)
                {
                    issues.Add(new AuthoringValidationIssue(
                        AuthoringDiagnosticSeverity.PlanningWarning,
                        "Player choice has no outgoing response or destination.",
                        choice.ChoiceNodeId,
                        "DIALOGUE_CHOICE_PATH_MISSING",
                        "Connect the choice to a response, menu, or ending."));
                }
                else if (outgoing.Length > 1
                    && outgoing.All(connection => connection.Kind
                        != ConditionConnectionKind.Gate))
                {
                    issues.Add(new AuthoringValidationIssue(
                        AuthoringDiagnosticSeverity.PlanningWarning,
                        "Player choice has multiple outgoing paths whose exclusivity is not proven.",
                        choice.ChoiceNodeId,
                        "DIALOGUE_CHOICE_PATH_AMBIGUOUS"));
                }
            }
        }

        foreach (var predicate in flow.AvailabilityPredicates)
        {
            var elementId = predicate.PredicateId.Value;
            if (predicate.OwningQuestId != document.AuthoringQuestId)
                issues.Add(Error("AVAILABILITY_CROSS_QUEST", "Availability predicate belongs to another quest.", elementId, "Use a predicate owned by this quest."));
            if (!conversations.ContainsKey(predicate.ConversationId))
                issues.Add(Error("AVAILABILITY_CONVERSATION_MISSING", "Availability predicate references a missing conversation.", elementId, "Restore or replace the conversation."));
            else if (!conversations[predicate.ConversationId].AvailabilityPredicateIds.Contains(predicate.PredicateId))
                issues.Add(Error("AVAILABILITY_NOT_INDEXED", "Availability predicate is not indexed by its owning conversation.", elementId, "Add it to the conversation availability group or remove it."));
            ValidatePredicateTarget(predicate, document, beatIds, objectiveIds, outcomeIds, requirementIds, nodeIds, conversations.Keys.ToHashSet(), issues);
        }

        foreach (var effect in flow.DialogueEffects)
        {
            var elementId = effect.EffectId.Value;
            if (effect.OwningQuestId != document.AuthoringQuestId || !conversations.ContainsKey(effect.ConversationId))
                issues.Add(Error("DIALOGUE_EFFECT_OWNERSHIP_INVALID", "Dialogue effect has invalid quest or conversation ownership.", elementId, "Attach it to a conversation owned by this quest."));
            if (effect.SourceNodeId is { } source && !nodeIds.Contains(source))
                issues.Add(Error("DIALOGUE_EFFECT_NODE_MISSING", "Dialogue effect references a missing source node.", elementId, "Restore or replace the source node."));
            if (!EffectTargetExists(effect.Target, beatIds, objectiveIds, outcomeIds, requirementIds, conversations.Keys.ToHashSet()))
                issues.Add(Error("DIALOGUE_EFFECT_TARGET_MISSING", "Dialogue effect references a missing typed target.", elementId, "Restore or replace the target."));
        }

        foreach (var action in flow.ActionIntents)
        {
            if (action.OwningQuestId != document.AuthoringQuestId || !conversations.ContainsKey(action.ConversationId))
                issues.Add(Error("ACTION_INTENT_OWNERSHIP_INVALID", "Action intent has invalid quest or conversation ownership.", action.ActionIntentId.Value, "Attach it to a conversation owned by this quest."));
            if (action.SourceNodeId is { } source && !nodeIds.Contains(source))
                issues.Add(Error("ACTION_INTENT_NODE_MISSING", "Action intent references a missing source node.", action.ActionIntentId.Value, "Restore or replace the source node."));
        }

        foreach (var scene in flow.SceneIntents)
        {
            if (scene.OwningQuestId != document.AuthoringQuestId
                || scene.ConversationId is { } conversationId && !conversations.ContainsKey(conversationId))
                issues.Add(Error("SCENE_INTENT_OWNERSHIP_INVALID", "Scene intent has invalid quest or conversation ownership.", scene.SceneIntentId.Value, "Attach it to this quest and an existing conversation."));
            if (scene.Placement is { } placement)
                ValidatePlacement(placement, beatIds, scene.SceneIntentId.Value, issues);
            foreach (var beatId in scene.StoryBeatIds.Where(id => !beatIds.Contains(id)))
                issues.Add(Error("SCENE_BEAT_MISSING", "Scene intent references a missing Story Beat.", scene.SceneIntentId.Value, "Restore or remove the Story Beat reference."));
            foreach (var castId in scene.ParticipantCastMemberIds.Where(id => !castIds.Contains(id)))
                issues.Add(Error("SCENE_CAST_MISSING", "Scene intent references a missing cast member.", scene.SceneIntentId.Value, "Restore or replace the participant."));
            foreach (var roleId in scene.ParticipantRoleIds.Where(id => !roleIds.Contains(id)))
                issues.Add(Error("SCENE_ROLE_MISSING", "Scene intent references a missing role.", scene.SceneIntentId.Value, "Restore or replace the participant role."));
            foreach (var requirementId in scene.RequirementIds.Where(id => !requirementIds.Contains(id)))
                issues.Add(Error("SCENE_REQUIREMENT_MISSING", "Scene intent references a missing requirement.", scene.SceneIntentId.Value, "Restore or remove the requirement reference."));
            foreach (var predicateId in scene.AvailabilityPredicateIds.Where(id => !predicateIds.Contains(id)))
                issues.Add(Error("SCENE_AVAILABILITY_MISSING", "Scene intent references a missing availability predicate.", scene.SceneIntentId.Value, "Restore or remove the predicate reference."));
            foreach (var outcomeId in scene.OutcomeIds.Where(id => !outcomeIds.Contains(id)))
                issues.Add(Error("SCENE_OUTCOME_MISSING", "Scene intent references a missing outcome placeholder.", scene.SceneIntentId.Value, "Restore or remove the outcome reference."));
            if (scene.RequiresCreationKitCompletion)
                issues.Add(new AuthoringValidationIssue(AuthoringDiagnosticSeverity.Information,
                    "Scene setup must be completed in Creation Kit.", scene.SceneIntentId.Value,
                    "SCENE_CK_COMPLETION_REQUIRED"));
        }
    }

    private static void AddFlowDuplicateIssues(
        NarrativeFlowState flow,
        ICollection<AuthoringValidationIssue> issues)
    {
        AddDuplicates(flow.Conversations, value => value.ConversationId.Value, "CONVERSATION_ID_DUPLICATE", issues);
        AddDuplicates(flow.AvailabilityPredicates, value => value.PredicateId.Value, "AVAILABILITY_ID_DUPLICATE", issues);
        AddDuplicates(flow.DialogueEffects, value => value.EffectId.Value, "DIALOGUE_EFFECT_ID_DUPLICATE", issues);
        AddDuplicates(flow.ActionIntents, value => value.ActionIntentId.Value, "ACTION_INTENT_ID_DUPLICATE", issues);
        AddDuplicates(flow.SceneIntents, value => value.SceneIntentId.Value, "SCENE_INTENT_ID_DUPLICATE", issues);
        AddDuplicates(flow.ResetTriggers, value => value.ResetTriggerId.Value, "RESET_TRIGGER_ID_DUPLICATE", issues);
        AddDuplicates(flow.DialogueMenus, value => value.MenuId.Value, "DIALOGUE_MENU_ID_DUPLICATE", issues);
    }

    private static void AddDuplicates<T>(IEnumerable<T> values, Func<T, string> key,
        string code, ICollection<AuthoringValidationIssue> issues)
    {
        foreach (var duplicate in values.GroupBy(key, StringComparer.Ordinal).Where(group => group.Count() > 1))
            issues.Add(Error(code, $"Duplicate narrative-flow identity '{duplicate.Key}'.", duplicate.Key,
                "Assign every authored element a unique stable identity."));
    }

    private static void ValidatePlacement(DialoguePlacement placement, HashSet<StoryBeatId> beatIds,
        string elementId, ICollection<AuthoringValidationIssue> issues)
    {
        var needsBeat = placement.Kind is DialoguePlacementKind.BeforeBeat
            or DialoguePlacementKind.DuringBeat or DialoguePlacementKind.AfterBeat;
        if (needsBeat && (placement.StoryBeatId is null || !beatIds.Contains(placement.StoryBeatId)))
            issues.Add(Error("PLACEMENT_BEAT_MISSING", "Dialogue placement requires an existing Story Beat.", elementId, "Select a valid Story Beat."));
    }

    private static void ValidatePredicateTarget(ConversationAvailabilityPredicate predicate,
        NarrativeAuthoringDocument document, HashSet<StoryBeatId> beats, HashSet<ObjectiveIntentId> objectives,
        HashSet<OutcomePlaceholderId> outcomes, HashSet<NarrativeRequirementId> requirements,
        HashSet<string> nodes, HashSet<ConversationId> conversations,
        ICollection<AuthoringValidationIssue> issues)
    {
        var id = predicate.TargetAuthoringId;
        var valid = predicate.Kind switch
        {
            AvailabilityPredicateKind.NarrativeRequirement => requirements.Any(value => value.Value == id),
            AvailabilityPredicateKind.StoryBeatState => predicate.StoryBeatState is not null && beats.Any(value => value.Value == id),
            AvailabilityPredicateKind.ObjectiveState => predicate.ObjectiveState is not null && objectives.Any(value => value.Value == id),
            AvailabilityPredicateKind.OutcomeState => predicate.OutcomeState is not null && outcomes.Any(value => value.Value == id),
            AvailabilityPredicateKind.CastMemberPresent => document.CastMembers.Any(value => value.CastMemberId.Value == id),
            AvailabilityPredicateKind.RolePresent => document.Roles.Any(value => value.RoleId.Value == id),
            AvailabilityPredicateKind.PriorConversationSatisfied => conversations.Any(value => value.Value == id),
            AvailabilityPredicateKind.DialogueChoiceSelected or AvailabilityPredicateKind.AuthoredConditionNode => id is not null && nodes.Contains(id),
            AvailabilityPredicateKind.AdapterCapability => !string.IsNullOrWhiteSpace(predicate.AdapterId) && !string.IsNullOrWhiteSpace(predicate.AdapterCapability),
            AvailabilityPredicateKind.ImportedSourceEvidence => !string.IsNullOrWhiteSpace(predicate.SourceEvidenceIdentity),
            AvailabilityPredicateKind.UnresolvedIntent => !string.IsNullOrWhiteSpace(predicate.Description),
            _ => false,
        };
        if (!valid)
            issues.Add(Error("AVAILABILITY_TARGET_INVALID", "Availability predicate is incomplete or references a missing typed target.", predicate.PredicateId.Value, "Complete or replace the predicate target."));
    }

    private static bool EffectTargetExists(DialogueEffectTarget target,
        HashSet<StoryBeatId> beats, HashSet<ObjectiveIntentId> objectives,
        HashSet<OutcomePlaceholderId> outcomes, HashSet<NarrativeRequirementId> requirements,
        HashSet<ConversationId> conversations) => target.Kind switch
        {
            DialogueEffectTargetKind.StoryBeat => beats.Any(value => value.Value == target.AuthoringId),
            DialogueEffectTargetKind.Objective => objectives.Any(value => value.Value == target.AuthoringId),
            DialogueEffectTargetKind.Outcome => outcomes.Any(value => value.Value == target.AuthoringId),
            DialogueEffectTargetKind.NarrativeRequirement => requirements.Any(value => value.Value == target.AuthoringId),
            DialogueEffectTargetKind.Conversation => conversations.Any(value => value.Value == target.AuthoringId),
            _ => false,
        };

    private static void AddQuestIntentIssues(
        NarrativeAuthoringDocument document,
        ICollection<AuthoringValidationIssue> issues)
    {
        if (document.Origin != AuthoringQuestOrigin.NewQuest) return;
        if (string.IsNullOrWhiteSpace(document.QuestIntent.Premise))
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.PlanningWarning,
                "Quest premise has not been described.",
                code: "QUEST_PREMISE_MISSING",
                fixHint: "Summarize what begins the quest's narrative situation."));
        }
        if (document.StoryBeats.Count == 0)
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.PlanningWarning,
                "The quest has no story beats.",
                code: "STORY_BEATS_MISSING",
                fixHint: "Add the known narrative events without assigning Skyrim stages."));
        }
        foreach (var beat in document.StoryBeats)
        {
            if (beat.ProgressState == NarrativeProgressState.Terminal
                && document.StoryBeatRelationships.Any(value => value.SourceId == beat.StoryBeatId
                    && value.Kind != StoryBeatRelationshipKind.AlternativeTo))
            {
                issues.Add(Error("TERMINAL_BEAT_HAS_OUTGOING",
                    "Terminal story beat has outgoing progression.", beat.StoryBeatId.Value,
                    "Remove the progression or change the beat's planning state."));
            }
        }
        foreach (var objective in document.ObjectiveIntents.Where(value => value.StoryBeatIds.Count == 0))
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.PlanningWarning,
                "Objective is not associated with a story beat.", objective.ObjectiveId.Value,
                "OBJECTIVE_BEAT_MISSING", "Associate the objective with at least one story beat."));
        }
        foreach (var outcome in document.OutcomePlaceholders.Where(value => value.Direction == OutcomeDirection.Unspecified))
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.PlanningWarning,
                "Possible outcome direction is unspecified.", outcome.OutcomeId.Value,
                "OUTCOME_DIRECTION_UNSPECIFIED", "Classify the intended narrative direction."));
        }
        issues.Add(new AuthoringValidationIssue(
            AuthoringDiagnosticSeverity.Information,
            "Story beats, objectives, journal intents, requirements, and outcomes are authoring-only; no Skyrim records or stage indices exist.",
            code: "QUEST_INTENT_EXPORT_UNAVAILABLE"));
    }

    private static void AddAliasFoundationIssues(
        NarrativeAuthoringDocument document,
        ICollection<AuthoringValidationIssue> issues)
    {
        var castById = document.CastMembers
            .GroupBy(value => value.CastMemberId)
            .ToDictionary(group => group.Key, group => group.First());
        var rolesById = document.Roles
            .GroupBy(value => value.RoleId)
            .ToDictionary(group => group.Key, group => group.First());
        var aliasesById = document.BindingSlots
            .GroupBy(value => value.AliasId)
            .ToDictionary(group => group.Key, group => group.First());

        foreach (var duplicateId in document.BindingSlots
            .GroupBy(value => value.AliasId)
            .Where(group => group.Count() > 1))
        {
            foreach (var alias in duplicateId)
            {
                issues.Add(Error(
                    "ALIAS_ID_DUPLICATE",
                    $"Quest Alias ID '{alias.AliasId}' is duplicated.",
                    alias.AliasId.Value,
                    "Assign each Quest Alias a unique authoring ID."));
            }
        }

        foreach (var duplicateName in document.BindingSlots
            .GroupBy(
                value => value.AliasName,
                StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1))
        {
            foreach (var alias in duplicateName)
            {
                issues.Add(Error(
                    "ALIAS_NAME_DUPLICATE",
                    $"Quest Alias name '{alias.AliasName}' is duplicated.",
                    alias.AliasId.Value,
                    "Use a unique author-facing alias name."));
            }
        }

        foreach (var castMember in document.CastMembers)
        {
            if (castMember.OwningQuestId != document.AuthoringQuestId)
            {
                issues.Add(Error(
                    "CAST_CROSS_QUEST",
                    "Cast member belongs to a different authoring quest.",
                    castMember.CastMemberId.Value,
                    "Use a cast member owned by this quest."));
            }

            if (castMember.ActorIdentity is { IsDeleted: true })
            {
                issues.Add(Error(
                    "CAST_IDENTITY_DELETED",
                    "Cast member references a deleted source identity.",
                    castMember.CastMemberId.Value,
                    "Choose a live actor identity."));
            }
            else if (castMember.ActorIdentity is { IsResolved: false })
            {
                issues.Add(new AuthoringValidationIssue(
                    AuthoringDiagnosticSeverity.Warning,
                    "Cast member actor identity is unresolved.",
                    castMember.CastMemberId.Value,
                    "CAST_IDENTITY_UNRESOLVED",
                    "Resolve the actor identity before export planning."));
            }

            foreach (var roleId in castMember.RoleIds.Where(
                roleId => !rolesById.ContainsKey(roleId)))
            {
                issues.Add(Error(
                    "CAST_ROLE_MISSING",
                    $"Cast member references missing role '{roleId}'.",
                    castMember.CastMemberId.Value,
                    "Remove the role reference or restore the role."));
            }
        }

        foreach (var role in document.Roles)
        {
            if (role.OwningQuestId != document.AuthoringQuestId)
            {
                issues.Add(Error(
                    "ROLE_CROSS_QUEST",
                    "Narrative role belongs to a different authoring quest.",
                    role.RoleId.Value,
                    "Use a role owned by this quest."));
            }

            if (!castById.ContainsKey(role.CastMemberId))
            {
                issues.Add(Error(
                    "ROLE_CAST_MISSING",
                    "Narrative role references a missing cast member.",
                    role.RoleId.Value,
                    "Assign the role to an existing cast member."));
            }
            else if (!castById[role.CastMemberId].RoleIds.Contains(role.RoleId))
            {
                issues.Add(Error(
                    "ROLE_CAST_LINK_MISSING",
                    "Narrative role is not indexed by its owning cast member.",
                    role.RoleId.Value,
                    "Restore the role on the cast member or remove the role."));
            }
        }

        foreach (var alias in document.BindingSlots)
        {
            ValidateAlias(
                document,
                alias,
                castById,
                rolesById,
                issues);
        }

        foreach (var node in document.Nodes.Where(node =>
            node.Kind is AuthoringNodeKind.NpcResponse
                or AuthoringNodeKind.PlayerChoice))
        {
            if (node.SpeakerAliasReference is null)
            {
                if (!node.IsSourceBacked
                    && document.Origin == AuthoringQuestOrigin.NewQuest)
                {
                    issues.Add(Error(
                        "DIALOGUE_SPEAKER_ALIAS_MISSING",
                        "Draft dialogue has no Quest Alias speaker.",
                        node.AuthoringNodeId,
                        "Assign an actor-compatible Quest Alias."));
                }

                continue;
            }

            var resolved = ResolveAlias(
                document,
                aliasesById,
                node.SpeakerAliasReference,
                node.AuthoringNodeId,
                "dialogue speaker",
                issues);
            if (resolved is not null && !resolved.IsActorCompatible)
            {
                issues.Add(Error(
                    "DIALOGUE_SPEAKER_ALIAS_INCOMPATIBLE",
                    "Dialogue speaker Quest Alias is not actor-compatible.",
                    node.AuthoringNodeId,
                    "Choose an Actor Quest Alias."));
            }
        }

        foreach (var node in document.Nodes.Where(node =>
            node.Condition is not null))
        {
            foreach (var parameter in node.Condition!.Instance
                .ParameterValues.Values.Where(parameter =>
                    parameter.Kind == ConditionParameterKind.QuestAlias
                    && parameter.AliasReference is not null))
            {
                ResolveAlias(
                    document,
                    aliasesById,
                    parameter.AliasReference!,
                    node.AuthoringNodeId,
                    "condition",
                    issues,
                    parameter.ParameterId);
            }
        }
    }

    private static void ValidateAlias(
        NarrativeAuthoringDocument document,
        NarrativeBindingSlot alias,
        IReadOnlyDictionary<NarrativeCastMemberId, NarrativeCastMember> cast,
        IReadOnlyDictionary<NarrativeRoleId, NarrativeRole> roles,
        ICollection<AuthoringValidationIssue> issues)
    {
        if (alias.OwningQuestId != document.AuthoringQuestId)
        {
            issues.Add(Error(
                "ALIAS_CROSS_QUEST",
                "Quest Alias belongs to a different authoring quest.",
                alias.AliasId.Value,
                "Use an alias owned by this quest."));
        }

        if (alias.LinkedCastMemberId is { } castId
            && !cast.ContainsKey(castId))
        {
            issues.Add(Error(
                "ALIAS_CAST_MISSING",
                "Quest Alias references a missing cast member.",
                alias.AliasId.Value,
                "Assign an existing cast member."));
        }

        if (alias.PrimaryRoleId is { } roleId)
        {
            if (!roles.TryGetValue(roleId, out var role))
            {
                issues.Add(Error(
                    "ALIAS_ROLE_MISSING",
                    "Quest Alias references a missing narrative role.",
                    alias.AliasId.Value,
                    "Assign an existing role."));
            }
            else if (alias.LinkedCastMemberId is { } linked
                && role.CastMemberId != linked)
            {
                issues.Add(Error(
                    "ALIAS_ROLE_CAST_MISMATCH",
                    "Quest Alias role belongs to a different cast member.",
                    alias.AliasId.Value,
                    "Choose a role assigned to the linked cast member."));
            }
        }

        if (alias.BindingIntent == NarrativeBindingIntent.Player
            && !alias.IsActorCompatible)
        {
            issues.Add(Error(
                "ALIAS_PLAYER_TARGET_INCOMPATIBLE",
                "Player binding requires an Actor Quest Alias.",
                alias.AliasId.Value,
                "Change the target kind to Actor."));
        }

        if (alias.BindingIntent
                is NarrativeBindingIntent.ExistingActorIdentity
            && alias.BoundIdentity?.Kind
                is not NarrativeIdentityKind.ActorIdentity)
        {
            issues.Add(Error(
                "ALIAS_ACTOR_BINDING_INCOMPATIBLE",
                "Existing actor binding requires an actor identity.",
                alias.AliasId.Value,
                "Choose a compatible actor identity."));
        }

        if (alias.BindingIntent
                is NarrativeBindingIntent.ExistingPlacedReference
            && alias.BoundIdentity?.Kind
                is not NarrativeIdentityKind.PlacedReference)
        {
            issues.Add(Error(
                "ALIAS_PLACED_BINDING_INCOMPATIBLE",
                "Existing placed-reference binding requires a placed "
                    + "reference identity.",
                alias.AliasId.Value,
                "Choose a compatible placed reference."));
        }

        if (alias.BoundIdentity is { IsDeleted: true })
        {
            issues.Add(Error(
                "ALIAS_IDENTITY_DELETED",
                "Quest Alias binds to a deleted source identity.",
                alias.AliasId.Value,
                "Choose a live source identity."));
        }
        else if (alias.BoundIdentity is { IsResolved: false })
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.Warning,
                "Quest Alias bound identity is unresolved.",
                alias.AliasId.Value,
                "ALIAS_IDENTITY_UNRESOLVED",
                "Resolve the identity before export planning."));
        }

        if (alias.Ownership == NarrativeBindingOwnership.DraftOwned
            && alias.BindingIntent == NarrativeBindingIntent.RuntimeAssigned)
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.PlanningWarning,
                "Runtime-assigned Quest Alias has no engine fill plan yet.",
                alias.AliasId.Value,
                "ALIAS_RUNTIME_PLAN_PENDING",
                "Complete the runtime binding plan in a future authoring "
                    + "stage."));
        }
        else if (alias.BindingIntent == NarrativeBindingIntent.Unspecified)
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.PlanningWarning,
                "Quest Alias binding intent is unspecified.",
                alias.AliasId.Value,
                "ALIAS_BINDING_UNSPECIFIED",
                "Select a binding intent."));
        }
    }

    private static NarrativeBindingSlot? ResolveAlias(
        NarrativeAuthoringDocument document,
        IReadOnlyDictionary<AuthoringAliasId, NarrativeBindingSlot> aliases,
        AuthoringAliasReference reference,
        string elementId,
        string usage,
        ICollection<AuthoringValidationIssue> issues,
        string? parameterId = null)
    {
        if (reference.OwningQuestId != document.AuthoringQuestId)
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.Error,
                $"{usage} references a Quest Alias owned by another quest.",
                elementId,
                "ALIAS_REFERENCE_CROSS_QUEST",
                "Choose an alias owned by this quest.",
                parameterId));
            return null;
        }

        if (reference is DraftAliasReference draft)
        {
            if (aliases.TryGetValue(draft.AliasId, out var alias))
            {
                return alias;
            }

            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.Error,
                $"{usage} references a missing draft Quest Alias.",
                elementId,
                "ALIAS_REFERENCE_DANGLING",
                "Restore the alias or choose another alias.",
                parameterId));
            return null;
        }

        if (reference is SourceAliasReference source)
        {
            var alias = document.BindingSlots.FirstOrDefault(candidate =>
                candidate.SourceAlias?.SourceQuestIdentity
                    == source.SourceQuestIdentity
                && candidate.SourceAlias.NumericAliasId
                    == source.NumericAliasId);
            if (alias is not null)
            {
                return alias;
            }

            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.Warning,
                $"{usage} retains unresolved source Quest Alias ID "
                    + $"{source.RawValue}.",
                elementId,
                "SOURCE_ALIAS_UNRESOLVED",
                "Reattach the draft to the matching source quest.",
                parameterId));
        }

        return null;
    }

    private static void AddReachabilityIssues(
        NarrativeAuthoringDocument document,
        ICollection<AuthoringValidationIssue> issues)
    {
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>(document.Nodes
            .Where(node => node.Kind == AuthoringNodeKind.DialogueEntry)
            .Select(node => node.AuthoringNodeId));
        var outgoing = document.Connections
            .Where(connection =>
                IsNarrativeFlow(connection.Kind))
            .GroupBy(connection => connection.SourceNodeId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(connection => connection.TargetNodeId)
                    .ToArray(),
                StringComparer.Ordinal);
        while (queue.TryDequeue(out var nodeId))
        {
            if (!reachable.Add(nodeId))
            {
                continue;
            }

            foreach (var target in outgoing.GetValueOrDefault(nodeId, []))
            {
                queue.Enqueue(target);
            }
        }

        foreach (var node in document.Nodes.Where(node =>
            !node.IsSourceBacked
            && (node.Kind != AuthoringNodeKind.Condition
                || !document.Connections.Any(connection =>
                    connection.Kind == ConditionConnectionKind.Gate
                    && connection.SourceNodeId == node.AuthoringNodeId))
            && !reachable.Contains(node.AuthoringNodeId)))
        {
            issues.Add(Error(
                "NODE_UNREACHABLE",
                "Draft-created node is unreachable from every Dialogue Entry.",
                node.AuthoringNodeId,
                "Connect this node to an authored entry path."));
        }
    }

    private static void AddDuplicateIssues(
        NarrativeAuthoringDocument document,
        ICollection<AuthoringValidationIssue> issues)
    {
        foreach (var duplicate in document.Nodes
            .GroupBy(node => node.AuthoringNodeId, StringComparer.Ordinal)
            .Where(group => group.Count() > 1))
        {
            issues.Add(Error(
                "NODE_ID_DUPLICATE",
                $"Duplicate authoring node ID '{duplicate.Key}'.",
                duplicate.Key,
                "Assign unique authoring-owned IDs."));
        }

        foreach (var duplicate in document.Connections
            .Where(connection =>
                connection.Kind == ConditionConnectionKind.Gate)
            .GroupBy(
                connection =>
                    (connection.SourceNodeId, connection.TargetNodeId))
            .Where(group => group.Count() > 1))
        {
            issues.Add(Error(
                "CONDITION_GATE_DUPLICATE",
                "A condition is attached to the same target more than once.",
                duplicate.First().AuthoringConnectionId,
                "Delete the duplicate gate attachment."));
        }
    }

    private static bool IsNarrativeFlow(ConditionConnectionKind kind) =>
        kind is ConditionConnectionKind.Flow
            or ConditionConnectionKind.ReturnOrLink
            or ConditionConnectionKind.MenuReturn
            or ConditionConnectionKind.MenuTransition
            or ConditionConnectionKind.Scene;

    private static void AddConditionGroupIssues(
        NarrativeAuthoringDocument document,
        ICollection<AuthoringValidationIssue> issues)
    {
        foreach (var group in document.ConditionGroups)
        {
            if (!Enum.IsDefined(group.Operator))
            {
                issues.Add(Error(
                    "CONDITION_GROUP_OPERATOR_MISSING",
                    "Condition group has no valid All Of or Any Of operator.",
                    group.TargetNodeId,
                    "Choose a condition group operator."));
            }
            var attached = document.Connections
                .Where(connection =>
                    connection.Kind == ConditionConnectionKind.Gate
                    && connection.TargetNodeId == group.TargetNodeId)
                .Select(connection => connection.SourceNodeId)
                .ToHashSet(StringComparer.Ordinal);
            if (group.OrderedConditionNodeIds.Any(id =>
                !attached.Contains(id)))
            {
                issues.Add(Error(
                    "CONDITION_GROUP_ATTACHMENT_MISSING",
                    "Condition group order references an unattached condition.",
                    group.TargetNodeId,
                    "Reconnect or remove the stale group member."));
            }
        }
    }

    private static NarrativeAuthoringDocument WithoutConnection(
        NarrativeAuthoringDocument document,
        NarrativeAuthoringConnection excluded) =>
        document.CloneExcludingConnection(excluded.AuthoringConnectionId);

    private static AuthoringValidationIssue Error(
        string code,
        string message,
        string? elementId,
        string fixHint) =>
        new(
            AuthoringDiagnosticSeverity.Error,
            message,
            elementId,
            code,
            fixHint);
}
