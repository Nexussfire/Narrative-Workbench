namespace NarrativeWorkbench.Authoring;

internal static class NarrativeFlowDraftMapper
{
    public static NarrativeFlowDraftDto ToDto(NarrativeFlowState state) => new()
    {
        Conversations = state.Conversations.Select(value => new ConversationDraftDto
        {
            ConversationId = value.ConversationId.Value,
            OwningQuestId = value.OwningQuestId.Value,
            Title = value.Title,
            Placement = Placement(value.Placement),
            Necessity = value.Necessity,
            Occurrence = value.Occurrence,
            OrderedNodeIds = [.. value.OrderedNodeIds],
            RelatedStoryBeatIds = Ids(value.RelatedStoryBeatIds),
            ParticipantCastMemberIds = value.ParticipantCastMemberIds.Select(id => id.Value).ToList(),
            ParticipantRoleIds = value.ParticipantRoleIds.Select(id => id.Value).ToList(),
            BindingRequirementIds = Ids(value.BindingRequirementIds),
            AvailabilityMatch = value.AvailabilityMatch,
            AvailabilityPredicateIds = Ids(value.AvailabilityPredicateIds),
            Satisfaction = value.Satisfaction.Select(item => new ConversationSatisfactionDraftDto
            {
                Kind = item.Kind,
                TargetAuthoringId = item.TargetAuthoringId,
            }).ToList(),
            OccurrenceStoryBeatId = value.OccurrenceStoryBeatId?.Value,
            ResetTriggerId = value.ResetTriggerId?.Value,
            UnresolvedResetDescription = value.UnresolvedResetDescription,
            AuthorNote = value.AuthorNote,
            Order = value.Order,
        }).ToList(),
        AvailabilityPredicates = state.AvailabilityPredicates.Select(value => new AvailabilityPredicateDraftDto
        {
            PredicateId = value.PredicateId.Value,
            OwningQuestId = value.OwningQuestId.Value,
            ConversationId = value.ConversationId.Value,
            Kind = value.Kind,
            TargetAuthoringId = value.TargetAuthoringId,
            StoryBeatState = value.StoryBeatState,
            ObjectiveState = value.ObjectiveState,
            OutcomeState = value.OutcomeState,
            AdapterId = value.AdapterId,
            AdapterCapability = value.AdapterCapability,
            SourceEvidenceIdentity = value.SourceEvidenceIdentity,
            Description = value.Description,
        }).ToList(),
        DialogueEffects = state.DialogueEffects.Select(value => new DialogueEffectDraftDto
        {
            EffectId = value.EffectId.Value,
            OwningQuestId = value.OwningQuestId.Value,
            ConversationId = value.ConversationId.Value,
            Kind = value.Kind,
            TargetKind = value.Target.Kind,
            TargetAuthoringId = value.Target.AuthoringId,
            SourceNodeId = value.SourceNodeId,
            Description = value.Description,
        }).ToList(),
        ActionIntents = state.ActionIntents.Select(value => new ActionIntentDraftDto
        {
            ActionIntentId = value.ActionIntentId.Value,
            OwningQuestId = value.OwningQuestId.Value,
            ConversationId = value.ConversationId.Value,
            RequestedBehavior = value.RequestedBehavior,
            SourceNodeId = value.SourceNodeId,
            AuthorNote = value.AuthorNote,
        }).ToList(),
        SceneIntents = state.SceneIntents.Select(value => new SceneIntentDraftDto
        {
            SceneIntentId = value.SceneIntentId.Value,
            OwningQuestId = value.OwningQuestId.Value,
            Purpose = value.Purpose,
            ConversationId = value.ConversationId?.Value,
            Placement = value.Placement is null ? null : Placement(value.Placement),
            StoryBeatIds = Ids(value.StoryBeatIds),
            ParticipantCastMemberIds = value.ParticipantCastMemberIds.Select(id => id.Value).ToList(),
            ParticipantRoleIds = value.ParticipantRoleIds.Select(id => id.Value).ToList(),
            RequirementIds = Ids(value.RequirementIds),
            AvailabilityPredicateIds = Ids(value.AvailabilityPredicateIds),
            OutcomeIds = Ids(value.OutcomeIds),
            RequiresCreationKitCompletion = value.RequiresCreationKitCompletion,
            AuthorNote = value.AuthorNote,
        }).ToList(),
        ResetTriggers = state.ResetTriggers.Select(value => new ResetTriggerDraftDto
        {
            ResetTriggerId = value.ResetTriggerId.Value,
            OwningQuestId = value.OwningQuestId.Value,
            Description = value.Description,
        }).ToList(),
        DialogueMenus = state.DialogueMenus.Select(value => new DialogueMenuDraftDto
        {
            MenuId = value.MenuId.Value,
            OwningQuestId = value.OwningQuestId.Value,
            ConversationId = value.ConversationId.Value,
            OrderBasis = value.OrderBasis,
            AuthorNote = value.AuthorNote,
            Order = value.Order,
            Choices = value.Choices.Select(choice => new DialogueMenuChoiceDraftDto
            {
                ChoiceNodeId = choice.ChoiceNodeId,
                ReofferPolicy = choice.ReofferPolicy,
                AvailabilityMatch = choice.AvailabilityMatch,
                AvailabilityPredicateIds = Ids(choice.AvailabilityPredicateIds),
                ResetTriggerId = choice.ResetTriggerId?.Value,
                AuthorNote = choice.AuthorNote,
            }).ToList(),
        }).ToList(),
    };

