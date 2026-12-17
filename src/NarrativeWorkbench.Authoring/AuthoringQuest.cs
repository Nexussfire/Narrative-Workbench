using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Authoring;

public enum AuthoringQuestOwnershipState
{
    SourceBackedDraft,
    DraftOwned,
}

public sealed record AuthoringQuest
{
    public AuthoringQuest(
        AuthoringQuestId authoringQuestId,
        AuthoringQuestOrigin origin,
        string? pluginBenchProjectId,
        string? authoringKey,
        string? displayTitle,
        IEnumerable<NarrativeCastMember> castMembers,
        IEnumerable<NarrativeRole> roles,
        IEnumerable<NarrativeBindingSlot> aliasPlans,
        QuestIntentMetadata questIntent,
        IEnumerable<StoryBeat> storyBeats,
        IEnumerable<StoryBeatRelationship> storyBeatRelationships,
        IEnumerable<ObjectiveIntent> objectiveIntents,
        IEnumerable<JournalIntent> journalIntents,
        IEnumerable<NarrativeRequirement> narrativeRequirements,
        IEnumerable<NarrativeBindingRequirement> bindingRequirements,
        IEnumerable<OutcomePlaceholder> outcomePlaceholders,
        NarrativeFlowState narrativeFlow,
        AuthoringDocumentState documentState,
        IEnumerable<AuthoringValidationIssue> validationIssues)
    {
        AuthoringQuestId = authoringQuestId
            ?? throw new ArgumentNullException(nameof(authoringQuestId));
        Origin = origin;
        PluginBenchProjectId = Normalize(pluginBenchProjectId);
        AuthoringKey = Normalize(authoringKey);
        DisplayTitle = Normalize(displayTitle);
        CastMembers = ReadOnly(castMembers, value => value.CastMemberId.Value);
        Roles = ReadOnly(roles, value => value.RoleId.Value);
        AliasPlans = ReadOnly(aliasPlans, value => value.AliasId.Value);
        QuestIntent = questIntent ?? throw new ArgumentNullException(nameof(questIntent));
        StoryBeats = ReadOnly(storyBeats, value => value.StoryBeatId.Value);
        StoryBeatRelationships = Array.AsReadOnly(storyBeatRelationships.ToArray());
        ObjectiveIntents = ReadOnly(objectiveIntents, value => value.ObjectiveId.Value);
        JournalIntents = ReadOnly(journalIntents, value => value.JournalIntentId.Value);
        NarrativeRequirements = ReadOnly(narrativeRequirements, value => value.RequirementId.Value);
        BindingRequirements = ReadOnly(bindingRequirements, value => value.BindingRequirementId.Value);
        OutcomePlaceholders = ReadOnly(outcomePlaceholders, value => value.OutcomeId.Value);
        NarrativeFlow = narrativeFlow ?? throw new ArgumentNullException(nameof(narrativeFlow));
        DocumentState = documentState;
        ValidationIssues = Array.AsReadOnly(
            (validationIssues ?? throw new ArgumentNullException(
                nameof(validationIssues))).ToArray());
    }

    public AuthoringQuestId AuthoringQuestId { get; }

    public AuthoringQuestOrigin Origin { get; }

    public string? PluginBenchProjectId { get; }

    public string? AuthoringKey { get; }

    public string? DisplayTitle { get; }

    public IReadOnlyList<NarrativeCastMember> CastMembers { get; }

    public IReadOnlyList<NarrativeRole> Roles { get; }

    public IReadOnlyList<NarrativeBindingSlot> AliasPlans { get; }
    public QuestIntentMetadata QuestIntent { get; }
    public IReadOnlyList<StoryBeat> StoryBeats { get; }
    public IReadOnlyList<StoryBeatRelationship> StoryBeatRelationships { get; }
    public IReadOnlyList<ObjectiveIntent> ObjectiveIntents { get; }
    public IReadOnlyList<JournalIntent> JournalIntents { get; }
    public IReadOnlyList<NarrativeRequirement> NarrativeRequirements { get; }
    public IReadOnlyList<NarrativeBindingRequirement> BindingRequirements { get; }
    public IReadOnlyList<OutcomePlaceholder> OutcomePlaceholders { get; }
    public NarrativeFlowState NarrativeFlow { get; }

    public AuthoringDocumentState DocumentState { get; }

    public IReadOnlyList<AuthoringValidationIssue> ValidationIssues { get; }

    public AuthoringQuestOwnershipState OwnershipState =>
        Origin == AuthoringQuestOrigin.NewQuest
            ? AuthoringQuestOwnershipState.DraftOwned
            : AuthoringQuestOwnershipState.SourceBackedDraft;

    private static IReadOnlyList<T> ReadOnly<T>(
        IEnumerable<T> values,
        Func<T, string> keySelector)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new ReadOnlyCollection<T>(values
            .OrderBy(keySelector, StringComparer.Ordinal)
            .ToArray());
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
