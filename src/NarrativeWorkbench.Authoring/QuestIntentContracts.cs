using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Authoring;

public sealed record StoryBeatId : AuthoringEntityId
{
    public StoryBeatId(string value) : base(value, "Story beat") { }
    public static StoryBeatId Create() => new(Guid.NewGuid().ToString("D"));
}

public sealed record ObjectiveIntentId : AuthoringEntityId
{
    public ObjectiveIntentId(string value) : base(value, "Objective intent") { }
    public static ObjectiveIntentId Create() => new(Guid.NewGuid().ToString("D"));
}

public sealed record JournalIntentId : AuthoringEntityId
{
    public JournalIntentId(string value) : base(value, "Journal intent") { }
    public static JournalIntentId Create() => new(Guid.NewGuid().ToString("D"));
}

public sealed record NarrativeRequirementId : AuthoringEntityId
{
    public NarrativeRequirementId(string value) : base(value, "Narrative requirement") { }
    public static NarrativeRequirementId Create() => new(Guid.NewGuid().ToString("D"));
}

public sealed record OutcomePlaceholderId : AuthoringEntityId
{
    public OutcomePlaceholderId(string value) : base(value, "Outcome placeholder") { }
    public static OutcomePlaceholderId Create() => new(Guid.NewGuid().ToString("D"));
}

public sealed record NarrativeBindingRequirementId : AuthoringEntityId
{
    public NarrativeBindingRequirementId(string value) : base(value, "Binding requirement") { }
    public static NarrativeBindingRequirementId Create() => new(Guid.NewGuid().ToString("D"));
}

public abstract record AuthoringEntityId
{
    protected AuthoringEntityId(string value, string subject)
    {
        if (!Guid.TryParse(value, out var parsed))
        {
            throw new ArgumentException($"{subject} IDs must be GUIDs.", nameof(value));
        }

        Value = parsed.ToString("D");
    }

    public string Value { get; }
    public sealed override string ToString() => Value;
}

public enum NarrativeAlignment
{
    Unspecified,
    Protagonist,
    Neutral,
    Antagonist,
}

public enum NarrativeProgressState
{
    Planned,
    Optional,
    Terminal,
    Deprecated,
}

public enum StoryBeatRelationshipKind
{
    Precedes,
    BranchesTo,
    AlternativeTo,
    OptionalFrom,
    ConvergesAt,
}

public enum ObjectiveImportance
{
    Primary,
    Optional,
}

public enum OutcomeDirection
{
    Unspecified,
    Success,
    Failure,
    PartialSuccess,
    BranchOutcome,
}

public sealed record QuestIntentMetadata
{
    public QuestIntentMetadata(
        string? premise = null,
        string? purpose = null,
        string? primaryGoal = null,
        string? synopsis = null,
        string? playerMotivation = null,
        string? authorNotes = null)
    {
        Premise = QuestIntentContractHelpers.Normalize(premise);
        Purpose = QuestIntentContractHelpers.Normalize(purpose);
        PrimaryGoal = QuestIntentContractHelpers.Normalize(primaryGoal);
        Synopsis = QuestIntentContractHelpers.Normalize(synopsis);
        PlayerMotivation = QuestIntentContractHelpers.Normalize(playerMotivation);
        AuthorNotes = QuestIntentContractHelpers.Normalize(authorNotes);
    }

    public string? Premise { get; }
    public string? Purpose { get; }
    public string? PrimaryGoal { get; }
    public string? Synopsis { get; }
    public string? PlayerMotivation { get; }
    public string? AuthorNotes { get; }