    public static NarrativeFlowState FromDto(
        NarrativeFlowDraftDto? dto,
        int sourceFormatVersion,
        AuthoringQuestId questId,
        IReadOnlyList<NarrativeAuthoringNode> nodes,
        string sourceContext)
    {
        if (sourceFormatVersion < 11)
        {
            return MigrateV10(questId, nodes);
        }

        if (dto is null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Draft '{sourceContext}' is missing narrative flow data.");
        }

        return new NarrativeFlowState(
            Required(dto.Conversations, "conversations", sourceContext).Select((value, index) =>
                new AuthoringConversation(
                    new ConversationId(Required(value.ConversationId, "conversation ID", sourceContext)),
                    new AuthoringQuestId(Required(value.OwningQuestId, "conversation owner", sourceContext)),
                    Required(value.Title, "conversation title", sourceContext),
                    FromDto(value.Placement, sourceContext),
                    value.Necessity,
                    value.Occurrence,
                    Required(value.OrderedNodeIds, "conversation nodes", sourceContext),
                    Ids(value.RelatedStoryBeatIds, sourceContext, id => new StoryBeatId(id)),
                    Ids(value.ParticipantCastMemberIds, sourceContext, id => new NarrativeCastMemberId(id)),
                    Ids(value.ParticipantRoleIds, sourceContext, id => new NarrativeRoleId(id)),
                    Ids(value.BindingRequirementIds, sourceContext, id => new NarrativeBindingRequirementId(id)),
                    value.AvailabilityMatch,
                    Ids(value.AvailabilityPredicateIds, sourceContext, id => new AvailabilityPredicateId(id)),
                    Required(value.Satisfaction, "conversation satisfaction", sourceContext).Select(item =>
                        new ConversationSatisfaction(item.Kind, Required(item.TargetAuthoringId, "satisfaction target", sourceContext))),
                    Optional(value.OccurrenceStoryBeatId, id => new StoryBeatId(id)),
                    Optional(value.ResetTriggerId, id => new ResetTriggerId(id)),
                    value.UnresolvedResetDescription,
                    value.AuthorNote,
                    sourceFormatVersion >= 12 ? value.Order : index * 10)),
            Required(dto.AvailabilityPredicates, "availability predicates", sourceContext).Select(value =>
                new ConversationAvailabilityPredicate(
                    new AvailabilityPredicateId(Required(value.PredicateId, "availability predicate ID", sourceContext)),
                    new AuthoringQuestId(Required(value.OwningQuestId, "availability predicate owner", sourceContext)),
                    new ConversationId(Required(value.ConversationId, "availability predicate conversation", sourceContext)),
                    value.Kind,
                    value.TargetAuthoringId,
                    value.StoryBeatState,
                    value.ObjectiveState,
                    value.OutcomeState,
                    value.AdapterId,
                    value.AdapterCapability,
                    value.SourceEvidenceIdentity,
                    value.Description)),
            Required(dto.DialogueEffects, "dialogue effects", sourceContext).Select(value =>
                new DialogueEffect(
                    new DialogueEffectId(Required(value.EffectId, "dialogue effect ID", sourceContext)),
                    new AuthoringQuestId(Required(value.OwningQuestId, "dialogue effect owner", sourceContext)),
                    new ConversationId(Required(value.ConversationId, "dialogue effect conversation", sourceContext)),
                    value.Kind,
                    new DialogueEffectTarget(value.TargetKind, Required(value.TargetAuthoringId, "dialogue effect target", sourceContext)),
                    value.SourceNodeId,
                    value.Description)),
            Required(dto.ActionIntents, "action intents", sourceContext).Select(value =>
                new NarrativeActionIntent(
                    new ActionIntentId(Required(value.ActionIntentId, "action intent ID", sourceContext)),
                    new AuthoringQuestId(Required(value.OwningQuestId, "action intent owner", sourceContext)),
                    new ConversationId(Required(value.ConversationId, "action intent conversation", sourceContext)),
                    Required(value.RequestedBehavior, "requested behavior", sourceContext),
                    value.SourceNodeId,
                    value.AuthorNote)),
            Required(dto.SceneIntents, "scene intents", sourceContext).Select(value =>
                new NarrativeSceneIntent(
                    new SceneIntentId(Required(value.SceneIntentId, "scene intent ID", sourceContext)),
                    new AuthoringQuestId(Required(value.OwningQuestId, "scene intent owner", sourceContext)),
                    Required(value.Purpose, "scene intent purpose", sourceContext),
                    Optional(value.ConversationId, id => new ConversationId(id)),
                    value.Placement is null ? null : FromDto(value.Placement, sourceContext),
                    Ids(value.StoryBeatIds, sourceContext, id => new StoryBeatId(id)),
                    Ids(value.ParticipantCastMemberIds, sourceContext, id => new NarrativeCastMemberId(id)),
                    Ids(value.ParticipantRoleIds, sourceContext, id => new NarrativeRoleId(id)),
                    Ids(value.RequirementIds, sourceContext, id => new NarrativeRequirementId(id)),
                    Ids(value.AvailabilityPredicateIds, sourceContext, id => new AvailabilityPredicateId(id)),
                    Ids(value.OutcomeIds, sourceContext, id => new OutcomePlaceholderId(id)),
                    value.RequiresCreationKitCompletion,
                    value.AuthorNote)),
            Required(dto.ResetTriggers, "reset triggers", sourceContext).Select(value =>
                new NarrativeResetTrigger(
                    new ResetTriggerId(Required(value.ResetTriggerId, "reset trigger ID", sourceContext)),
                    new AuthoringQuestId(Required(value.OwningQuestId, "reset trigger owner", sourceContext)),
                    Required(value.Description, "reset trigger description", sourceContext))),
            sourceFormatVersion < 13
                ? []
                : Required(dto.DialogueMenus, "dialogue menus", sourceContext).Select(value =>
                    new AuthoringDialogueMenu(
                        new DialogueMenuId(Required(value.MenuId, "dialogue menu ID", sourceContext)),
                        new AuthoringQuestId(Required(value.OwningQuestId, "dialogue menu owner", sourceContext)),
                        new ConversationId(Required(value.ConversationId, "dialogue menu conversation", sourceContext)),
                        Required(value.Choices, "dialogue menu choices", sourceContext).Select(choice =>
                            new AuthoringDialogueMenuChoice(
                                Required(choice.ChoiceNodeId, "dialogue menu choice node", sourceContext),
                                choice.ReofferPolicy,
                                choice.AvailabilityMatch,
                                Ids(choice.AvailabilityPredicateIds, sourceContext, id => new AvailabilityPredicateId(id)),
                                Optional(choice.ResetTriggerId, id => new ResetTriggerId(id)),
                                choice.AuthorNote)),
                        value.OrderBasis,
                        value.AuthorNote,
                        value.Order)));
    }

