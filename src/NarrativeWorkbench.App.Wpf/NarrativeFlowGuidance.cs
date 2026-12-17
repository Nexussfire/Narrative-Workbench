using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.App.Wpf;

public interface INarrativeFlowChoice
{
    string Label { get; }
    string Description { get; }
    string LongHelpText { get; }
}

public sealed record NarrativeFlowChoice<T>(
    T Value,
    string Label,
    string Description,
    string? HelpText = null) : INarrativeFlowChoice
{
    public string LongHelpText => HelpText ?? Description;

    public override string ToString() => Label;
}

public sealed record NarrativeFlowContextPresentation(
    bool ShowPlacementStoryBeat,
    bool ShowCustomPlacement,
    bool ShowOccurrenceStoryBeat,
    bool ShowResetDescription)
{
    public static NarrativeFlowContextPresentation For(
        DialoguePlacementKind placement,
        DialogueOccurrence occurrence) => new(
            placement is DialoguePlacementKind.BeforeBeat
                or DialoguePlacementKind.DuringBeat
                or DialoguePlacementKind.AfterBeat,
            placement == DialoguePlacementKind.CustomOrUndecided,
            occurrence == DialogueOccurrence.OncePerBeat,
            occurrence == DialogueOccurrence.RepeatableAfterNarrativeReset);
}

public enum NarrativeFlowNextStepKind
{
    CreateConversation,
    CreateDialogueNodes,
    AttachUngroupedNodes,
    ReviewConversation,
}

public sealed record NarrativeFlowNextStep(
    NarrativeFlowNextStepKind Kind,
    string Message);

