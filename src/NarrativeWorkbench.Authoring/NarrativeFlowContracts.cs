using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;

namespace NarrativeWorkbench.Authoring;

public sealed record ConversationId : AuthoringEntityId
{
    public ConversationId(string value) : base(value, "Conversation") { }
    public static ConversationId Create() => new(Guid.NewGuid().ToString("D"));

    public static ConversationId FromSource(
        AuthoringQuestId questId,
        string sourceConversationIdentity)
    {
        ArgumentNullException.ThrowIfNull(questId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceConversationIdentity);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
            $"conversation\n{questId.Value}\n{sourceConversationIdentity.Trim()}"));
        Span<byte> bytes = stackalloc byte[16];
        hash.AsSpan(0, bytes.Length).CopyTo(bytes);
        bytes[7] = (byte)((bytes[7] & 0x0f) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return new ConversationId(new Guid(bytes).ToString("D"));
    }
}

public sealed record DialogueMenuId : AuthoringEntityId
{
    public DialogueMenuId(string value) : base(value, "Dialogue menu") { }

    public static DialogueMenuId Create() => new(Guid.NewGuid().ToString("D"));

    public static DialogueMenuId FromStableIdentity(
        AuthoringQuestId questId,
        ConversationId conversationId,
        string sourceIdentity)
    {
        ArgumentNullException.ThrowIfNull(questId);
        ArgumentNullException.ThrowIfNull(conversationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
            $"dialogue-menu\n{questId.Value}\n{conversationId.Value}\n{sourceIdentity.Trim()}"));
        Span<byte> bytes = stackalloc byte[16];
        hash.AsSpan(0, bytes.Length).CopyTo(bytes);
        bytes[7] = (byte)((bytes[7] & 0x0f) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return new DialogueMenuId(new Guid(bytes).ToString("D"));
    }
}

public sealed record AvailabilityPredicateId : AuthoringEntityId
{
    public AvailabilityPredicateId(string value) : base(value, "Availability predicate") { }
    public static AvailabilityPredicateId Create() => new(Guid.NewGuid().ToString("D"));
}

public sealed record DialogueEffectId : AuthoringEntityId
{
    public DialogueEffectId(string value) : base(value, "Dialogue effect") { }
    public static DialogueEffectId Create() => new(Guid.NewGuid().ToString("D"));
}

public sealed record ActionIntentId : AuthoringEntityId
{
    public ActionIntentId(string value) : base(value, "Action intent") { }
    public static ActionIntentId Create() => new(Guid.NewGuid().ToString("D"));
}

public sealed record SceneIntentId : AuthoringEntityId
{
    public SceneIntentId(string value) : base(value, "Scene intent") { }
    public static SceneIntentId Create() => new(Guid.NewGuid().ToString("D"));
}

public sealed record ResetTriggerId : AuthoringEntityId
{
    public ResetTriggerId(string value) : base(value, "Reset trigger") { }
    public static ResetTriggerId Create() => new(Guid.NewGuid().ToString("D"));
}

public enum DialoguePlacementKind
{
    BeforeBeat,
    DuringBeat,
    AfterBeat,
    AtQuestCompletion,
    PersistentAmbient,
    CustomOrUndecided,
}

public enum DialogueNecessity
{
    Required,
    Gate,
    Optional,
    Alternative,
    Reactive,
}

public enum DialogueOccurrence
{
    Once,
    OncePerBeat,
    RepeatableWhileAvailable,
    RepeatableAfterNarrativeReset,
    Unspecified,
}

public enum DialogueChoiceReofferPolicy
{
    Unspecified,
    RemainAvailable,
    HideAfterSelection,
    DisableAfterSelection,
    ReofferAfterReset,
}

public enum DialogueMenuOrderBasis
{
    AuthorDefined,
    ImportedProven,
    ImportedUnproven,
}

public enum AvailabilityMatchKind
{
    AllOf,
    AnyOf,
}