    private static NarrativeFlowState MigrateV10(
        AuthoringQuestId questId,
        IEnumerable<NarrativeAuthoringNode> nodes)
    {
        var conversations = nodes
            .Where(node => node.IsSourceBacked
                && node.Kind == AuthoringNodeKind.DialogueEntry
                && node.EntryRoles.HasFlag(DialogueEntryRole.BranchRoot)
                && node.SourcePattern is not (AuthoringSourcePatternKind.Shared
                    or AuthoringSourcePatternKind.ExternalOrUnresolved)
                && !string.IsNullOrWhiteSpace(node.SourceProjectionId))
            .OrderBy(node => node.SourceProjectionId, StringComparer.Ordinal)
            .Select(node => new AuthoringConversation(
                ConversationId.FromSource(questId, node.SourceProjectionId!),
                questId,
                node.DisplayTitle,
                new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
                orderedNodeIds: [node.AuthoringNodeId]))
            .ToArray();
        return new NarrativeFlowState(conversations);
    }

    private static PlacementDraftDto Placement(DialoguePlacement value) => new()
    {
        Kind = value.Kind,
        StoryBeatId = value.StoryBeatId?.Value,
        CustomDescription = value.CustomDescription,
    };

    private static DialoguePlacement FromDto(PlacementDraftDto? value, string context)
    {
        if (value is null)
        {
            throw new NarrativeAuthoringDraftException($"Draft '{context}' is missing dialogue placement.");
        }
        return new DialoguePlacement(
            value.Kind,
            Optional(value.StoryBeatId, id => new StoryBeatId(id)),
            value.CustomDescription);
    }