public static class NarrativeFlowDisplayText
{
    public static IReadOnlyList<NarrativeFlowChoice<DialoguePlacementKind>> Placements { get; } =
    [
        new(DialoguePlacementKind.BeforeBeat, "Before a story beat", "Available before a specific authored story beat begins."),
        new(DialoguePlacementKind.DuringBeat, "During a story beat", "Belongs to the active portion of a specific authored story beat."),
        new(DialoguePlacementKind.AfterBeat, "After a story beat", "Available after a specific authored story beat is completed."),
        new(DialoguePlacementKind.AtQuestCompletion, "At quest completion", "Placed at the authored completion of the quest."),
        new(DialoguePlacementKind.PersistentAmbient, "Persistent / ambient", "May recur while its availability conditions remain true."),
        new(DialoguePlacementKind.CustomOrUndecided, "Custom / undecided", "Record an author-facing placement description without inventing engine behavior."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<DialogueNecessity>> Necessities { get; } =
    [
        new(DialogueNecessity.Required, "Required", "The intended narrative path depends on this conversation occurring."),
        new(DialogueNecessity.Gate, "Gate", "This conversation controls whether a later path or action becomes available."),
        new(DialogueNecessity.Optional, "Optional", "Adds context or character without being required for progression."),
        new(DialogueNecessity.Alternative, "Alternative", "One of multiple valid ways through the same narrative point."),
        new(DialogueNecessity.Reactive, "Reactive", "Responds to something that happened but does not itself drive progression."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<DialogueOccurrence>> Occurrences { get; } =
    [
        new(DialogueOccurrence.Once, "Once", "Intended to occur only once."),
        new(DialogueOccurrence.OncePerBeat, "Once per story beat", "May occur once within the selected authored story beat."),
        new(DialogueOccurrence.RepeatableWhileAvailable, "Repeatable while available", "May repeat whenever its availability requirements continue to pass."),
        new(DialogueOccurrence.RepeatableAfterNarrativeReset, "Repeatable after narrative reset", "May repeat after a future narrative reset described by the author."),
        new(DialogueOccurrence.Unspecified, "Unspecified", "No occurrence rule has been decided yet."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<AvailabilityMatchKind>> AvailabilityMatches { get; } =
    [
        new(AvailabilityMatchKind.AllOf, "All conditions", "Every availability predicate in this group must pass."),
        new(AvailabilityMatchKind.AnyOf, "Any condition", "At least one availability predicate in this group must pass."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<DialogueChoiceReofferPolicy>> ChoiceReofferPolicies { get; } =
    [
        new(DialogueChoiceReofferPolicy.Unspecified, "Unspecified", "No reuse behavior has been decided yet."),
        new(DialogueChoiceReofferPolicy.RemainAvailable, "Remain available", "The choice remains selectable after it has been selected."),
        new(DialogueChoiceReofferPolicy.HideAfterSelection, "Hide after selection", "The choice is hidden after it has been selected."),
        new(DialogueChoiceReofferPolicy.DisableAfterSelection, "Disable after selection", "The choice remains visible but unavailable after selection."),
        new(DialogueChoiceReofferPolicy.ReofferAfterReset, "Reoffer after reset", "The choice becomes available again only after the selected authored reset trigger."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<AvailabilityPredicateKind>> PredicateKinds { get; } =
    [
        new(AvailabilityPredicateKind.NarrativeRequirement, "Narrative requirement", "References a structured requirement owned by this authoring document."),
        new(AvailabilityPredicateKind.StoryBeatState, "Story beat state", "Checks the authored progress state of a story beat."),
        new(AvailabilityPredicateKind.ObjectiveState, "Objective state", "Checks the authored state of an objective."),
        new(AvailabilityPredicateKind.OutcomeState, "Outcome state", "Checks whether an authored outcome is exposed or selected."),
        new(AvailabilityPredicateKind.CastMemberPresent, "Cast member present", "Requires a specific authored cast member to participate or be present."),
        new(AvailabilityPredicateKind.RolePresent, "Narrative role present", "Requires an authored narrative role without assuming a particular Skyrim alias."),
        new(AvailabilityPredicateKind.PriorConversationSatisfied, "Prior conversation satisfied", "Requires another authored conversation's satisfaction rule to be met."),
        new(AvailabilityPredicateKind.DialogueChoiceSelected, "Dialogue choice selected", "Requires a specific authored player-choice node to have been selected."),
        new(AvailabilityPredicateKind.AuthoredConditionNode, "Authored condition node", "References a structured condition node already owned by this document."),
        new(AvailabilityPredicateKind.AdapterCapability, "Adapter capability", "Records a dependency on an engine-adapter capability without claiming it is currently exportable."),
        new(AvailabilityPredicateKind.ImportedSourceEvidence, "Imported source evidence", "Retains immutable source evidence that influences availability."),
        new(AvailabilityPredicateKind.UnresolvedIntent, "Unresolved intent", "Preserves an availability idea that is not yet represented by a supported structured predicate."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<ConversationSatisfactionKind>> SatisfactionKinds { get; } =
    [
        new(ConversationSatisfactionKind.CompletionNodeReached, "Completion node reached", "The conversation is fulfilled when a specified dialogue node is reached."),
        new(ConversationSatisfactionKind.DialogueChoiceSelected, "Dialogue choice selected", "The conversation is fulfilled when a specified player choice is selected."),
        new(ConversationSatisfactionKind.DialogueEffectExecuted, "Dialogue effect completed", "The conversation is fulfilled when a specified declarative dialogue effect occurs."),
        new(ConversationSatisfactionKind.NarrativeRequirementSatisfied, "Narrative requirement satisfied", "The conversation is fulfilled when a specified authoring requirement is satisfied."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<DialogueEffectKind>> EffectKinds { get; } =
    [
        new(DialogueEffectKind.SatisfyRequirement, "Satisfy requirement", "Marks an authored narrative requirement as satisfied."),
        new(DialogueEffectKind.RequestObjectiveState, "Request objective state", "Requests a structured objective-state change; it does not choose an engine implementation."),
        new(DialogueEffectKind.ExposeOutcome, "Expose outcome", "Makes an authored outcome available for later selection."),
        new(DialogueEffectKind.SelectOutcome, "Select outcome", "Selects a specific authored outcome."),
        new(DialogueEffectKind.MakeStoryBeatAvailable, "Make story beat available", "Makes an authored story beat available to the narrative flow."),
        new(DialogueEffectKind.SatisfyAlternativePath, "Satisfy alternative path", "Marks one authored alternative path as fulfilled."),
        new(DialogueEffectKind.MakeConversationAvailable, "Make conversation available", "Makes another authored conversation available."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<DialogueEffectTargetKind>> EffectTargetKinds { get; } =
    [
        new(DialogueEffectTargetKind.NarrativeRequirement, "Narrative requirement", "Target a stable NarrativeRequirementId."),
        new(DialogueEffectTargetKind.Objective, "Objective", "Target a stable ObjectiveId."),
        new(DialogueEffectTargetKind.Outcome, "Outcome", "Target a stable OutcomeId."),
        new(DialogueEffectTargetKind.StoryBeat, "Story beat", "Target a stable StoryBeatId."),
        new(DialogueEffectTargetKind.Conversation, "Conversation", "Target a stable ConversationId."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<AuthoringTerminalKind>> TerminalKinds { get; } =
    [
        new(AuthoringTerminalKind.Unspecified, "Unspecified", "No terminal behavior is asserted."),
        new(AuthoringTerminalKind.EndDialogue, "End dialogue", "Author intent says this node ends the current dialogue path."),
        new(AuthoringTerminalKind.ReturnOrExit, "Return or exit", "Author intent says this node returns to another context or exits; no Bethesda link is fabricated."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<NarrativeAlignment>> Alignments { get; } =
    [
        new(NarrativeAlignment.Unspecified, "Unspecified", "No narrative alignment has been assigned."),
        new(NarrativeAlignment.Protagonist, "Protagonist", "Generally supports the player's intended narrative path."),
        new(NarrativeAlignment.Neutral, "Neutral", "Is not inherently aligned with or opposed to the intended path."),
        new(NarrativeAlignment.Antagonist, "Antagonist", "Generally opposes the player's intended narrative path."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<NarrativeRoleKind>> RoleKinds { get; } =
    [
        new(NarrativeRoleKind.QuestGiver, "Quest giver", "Introduces or offers the quest."),
        new(NarrativeRoleKind.Ally, "Ally", "Supports the protagonist's intended path."),
        new(NarrativeRoleKind.Target, "Target", "Is the subject of a quest action or investigation."),
        new(NarrativeRoleKind.Opponent, "Opponent", "Opposes the protagonist during the quest."),
        new(NarrativeRoleKind.Witness, "Witness", "Provides witnessed information or testimony."),
        new(NarrativeRoleKind.Beneficiary, "Beneficiary", "Benefits from the quest outcome."),
        new(NarrativeRoleKind.Victim, "Victim", "Is harmed or endangered by the quest situation."),
        new(NarrativeRoleKind.Authority, "Authority", "Acts with institutional or social authority."),
        new(NarrativeRoleKind.TurnInParticipant, "Turn-in participant", "Receives the player's completion report or delivery."),
        new(NarrativeRoleKind.PrimarySpeaker, "Primary speaker", "Provides the principal authored dialogue for this context."),
        new(NarrativeRoleKind.SupportingSpeaker, "Supporting speaker", "Provides supporting authored dialogue."),
        new(NarrativeRoleKind.Participant, "Participant", "Participates without a more specific assigned role."),
        new(NarrativeRoleKind.Companion, "Companion", "Accompanies or assists the player."),
        new(NarrativeRoleKind.ObjectiveTarget, "Objective target", "Is referenced by an authored objective intent."),
        new(NarrativeRoleKind.SceneActor, "Scene actor", "Participates in a scene intent; Creation Kit setup remains separate."),
        new(NarrativeRoleKind.ReferenceOnly, "Reference only", "Is referenced for context without becoming an active participant."),
        new(NarrativeRoleKind.Custom, "Custom role", "Uses an author-defined role description."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<OutcomeDirection>> OutcomeDirections { get; } =
    [
        new(OutcomeDirection.Unspecified, "Unspecified", "No outcome direction has been decided."),
        new(OutcomeDirection.Success, "Success", "Represents a successful quest outcome."),
        new(OutcomeDirection.Failure, "Failure", "Represents a failed quest outcome."),
        new(OutcomeDirection.PartialSuccess, "Partial success", "Represents an outcome where only part of the intended goal succeeds."),
        new(OutcomeDirection.BranchOutcome, "Branch outcome", "Represents one distinct outcome among multiple valid branches."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<NarrativeProgressState>> ProgressStates { get; } =
    [
        new(NarrativeProgressState.Planned, "Planned", "Part of the currently intended quest path."),
        new(NarrativeProgressState.Optional, "Optional", "May occur, but the intended quest path does not require it."),
        new(NarrativeProgressState.Terminal, "Terminal", "Represents an authored ending point, not a proven Skyrim terminal record."),
        new(NarrativeProgressState.Deprecated, "Deprecated", "Retained for history but no longer part of the intended path."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<StoryBeatRelationshipKind>> StoryBeatRelationships { get; } =
    [
        new(StoryBeatRelationshipKind.Precedes, "Precedes", "The source story beat comes before the target beat."),
        new(StoryBeatRelationshipKind.BranchesTo, "Branches to", "The source story beat may branch to the target beat."),
        new(StoryBeatRelationshipKind.AlternativeTo, "Alternative to", "The beats are alternative paths through the narrative."),
        new(StoryBeatRelationshipKind.OptionalFrom, "Optional from", "The target is an optional path from the source beat."),
        new(StoryBeatRelationshipKind.ConvergesAt, "Converges at", "The source path joins the target story beat."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<ObjectiveImportance>> ObjectiveImportances { get; } =
    [
        new(ObjectiveImportance.Primary, "Primary", "A primary objective in the intended quest path."),
        new(ObjectiveImportance.Optional, "Optional", "An optional objective that is not required for the intended path."),
    ];

    public static IReadOnlyList<NarrativeFlowChoice<string>> PredicateStates(
        AvailabilityPredicateKind kind) => kind switch
    {
        AvailabilityPredicateKind.StoryBeatState => Choices<StoryBeatPredicateState>(),
        AvailabilityPredicateKind.ObjectiveState => Choices<ObjectivePredicateState>(),
        AvailabilityPredicateKind.OutcomeState => Choices<OutcomePredicateState>(),
        _ => [],
    };

    public static NarrativeFlowNextStep NextStep(
        bool hasConversation,
        int totalDialogueNodeCount,
        int groupedNodeCount,
        int ungroupedNodeCount)
    {
        if (!hasConversation)
            return new(NarrativeFlowNextStepKind.CreateConversation,
                "Next: Select New to create and describe a conversation.");
        if (totalDialogueNodeCount == 0)
            return new(NarrativeFlowNextStepKind.CreateDialogueNodes,
                "Next: Create Dialogue Entry, NPC Response, or Player Choice nodes in Narrative Graph, then return here.");
        if (ungroupedNodeCount > 0)
            return new(NarrativeFlowNextStepKind.AttachUngroupedNodes,
                "Next: Attach the relevant ungrouped dialogue nodes and arrange their proven local order.");
        return new(NarrativeFlowNextStepKind.ReviewConversation,
            groupedNodeCount > 0
                ? "Next: Review local order and intent. Availability, satisfaction, and effects are optional unless the story requires them."
                : "Next: Add dialogue nodes in Narrative Graph, then attach them to this conversation.");
    }

    public static NarrativeFlowChoice<T> Find<T>(
        IReadOnlyList<NarrativeFlowChoice<T>> choices,
        T value) where T : notnull => choices.First(choice =>
            EqualityComparer<T>.Default.Equals(choice.Value, value));

    public static string Label<T>(IReadOnlyList<NarrativeFlowChoice<T>> choices, T value)
        where T : notnull => Find(choices, value).Label;

    public static string Summary(ConversationSatisfaction satisfaction) =>
        $"{Label(SatisfactionKinds, satisfaction.Kind)}: {satisfaction.TargetAuthoringId}";

    public static string Label(object? value) => value switch
    {
        null => string.Empty,
        ConversationSatisfaction satisfaction => Summary(satisfaction),
        NarrativeAlignment item => Label(Alignments, item),
        NarrativeRoleKind item => Label(RoleKinds, item),
        OutcomeDirection item => Label(OutcomeDirections, item),
        NarrativeProgressState item => Label(ProgressStates, item),
        StoryBeatRelationshipKind item => Label(StoryBeatRelationships, item),
        ObjectiveImportance item => Label(ObjectiveImportances, item),
        DialoguePlacementKind item => Label(Placements, item),
        DialogueNecessity item => Label(Necessities, item),
        DialogueOccurrence item => Label(Occurrences, item),
        AvailabilityMatchKind item => Label(AvailabilityMatches, item),
        DialogueChoiceReofferPolicy item => Label(ChoiceReofferPolicies, item),
        AvailabilityPredicateKind item => Label(PredicateKinds, item),
        ConversationSatisfactionKind item => Label(SatisfactionKinds, item),
        DialogueEffectKind item => Label(EffectKinds, item),
        DialogueEffectTargetKind item => Label(EffectTargetKinds, item),
        AuthoringTerminalKind item => Label(TerminalKinds, item),
        AuthoringConditionPreset.SpeakerMatchesQuestAlias => "Speaker matches quest role",
        AuthoringConditionPreset.ActorIdentity => "Actor identity",
        AuthoringConditionPreset.ItemCount => "Item count",
        AuthoringConditionPreset.QuestStage => "Quest stage",
        AuthoringConditionPreset.RelationshipRank => "Relationship rank",
        AuthoringComparisonOperator.Equal => "Equal to",
        AuthoringComparisonOperator.NotEqual => "Not equal to",
        AuthoringComparisonOperator.GreaterThan => "Greater than",
        AuthoringComparisonOperator.GreaterThanOrEqual => "Greater than or equal to",
        AuthoringComparisonOperator.LessThan => "Less than",
        AuthoringComparisonOperator.LessThanOrEqual => "Less than or equal to",
        ConditionRunOnTargetKind.Subject => "Subject",
        ConditionRunOnTargetKind.Target => "Target",
        ConditionRunOnTargetKind.Reference => "Reference",
        ConditionRunOnTargetKind.CombatTarget => "Combat target",
        ConditionRunOnTargetKind.LinkedReference => "Linked reference",
        ConditionRunOnTargetKind.QuestAlias => "Quest alias",
        ConditionRunOnTargetKind.PackageData => "Package data",
        ConditionRunOnTargetKind.EventData => "Event data",
        ConditionRunOnTargetKind.Unknown => "Unknown",
        ConditionLogicOperator.AllOf => "All conditions",
        ConditionLogicOperator.AnyOf => "Any condition",
        SkyrimActorRepresentation.Player => "Player",
        SkyrimActorRepresentation.BaseOnly => "Actor base only",
        SkyrimActorRepresentation.PlacedReference => "Placed reference",
        SkyrimActorRepresentation.UniqueActorConfirmed => "Confirmed unique actor",
        SkyrimActorRepresentation.ExternalIdentity => "External identity",
        SkyrimActorRepresentation.Unresolved => "Unresolved",
        SkyrimActorRepresentation.Unknown => "Unknown",
        SkyrimActorSourceScope.SelectedPlugin => "Selected plugin",
        SkyrimActorSourceScope.DeclaredMaster => "Declared master",
        SkyrimActorSourceScope.EngineCanonical => "Engine-defined",
        NwrefActorRecordKind.ActorBase => "Actor base",
        NwrefActorRecordKind.PlacedReference => "Placed reference",
        NwrefActorRecordKind.Unresolved => "Unresolved",
        NwrefActorUniquenessState.UniqueConfirmed => "Confirmed unique",
        NwrefActorUniquenessState.NotUnique => "Not unique",
        NwrefActorUniquenessState.Unknown => "Unknown",
        INarrativeFlowChoice choice => choice.Label,
        _ => value.ToString() ?? string.Empty,
    };

    private static IReadOnlyList<NarrativeFlowChoice<string>> Choices<T>() where T : struct, Enum =>
        Enum.GetValues<T>().Select(value => new NarrativeFlowChoice<string>(
            value.ToString(), Humanize(value.ToString()), StateDescription(value.ToString()))).ToArray();

    private static string Humanize(string value)
    {
        var result = new System.Text.StringBuilder(value.Length + 8);
        for (var index = 0; index < value.Length; index++)
        {
            if (index > 0 && char.IsUpper(value[index]) && !char.IsUpper(value[index - 1])) result.Append(' ');
            result.Append(index == 0 ? value[index] : char.ToLowerInvariant(value[index]));
        }
        return result.ToString();
    }

    private static string StateDescription(string value) => value switch
    {
        "Available" => "The referenced element is available but has not necessarily begun.",
        "Entered" => "The referenced story beat has been entered.",
        "Active" => "The referenced objective is active.",
        "Completed" => "The referenced element is completed.",
        "NotCompleted" => "The referenced story beat is not completed.",
        "Failed" => "The referenced objective has failed.",
        "Exposed" => "The referenced outcome is available for selection.",
        "Selected" => "The referenced outcome has been selected.",
        "NotSelected" => "The referenced outcome has not been selected.",
        _ => "Typed narrative state for the selected predicate.",
    };
}

public sealed record NarrativeFlowStoryBeatChoice(
    StoryBeatId StoryBeatId,
    string DisplayLabel);

public sealed record NarrativeFlowConversationContext(
    DialoguePlacementKind PlacementKind,
    StoryBeatId? PlacementStoryBeatId,
    string? CustomPlacementDescription,
    DialogueOccurrence Occurrence,
    StoryBeatId? OccurrenceStoryBeatId,
    string? ResetDescription)
{
    public static NarrativeFlowConversationContext From(
        AuthoringConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return new(
            conversation.Placement.Kind,
            conversation.Placement.StoryBeatId,
            conversation.Placement.CustomDescription,
            conversation.Occurrence,
            conversation.OccurrenceStoryBeatId,
            conversation.UnresolvedResetDescription);
    }

    public DialoguePlacement ToPlacement() => new(
        PlacementKind,
        PlacementKind is DialoguePlacementKind.BeforeBeat
            or DialoguePlacementKind.DuringBeat
            or DialoguePlacementKind.AfterBeat
                ? PlacementStoryBeatId
                : null,
        PlacementKind == DialoguePlacementKind.CustomOrUndecided
            ? CustomPlacementDescription
            : null);

    public StoryBeatId? ApplicableOccurrenceStoryBeatId =>
        Occurrence == DialogueOccurrence.OncePerBeat
            ? OccurrenceStoryBeatId
            : null;

    public string? ApplicableResetDescription =>
        Occurrence == DialogueOccurrence.RepeatableAfterNarrativeReset
            ? ResetDescription
            : null;
}