    public static QuestIntentMetadata Empty { get; } = new();

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record NarrativeRequirement
{
    public NarrativeRequirement(
        NarrativeRequirementId requirementId,
        AuthoringQuestId owningQuestId,
        string title,
        string? description = null)
    {
        RequirementId = requirementId ?? throw new ArgumentNullException(nameof(requirementId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title.Trim();
        Description = QuestIntentContractHelpers.Normalize(description);
    }

    public NarrativeRequirementId RequirementId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public string Title { get; }
    public string? Description { get; }
}

public sealed record NarrativeBindingRequirement
{
    public NarrativeBindingRequirement(
        NarrativeBindingRequirementId bindingRequirementId,
        AuthoringQuestId owningQuestId,
        string purpose,
        NarrativeCastMemberId? castMemberId = null,
        NarrativeRoleId? roleId = null,
        AuthoringAliasId? aliasId = null)
    {
        BindingRequirementId = bindingRequirementId
            ?? throw new ArgumentNullException(nameof(bindingRequirementId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        if (castMemberId is null && roleId is null && aliasId is null)
        {
            throw new ArgumentException("A binding requirement must reference cast, role, or alias intent.");
        }

        Purpose = purpose.Trim();
        CastMemberId = castMemberId;
        RoleId = roleId;
        AliasId = aliasId;
    }

    public NarrativeBindingRequirementId BindingRequirementId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public string Purpose { get; }
    public NarrativeCastMemberId? CastMemberId { get; }
    public NarrativeRoleId? RoleId { get; }
    public AuthoringAliasId? AliasId { get; }
}

public sealed record StoryBeat
{
    public StoryBeat(
        StoryBeatId storyBeatId,
        AuthoringQuestId owningQuestId,
        string title,
        string? purpose = null,
        NarrativeProgressState progressState = NarrativeProgressState.Planned,
        int presentationOrder = 0,
        IEnumerable<NarrativeBindingRequirementId>? requiredBindingIds = null,
        IEnumerable<ObjectiveIntentId>? objectiveIds = null,
        IEnumerable<JournalIntentId>? journalIntentIds = null,
        IEnumerable<NarrativeRequirementId>? entryRequirementIds = null,
        IEnumerable<NarrativeRequirementId>? completionRequirementIds = null,
        IEnumerable<OutcomePlaceholderId>? outcomeIds = null)
    {
        StoryBeatId = storyBeatId ?? throw new ArgumentNullException(nameof(storyBeatId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (presentationOrder < 0) throw new ArgumentOutOfRangeException(nameof(presentationOrder));
        Title = title.Trim();
        Purpose = QuestIntentContractHelpers.Normalize(purpose);
        ProgressState = progressState;
        PresentationOrder = presentationOrder;
        RequiredBindingIds = QuestIntentContractHelpers.ReadOnly(requiredBindingIds, value => value.Value);
        ObjectiveIds = QuestIntentContractHelpers.ReadOnly(objectiveIds, value => value.Value);
        JournalIntentIds = QuestIntentContractHelpers.ReadOnly(journalIntentIds, value => value.Value);
        EntryRequirementIds = QuestIntentContractHelpers.ReadOnly(entryRequirementIds, value => value.Value);
        CompletionRequirementIds = QuestIntentContractHelpers.ReadOnly(completionRequirementIds, value => value.Value);
        OutcomeIds = QuestIntentContractHelpers.ReadOnly(outcomeIds, value => value.Value);
    }

    public StoryBeatId StoryBeatId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public string Title { get; }
    public string? Purpose { get; }
    public NarrativeProgressState ProgressState { get; }
    public int PresentationOrder { get; }
    public IReadOnlyList<NarrativeBindingRequirementId> RequiredBindingIds { get; }
    public IReadOnlyList<ObjectiveIntentId> ObjectiveIds { get; }
    public IReadOnlyList<JournalIntentId> JournalIntentIds { get; }
    public IReadOnlyList<NarrativeRequirementId> EntryRequirementIds { get; }
    public IReadOnlyList<NarrativeRequirementId> CompletionRequirementIds { get; }
    public IReadOnlyList<OutcomePlaceholderId> OutcomeIds { get; }
}

public sealed record StoryBeatRelationship
{
    public StoryBeatRelationship(StoryBeatId sourceId, StoryBeatRelationshipKind kind, StoryBeatId targetId)
    {
        SourceId = sourceId ?? throw new ArgumentNullException(nameof(sourceId));
        TargetId = targetId ?? throw new ArgumentNullException(nameof(targetId));
        if (sourceId == targetId) throw new ArgumentException("A story beat cannot relate to itself.");
        Kind = kind;
    }

    public StoryBeatId SourceId { get; }
    public StoryBeatRelationshipKind Kind { get; }
    public StoryBeatId TargetId { get; }
}

public sealed record ObjectiveIntent
{
    public ObjectiveIntent(
        ObjectiveIntentId objectiveId,
        AuthoringQuestId owningQuestId,
        string title,
        string? purpose = null,
        ObjectiveImportance importance = ObjectiveImportance.Primary,
        IEnumerable<StoryBeatId>? storyBeatIds = null,
        IEnumerable<NarrativeBindingRequirementId>? requiredBindingIds = null,
        IEnumerable<NarrativeRequirementId>? completionRequirementIds = null)
    {
        ObjectiveId = objectiveId ?? throw new ArgumentNullException(nameof(objectiveId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title.Trim();
        Purpose = QuestIntentContractHelpers.Normalize(purpose);
        Importance = importance;
        StoryBeatIds = QuestIntentContractHelpers.ReadOnly(storyBeatIds, value => value.Value);
        RequiredBindingIds = QuestIntentContractHelpers.ReadOnly(requiredBindingIds, value => value.Value);
        CompletionRequirementIds = QuestIntentContractHelpers.ReadOnly(completionRequirementIds, value => value.Value);
    }

    public ObjectiveIntentId ObjectiveId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public string Title { get; }
    public string? Purpose { get; }
    public ObjectiveImportance Importance { get; }
    public IReadOnlyList<StoryBeatId> StoryBeatIds { get; }
    public IReadOnlyList<NarrativeBindingRequirementId> RequiredBindingIds { get; }
    public IReadOnlyList<NarrativeRequirementId> CompletionRequirementIds { get; }
}

public sealed record JournalIntent
{
    public JournalIntent(
        JournalIntentId journalIntentId,
        AuthoringQuestId owningQuestId,
        string text,
        string? purpose = null,
        IEnumerable<StoryBeatId>? storyBeatIds = null,
        IEnumerable<ObjectiveIntentId>? objectiveIds = null,
        IEnumerable<OutcomePlaceholderId>? outcomeIds = null)
    {
        JournalIntentId = journalIntentId ?? throw new ArgumentNullException(nameof(journalIntentId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        Text = text.Trim();
        Purpose = QuestIntentContractHelpers.Normalize(purpose);
        StoryBeatIds = QuestIntentContractHelpers.ReadOnly(storyBeatIds, value => value.Value);
        ObjectiveIds = QuestIntentContractHelpers.ReadOnly(objectiveIds, value => value.Value);
        OutcomeIds = QuestIntentContractHelpers.ReadOnly(outcomeIds, value => value.Value);
    }

    public JournalIntentId JournalIntentId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public string Text { get; }
    public string? Purpose { get; }
    public IReadOnlyList<StoryBeatId> StoryBeatIds { get; }
    public IReadOnlyList<ObjectiveIntentId> ObjectiveIds { get; }
    public IReadOnlyList<OutcomePlaceholderId> OutcomeIds { get; }
}

public sealed record OutcomePlaceholder
{
    public OutcomePlaceholder(
        OutcomePlaceholderId outcomeId,
        AuthoringQuestId owningQuestId,
        string title,
        OutcomeDirection direction = OutcomeDirection.Unspecified,
        string? description = null,
        IEnumerable<StoryBeatId>? storyBeatIds = null)
    {
        OutcomeId = outcomeId ?? throw new ArgumentNullException(nameof(outcomeId));
        OwningQuestId = owningQuestId ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title.Trim();
        Direction = direction;
        Description = QuestIntentContractHelpers.Normalize(description);
        StoryBeatIds = QuestIntentContractHelpers.ReadOnly(storyBeatIds, value => value.Value);
    }

    public OutcomePlaceholderId OutcomeId { get; }
    public AuthoringQuestId OwningQuestId { get; }
    public string Title { get; }
    public OutcomeDirection Direction { get; }
    public string? Description { get; }
    public IReadOnlyList<StoryBeatId> StoryBeatIds { get; }
}

internal static class QuestIntentContractHelpers
{
    public static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T>? values, Func<T, string> key) =>
        new ReadOnlyCollection<T>((values ?? []).Distinct().OrderBy(key, StringComparer.Ordinal).ToArray());

    public static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