    private static List<string> Ids<T>(IEnumerable<T> values) where T : AuthoringEntityId =>
        values.Select(value => value.Value).ToList();

    private static IEnumerable<T> Ids<T>(List<string>? values, string context, Func<string, T> factory) =>
        Required(values, "identity references", context)
            .Select(value => factory(Required(value, "identity reference", context)));

    private static T? Optional<T>(string? value, Func<string, T> factory) where T : class =>
        string.IsNullOrWhiteSpace(value) ? null : factory(value);

    private static string Required(string? value, string field, string context) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new NarrativeAuthoringDraftException($"Draft '{context}' is missing {field}.")
            : value;

    private static IReadOnlyList<T> Required<T>(List<T>? values, string field, string context) =>
        values ?? throw new NarrativeAuthoringDraftException($"Draft '{context}' is missing {field}.");
}

internal sealed class NarrativeFlowDraftDto
{
    public List<ConversationDraftDto>? Conversations { get; set; }
    public List<AvailabilityPredicateDraftDto>? AvailabilityPredicates { get; set; }
    public List<DialogueEffectDraftDto>? DialogueEffects { get; set; }
    public List<ActionIntentDraftDto>? ActionIntents { get; set; }
    public List<SceneIntentDraftDto>? SceneIntents { get; set; }
    public List<ResetTriggerDraftDto>? ResetTriggers { get; set; }
    public List<DialogueMenuDraftDto>? DialogueMenus { get; set; }
}

internal sealed class DialogueMenuDraftDto
{
    public string? MenuId { get; set; }
    public string? OwningQuestId { get; set; }
    public string? ConversationId { get; set; }
    public List<DialogueMenuChoiceDraftDto>? Choices { get; set; }
    public DialogueMenuOrderBasis OrderBasis { get; set; }
    public string? AuthorNote { get; set; }
    public int Order { get; set; }
}

internal sealed class DialogueMenuChoiceDraftDto
{
    public string? ChoiceNodeId { get; set; }
    public DialogueChoiceReofferPolicy ReofferPolicy { get; set; }
    public AvailabilityMatchKind AvailabilityMatch { get; set; }
    public List<string>? AvailabilityPredicateIds { get; set; }
    public string? ResetTriggerId { get; set; }
    public string? AuthorNote { get; set; }
}