public enum AvailabilityPredicateKind
{
    NarrativeRequirement,
    StoryBeatState,
    ObjectiveState,
    OutcomeState,
    CastMemberPresent,
    RolePresent,
    PriorConversationSatisfied,
    DialogueChoiceSelected,
    AuthoredConditionNode,
    AdapterCapability,
    ImportedSourceEvidence,
    UnresolvedIntent,
}

public enum StoryBeatPredicateState
{
    Available,
    Entered,
    Completed,
    NotCompleted,
}

public enum ObjectivePredicateState
{
    Available,
    Active,
    Completed,
    Failed,
}

public enum OutcomePredicateState
{
    Exposed,
    Selected,
    NotSelected,
}

public enum ConversationSatisfactionKind
{
    CompletionNodeReached,
    DialogueChoiceSelected,
    DialogueEffectExecuted,
    NarrativeRequirementSatisfied,
}

public enum DialogueEffectKind
{
    SatisfyRequirement,
    RequestObjectiveState,
    ExposeOutcome,
    SelectOutcome,
    MakeStoryBeatAvailable,
    SatisfyAlternativePath,
    MakeConversationAvailable,
}

public enum DialogueEffectTargetKind
{
    NarrativeRequirement,
    Objective,
    Outcome,
    StoryBeat,
    Conversation,
}

public sealed record DialoguePlacement
{
    public DialoguePlacement(
        DialoguePlacementKind kind,
        StoryBeatId? storyBeatId = null,
        string? customDescription = null)
    {
        Kind = kind;
        StoryBeatId = storyBeatId;
        CustomDescription = NarrativeFlowContractHelpers.Normalize(customDescription);
    }

    public DialoguePlacementKind Kind { get; }
    public StoryBeatId? StoryBeatId { get; }
    public string? CustomDescription { get; }
}

public sealed record ConversationSatisfaction
{
    public ConversationSatisfaction(
        ConversationSatisfactionKind kind,
        string targetAuthoringId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetAuthoringId);
        Kind = kind;
        TargetAuthoringId = targetAuthoringId.Trim();
    }

    public ConversationSatisfactionKind Kind { get; }
    public string TargetAuthoringId { get; }
}