internal sealed class ConversationDraftDto
{
    public string? ConversationId { get; set; }
    public string? OwningQuestId { get; set; }
    public string? Title { get; set; }
    public PlacementDraftDto? Placement { get; set; }
    public DialogueNecessity Necessity { get; set; }
    public DialogueOccurrence Occurrence { get; set; }
    public List<string>? OrderedNodeIds { get; set; }
    public List<string>? RelatedStoryBeatIds { get; set; }
    public List<string>? ParticipantCastMemberIds { get; set; }
    public List<string>? ParticipantRoleIds { get; set; }
    public List<string>? BindingRequirementIds { get; set; }
    public AvailabilityMatchKind AvailabilityMatch { get; set; }
    public List<string>? AvailabilityPredicateIds { get; set; }
    public List<ConversationSatisfactionDraftDto>? Satisfaction { get; set; }
    public string? OccurrenceStoryBeatId { get; set; }
    public string? ResetTriggerId { get; set; }
    public string? UnresolvedResetDescription { get; set; }
    public string? AuthorNote { get; set; }
    public int Order { get; set; }
}

internal sealed class PlacementDraftDto
{
    public DialoguePlacementKind Kind { get; set; }
    public string? StoryBeatId { get; set; }
    public string? CustomDescription { get; set; }
}

internal sealed class ConversationSatisfactionDraftDto
{
    public ConversationSatisfactionKind Kind { get; set; }
    public string? TargetAuthoringId { get; set; }
}

internal sealed class AvailabilityPredicateDraftDto
{
    public string? PredicateId { get; set; }
    public string? OwningQuestId { get; set; }
    public string? ConversationId { get; set; }
    public AvailabilityPredicateKind Kind { get; set; }
    public string? TargetAuthoringId { get; set; }
    public StoryBeatPredicateState? StoryBeatState { get; set; }
    public ObjectivePredicateState? ObjectiveState { get; set; }
    public OutcomePredicateState? OutcomeState { get; set; }
    public string? AdapterId { get; set; }
    public string? AdapterCapability { get; set; }
    public string? SourceEvidenceIdentity { get; set; }
    public string? Description { get; set; }
}

internal sealed class DialogueEffectDraftDto
{
    public string? EffectId { get; set; }
    public string? OwningQuestId { get; set; }
    public string? ConversationId { get; set; }
    public DialogueEffectKind Kind { get; set; }
    public DialogueEffectTargetKind TargetKind { get; set; }
    public string? TargetAuthoringId { get; set; }
    public string? SourceNodeId { get; set; }
    public string? Description { get; set; }
}

internal sealed class ActionIntentDraftDto
{
    public string? ActionIntentId { get; set; }
    public string? OwningQuestId { get; set; }
    public string? ConversationId { get; set; }
    public string? RequestedBehavior { get; set; }
    public string? SourceNodeId { get; set; }
    public string? AuthorNote { get; set; }
}

internal sealed class SceneIntentDraftDto
{
    public string? SceneIntentId { get; set; }
    public string? OwningQuestId { get; set; }
    public string? Purpose { get; set; }
    public string? ConversationId { get; set; }
    public PlacementDraftDto? Placement { get; set; }
    public List<string>? StoryBeatIds { get; set; }
    public List<string>? ParticipantCastMemberIds { get; set; }
    public List<string>? ParticipantRoleIds { get; set; }
    public List<string>? RequirementIds { get; set; }
    public List<string>? AvailabilityPredicateIds { get; set; }
    public List<string>? OutcomeIds { get; set; }
    public bool RequiresCreationKitCompletion { get; set; }
    public string? AuthorNote { get; set; }
}

internal sealed class ResetTriggerDraftDto
{
    public string? ResetTriggerId { get; set; }
    public string? OwningQuestId { get; set; }
    public string? Description { get; set; }
}