public sealed record AuthoringConversation
{
    public AuthoringConversation(
        ConversationId conversationId,
        AuthoringQuestId owningQuestId,
        string title,
        DialoguePlacement placement,
        DialogueNecessity necessity = DialogueNecessity.Optional,
        DialogueOccurrence occurrence = DialogueOccurrence.Unspecified,
        IEnumerable<string>? orderedNodeIds = null,
        IEnumerable<StoryBeatId>? relatedStoryBeatIds = null,
        IEnumerable<NarrativeCastMemberId>? participantCastMemberIds = null,
        IEnumerable<NarrativeRoleId>? participantRoleIds = null,
        IEnumerable<NarrativeBindingRequirementId>? bindingRequirementIds = null,
        AvailabilityMatchKind availabilityMatch = AvailabilityMatchKind.AllOf,
        IEnumerable<AvailabilityPredicateId>? availabilityPredicateIds = null,
        IEnumerable<ConversationSatisfaction>? satisfaction = null,
        StoryBeatId? occurrenceStoryBeatId = null,
        ResetTriggerId? resetTriggerId = null,
        string? unresolvedResetDescription = null,
        string? authorNote = null,
        int order = 0)
    {
        ConversationId = conversationId ?? throw new ArgumentNullException(nameof(conversationId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Placement = placement ?? throw new ArgumentNullException(nameof(placement));
        Title = title.Trim();
        Necessity = necessity;
        Occurrence = occurrence;
        OrderedNodeIds = NarrativeFlowContractHelpers.OrderedDistinct(orderedNodeIds);
        RelatedStoryBeatIds = QuestIntentContractHelpers.ReadOnly(relatedStoryBeatIds, value => value.Value);
        ParticipantCastMemberIds = NarrativeFlowContractHelpers.ReadOnly(participantCastMemberIds, value => value.Value);
        ParticipantRoleIds = NarrativeFlowContractHelpers.ReadOnly(participantRoleIds, value => value.Value);
        BindingRequirementIds = QuestIntentContractHelpers.ReadOnly(bindingRequirementIds, value => value.Value);
        AvailabilityMatch = availabilityMatch;
        AvailabilityPredicateIds = NarrativeFlowContractHelpers.ReadOnly(availabilityPredicateIds, value => value.Value);
        Satisfaction = NarrativeFlowContractHelpers.ReadOnly(
            satisfaction,
            value => $"{value.Kind:D}:{value.TargetAuthoringId}");
        OccurrenceStoryBeatId = occurrenceStoryBeatId;
        ResetTriggerId = resetTriggerId;
        UnresolvedResetDescription = NarrativeFlowContractHelpers.Normalize(unresolvedResetDescription);
        AuthorNote = NarrativeFlowContractHelpers.Normalize(authorNote);
        Order = order;
    }

    public ConversationId ConversationId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public string Title { get; }
    public DialoguePlacement Placement { get; }
    public DialogueNecessity Necessity { get; }
    public DialogueOccurrence Occurrence { get; }
    public IReadOnlyList<string> OrderedNodeIds { get; }
    public IReadOnlyList<StoryBeatId> RelatedStoryBeatIds { get; }
    public IReadOnlyList<NarrativeCastMemberId> ParticipantCastMemberIds { get; }
    public IReadOnlyList<NarrativeRoleId> ParticipantRoleIds { get; }
    public IReadOnlyList<NarrativeBindingRequirementId> BindingRequirementIds { get; }
    public AvailabilityMatchKind AvailabilityMatch { get; }
    public IReadOnlyList<AvailabilityPredicateId> AvailabilityPredicateIds { get; }
    public IReadOnlyList<ConversationSatisfaction> Satisfaction { get; }
    public StoryBeatId? OccurrenceStoryBeatId { get; }
    public ResetTriggerId? ResetTriggerId { get; }
    public string? UnresolvedResetDescription { get; }
    public string? AuthorNote { get; }
    public int Order { get; }
}

public sealed record ConversationAvailabilityPredicate
{
    public ConversationAvailabilityPredicate(
        AvailabilityPredicateId predicateId,
        AuthoringQuestId owningQuestId,
        ConversationId conversationId,
        AvailabilityPredicateKind kind,
        string? targetAuthoringId = null,
        StoryBeatPredicateState? storyBeatState = null,
        ObjectivePredicateState? objectiveState = null,
        OutcomePredicateState? outcomeState = null,
        string? adapterId = null,
        string? adapterCapability = null,
        string? sourceEvidenceIdentity = null,
        string? description = null)
    {
        PredicateId = predicateId ?? throw new ArgumentNullException(nameof(predicateId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ConversationId = conversationId ?? throw new ArgumentNullException(nameof(conversationId));
        Kind = kind;
        TargetAuthoringId = NarrativeFlowContractHelpers.Normalize(targetAuthoringId);
        StoryBeatState = storyBeatState;
        ObjectiveState = objectiveState;
        OutcomeState = outcomeState;
        AdapterId = NarrativeFlowContractHelpers.Normalize(adapterId);
        AdapterCapability = NarrativeFlowContractHelpers.Normalize(adapterCapability);
        SourceEvidenceIdentity = NarrativeFlowContractHelpers.Normalize(sourceEvidenceIdentity);
        Description = NarrativeFlowContractHelpers.Normalize(description);
    }

    public AvailabilityPredicateId PredicateId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public ConversationId ConversationId { get; }
    public AvailabilityPredicateKind Kind { get; }
    public string? TargetAuthoringId { get; }
    public StoryBeatPredicateState? StoryBeatState { get; }
    public ObjectivePredicateState? ObjectiveState { get; }
    public OutcomePredicateState? OutcomeState { get; }
    public string? AdapterId { get; }
    public string? AdapterCapability { get; }
    public string? SourceEvidenceIdentity { get; }
    public string? Description { get; }
}

public sealed record DialogueEffectTarget
{
    public DialogueEffectTarget(DialogueEffectTargetKind kind, string authoringId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authoringId);
        Kind = kind;
        AuthoringId = authoringId.Trim();
    }

    public DialogueEffectTargetKind Kind { get; }
    public string AuthoringId { get; }
}

public sealed record DialogueEffect
{
    public DialogueEffect(
        DialogueEffectId effectId,
        AuthoringQuestId owningQuestId,
        ConversationId conversationId,
        DialogueEffectKind kind,
        DialogueEffectTarget target,
        string? sourceNodeId = null,
        string? description = null)
    {
        EffectId = effectId ?? throw new ArgumentNullException(nameof(effectId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ConversationId = conversationId ?? throw new ArgumentNullException(nameof(conversationId));
        Target = target ?? throw new ArgumentNullException(nameof(target));
        if (!IsCompatible(kind, target.Kind))
        {
            throw new ArgumentException(
                $"Dialogue effect '{kind}' cannot target '{target.Kind}'.",
                nameof(target));
        }
        Kind = kind;
        SourceNodeId = NarrativeFlowContractHelpers.Normalize(sourceNodeId);
        Description = NarrativeFlowContractHelpers.Normalize(description);
    }

    public DialogueEffectId EffectId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public ConversationId ConversationId { get; }
    public DialogueEffectKind Kind { get; }
    public DialogueEffectTarget Target { get; }
    public string? SourceNodeId { get; }
    public string? Description { get; }

    private static bool IsCompatible(
        DialogueEffectKind kind,
        DialogueEffectTargetKind targetKind) => kind switch
        {
            DialogueEffectKind.SatisfyRequirement
                or DialogueEffectKind.SatisfyAlternativePath =>
                targetKind == DialogueEffectTargetKind.NarrativeRequirement,
            DialogueEffectKind.RequestObjectiveState =>
                targetKind == DialogueEffectTargetKind.Objective,
            DialogueEffectKind.ExposeOutcome
                or DialogueEffectKind.SelectOutcome =>
                targetKind == DialogueEffectTargetKind.Outcome,
            DialogueEffectKind.MakeStoryBeatAvailable =>
                targetKind == DialogueEffectTargetKind.StoryBeat,
            DialogueEffectKind.MakeConversationAvailable =>
                targetKind == DialogueEffectTargetKind.Conversation,
            _ => false,
        };
}

public sealed record NarrativeActionIntent
{
    public NarrativeActionIntent(
        ActionIntentId actionIntentId,
        AuthoringQuestId owningQuestId,
        ConversationId conversationId,
        string requestedBehavior,
        string? sourceNodeId = null,
        string? authorNote = null)
    {
        ActionIntentId = actionIntentId ?? throw new ArgumentNullException(nameof(actionIntentId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ConversationId = conversationId ?? throw new ArgumentNullException(nameof(conversationId));
        ArgumentException.ThrowIfNullOrWhiteSpace(requestedBehavior);
        RequestedBehavior = requestedBehavior.Trim();
        SourceNodeId = NarrativeFlowContractHelpers.Normalize(sourceNodeId);
        AuthorNote = NarrativeFlowContractHelpers.Normalize(authorNote);
    }

    public ActionIntentId ActionIntentId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public ConversationId ConversationId { get; }
    public string RequestedBehavior { get; }
    public string? SourceNodeId { get; }
    public string? AuthorNote { get; }
}

public sealed record NarrativeSceneIntent
{
    public NarrativeSceneIntent(
        SceneIntentId sceneIntentId,
        AuthoringQuestId owningQuestId,
        string purpose,
        ConversationId? conversationId = null,
        DialoguePlacement? placement = null,
        IEnumerable<StoryBeatId>? storyBeatIds = null,
        IEnumerable<NarrativeCastMemberId>? participantCastMemberIds = null,
        IEnumerable<NarrativeRoleId>? participantRoleIds = null,
        IEnumerable<NarrativeRequirementId>? requirementIds = null,
        IEnumerable<AvailabilityPredicateId>? availabilityPredicateIds = null,
        IEnumerable<OutcomePlaceholderId>? outcomeIds = null,
        bool requiresCreationKitCompletion = true,
        string? authorNote = null)
    {
        SceneIntentId = sceneIntentId ?? throw new ArgumentNullException(nameof(sceneIntentId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        Purpose = purpose.Trim();
        ConversationId = conversationId;
        Placement = placement;
        StoryBeatIds = QuestIntentContractHelpers.ReadOnly(storyBeatIds, value => value.Value);
        ParticipantCastMemberIds = NarrativeFlowContractHelpers.ReadOnly(participantCastMemberIds, value => value.Value);
        ParticipantRoleIds = NarrativeFlowContractHelpers.ReadOnly(participantRoleIds, value => value.Value);
        RequirementIds = QuestIntentContractHelpers.ReadOnly(requirementIds, value => value.Value);
        AvailabilityPredicateIds = NarrativeFlowContractHelpers.ReadOnly(availabilityPredicateIds, value => value.Value);
        OutcomeIds = QuestIntentContractHelpers.ReadOnly(outcomeIds, value => value.Value);
        RequiresCreationKitCompletion = requiresCreationKitCompletion;
        AuthorNote = NarrativeFlowContractHelpers.Normalize(authorNote);
    }

    public SceneIntentId SceneIntentId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public string Purpose { get; }
    public ConversationId? ConversationId { get; }
    public DialoguePlacement? Placement { get; }
    public IReadOnlyList<StoryBeatId> StoryBeatIds { get; }
    public IReadOnlyList<NarrativeCastMemberId> ParticipantCastMemberIds { get; }
    public IReadOnlyList<NarrativeRoleId> ParticipantRoleIds { get; }
    public IReadOnlyList<NarrativeRequirementId> RequirementIds { get; }
    public IReadOnlyList<AvailabilityPredicateId> AvailabilityPredicateIds { get; }
    public IReadOnlyList<OutcomePlaceholderId> OutcomeIds { get; }
    public bool RequiresCreationKitCompletion { get; }
    public string? AuthorNote { get; }
}

public sealed record NarrativeResetTrigger
{
    public NarrativeResetTrigger(
        ResetTriggerId resetTriggerId,
        AuthoringQuestId owningQuestId,
        string description)
    {
        ResetTriggerId = resetTriggerId ?? throw new ArgumentNullException(nameof(resetTriggerId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        Description = description.Trim();
    }

    public ResetTriggerId ResetTriggerId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public string Description { get; }
}

public sealed record AuthoringDialogueMenuChoice
{
    public AuthoringDialogueMenuChoice(
        string choiceNodeId,
        DialogueChoiceReofferPolicy reofferPolicy =
            DialogueChoiceReofferPolicy.Unspecified,
        AvailabilityMatchKind availabilityMatch = AvailabilityMatchKind.AllOf,
        IEnumerable<AvailabilityPredicateId>? availabilityPredicateIds = null,
        ResetTriggerId? resetTriggerId = null,
        string? authorNote = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(choiceNodeId);
        ChoiceNodeId = choiceNodeId.Trim();
        ReofferPolicy = reofferPolicy;
        AvailabilityMatch = availabilityMatch;
        AvailabilityPredicateIds = NarrativeFlowContractHelpers.ReadOnly(
            availabilityPredicateIds,
            value => value.Value);
        ResetTriggerId = resetTriggerId;
        AuthorNote = NarrativeFlowContractHelpers.Normalize(authorNote);
    }

    public string ChoiceNodeId { get; }
    public DialogueChoiceReofferPolicy ReofferPolicy { get; }
    public AvailabilityMatchKind AvailabilityMatch { get; }
    public IReadOnlyList<AvailabilityPredicateId> AvailabilityPredicateIds { get; }
    public ResetTriggerId? ResetTriggerId { get; }
    public string? AuthorNote { get; }
}

public sealed record AuthoringDialogueMenu
{
    public AuthoringDialogueMenu(
        DialogueMenuId menuId,
        AuthoringQuestId owningQuestId,
        ConversationId conversationId,
        IEnumerable<AuthoringDialogueMenuChoice>? choices = null,
        DialogueMenuOrderBasis orderBasis = DialogueMenuOrderBasis.AuthorDefined,
        string? authorNote = null,
        int order = 0)
    {
        MenuId = menuId ?? throw new ArgumentNullException(nameof(menuId));
        OwningQuestId = owningQuestId
            ?? throw new ArgumentNullException(nameof(owningQuestId));
        ConversationId = conversationId
            ?? throw new ArgumentNullException(nameof(conversationId));
        Choices = new ReadOnlyCollection<AuthoringDialogueMenuChoice>(
            (choices ?? []).ToArray());
        OrderBasis = orderBasis;
        AuthorNote = NarrativeFlowContractHelpers.Normalize(authorNote);
        Order = order;
    }

    public DialogueMenuId MenuId { get; }
    public string MenuNodeId => MenuId.Value;
    public AuthoringQuestId OwningQuestId { get; }
    public ConversationId ConversationId { get; }
    public IReadOnlyList<AuthoringDialogueMenuChoice> Choices { get; }
    public DialogueMenuOrderBasis OrderBasis { get; }
    public string? AuthorNote { get; }
    public int Order { get; }
}

public sealed record NarrativeFlowState
{
    public NarrativeFlowState(
        IEnumerable<AuthoringConversation>? conversations = null,
        IEnumerable<ConversationAvailabilityPredicate>? availabilityPredicates = null,
        IEnumerable<DialogueEffect>? dialogueEffects = null,
        IEnumerable<NarrativeActionIntent>? actionIntents = null,
        IEnumerable<NarrativeSceneIntent>? sceneIntents = null,
        IEnumerable<NarrativeResetTrigger>? resetTriggers = null,
        IEnumerable<AuthoringDialogueMenu>? dialogueMenus = null)
    {
        Conversations = new ReadOnlyCollection<AuthoringConversation>((conversations ?? [])
            .OrderBy(value => value.Order)
            .ThenBy(value => value.ConversationId.Value, StringComparer.Ordinal)
            .ToArray());
        AvailabilityPredicates = NarrativeFlowContractHelpers.ReadOnly(availabilityPredicates, value => value.PredicateId.Value);
        DialogueEffects = NarrativeFlowContractHelpers.ReadOnly(dialogueEffects, value => value.EffectId.Value);
        ActionIntents = NarrativeFlowContractHelpers.ReadOnly(actionIntents, value => value.ActionIntentId.Value);
        SceneIntents = NarrativeFlowContractHelpers.ReadOnly(sceneIntents, value => value.SceneIntentId.Value);
        ResetTriggers = NarrativeFlowContractHelpers.ReadOnly(resetTriggers, value => value.ResetTriggerId.Value);
        DialogueMenus = new ReadOnlyCollection<AuthoringDialogueMenu>(
            (dialogueMenus ?? [])
                .OrderBy(value => value.ConversationId.Value, StringComparer.Ordinal)
                .ThenBy(value => value.Order)
                .ThenBy(value => value.MenuId.Value, StringComparer.Ordinal)
                .ToArray());
    }

    public IReadOnlyList<AuthoringConversation> Conversations { get; }
    public IReadOnlyList<ConversationAvailabilityPredicate> AvailabilityPredicates { get; }
    public IReadOnlyList<DialogueEffect> DialogueEffects { get; }
    public IReadOnlyList<NarrativeActionIntent> ActionIntents { get; }
    public IReadOnlyList<NarrativeSceneIntent> SceneIntents { get; }
    public IReadOnlyList<NarrativeResetTrigger> ResetTriggers { get; }
    public IReadOnlyList<AuthoringDialogueMenu> DialogueMenus { get; }

    public static NarrativeFlowState Empty { get; } = new();
}

internal static class NarrativeFlowContractHelpers
{
    public static IReadOnlyList<T> ReadOnly<T>(
        IEnumerable<T>? values,
        Func<T, string> key) =>
        new ReadOnlyCollection<T>((values ?? [])
            .OrderBy(key, StringComparer.Ordinal)
            .ToArray());

    public static IReadOnlyList<string> OrderedDistinct(IEnumerable<string>? values) =>
        new ReadOnlyCollection<string>((values ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray());

    public static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
