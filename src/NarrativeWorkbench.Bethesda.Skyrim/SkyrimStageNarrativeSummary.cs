namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum StageNarrativeItemKind
{
    EntryReason,
    DialogueEntry,
    NpcResponse,
    PlayerChoice,
    ConditionGroup,
    Scene,
    ObjectiveOrJournal,
    ScriptOrFragment,
    ContinueDialogue,
    EndConversation,
    StageTransition,
    QuestTransition,
    TopicLink,
    Unresolved,
}

public enum StageNarrativeAssociationKind
{
    RequiresExactStage,
    RequiresStageRange,
    EntersStage,
    LeavesStage,
    SetsStage,
    CompletesStage,
    ActiveWhileStage,
    ReferencesStage,
    StageIndependent,
    Ambiguous,
    Unresolved,
}

public enum StageRelationshipConfidence
{
    Proven,
    StronglyDerived,
    Partial,
    Ambiguous,
    Unresolved,
}

public enum SkyrimDialoguePurpose
{
    QuestOpening,
    Greeting,
    PlayerInitiatedTopic,
    BanterOrMiscellaneous,
    BlockingTopic,
    ReturnTopic,
    SceneDialogue,
    TurnInDialogue,
    CompletionDialogue,
    AmbientOrConditionalTopic,
    UnknownOrUnclassified,
}

public sealed record StageConditionSummary(
    string Title,
    string Meaning,
    StageNarrativeAssociationKind StageRole,
    StageRelationshipConfidence Confidence,
    string SourceIdentity);

public sealed record StageNarrativeItem
{
    public StageNarrativeItem(
        StageNarrativeItemKind kind,
        string title,
        string summary,
        StageNarrativeAssociationKind associationKind,
        StageRelationshipConfidence confidence,
        string evidence,
        string? navigationTargetNodeIdentifier = null,
        string? pathLabel = null,
        SkyrimDialoguePurpose dialoguePurpose =
            SkyrimDialoguePurpose.UnknownOrUnclassified,
        IEnumerable<StageConditionSummary>? conditions = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        ArgumentException.ThrowIfNullOrWhiteSpace(evidence);
        Kind = kind;
        Title = title.Trim();
        Summary = summary.Trim();
        AssociationKind = associationKind;
        Confidence = confidence;
        Evidence = evidence.Trim();
        NavigationTargetNodeIdentifier = Clean(
            navigationTargetNodeIdentifier);
        PathLabel = Clean(pathLabel);
        DialoguePurpose = dialoguePurpose;
        Conditions = Array.AsReadOnly((conditions ?? []).ToArray());
    }

    public StageNarrativeItemKind Kind { get; }

    public string Title { get; }

    public string Summary { get; }

    public StageNarrativeAssociationKind AssociationKind { get; }

    public StageRelationshipConfidence Confidence { get; }

    public string Evidence { get; }

    public string? NavigationTargetNodeIdentifier { get; }

    public string? PathLabel { get; }

    public SkyrimDialoguePurpose DialoguePurpose { get; }

    public IReadOnlyList<StageConditionSummary> Conditions { get; }

    public bool CanNavigate => NavigationTargetNodeIdentifier is not null;

    public string DisplayText => $"{Title} - {Summary}";

    public string ContextText => string.Join(
        " | ",
        new[]
        {
            PathLabel,
            AssociationKind.ToString(),
            Confidence.ToString(),
        }.Where(value => !string.IsNullOrWhiteSpace(value)));

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record StageSummaryDiagnostic(
    QuestReadDiagnosticSeverity Severity,
    string Message,
    string? NavigationTargetNodeIdentifier = null);

public sealed class StageNarrativeSummary
{
    public StageNarrativeSummary(
        string questSourceIdentifier,
        int stageNumber,
        string? stageNameOrLogText,
        string stageSourceIdentifier,
        bool isSourceComplete,
        IEnumerable<StageNarrativeItem> entries,
        IEnumerable<StageNarrativeItem> activeContent,
        IEnumerable<StageNarrativeItem> relatedStageIndependentContent,
        IEnumerable<StageNarrativeItem> outcomes,
        IEnumerable<StageSummaryDiagnostic> diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questSourceIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(stageSourceIdentifier);
        QuestSourceIdentifier = questSourceIdentifier;
        StageNumber = stageNumber;
        StageNameOrLogText = string.IsNullOrWhiteSpace(stageNameOrLogText)
            ? null
            : stageNameOrLogText.Trim();
        StageSourceIdentifier = stageSourceIdentifier;
        IsSourceComplete = isSourceComplete;
        Entries = ReadOnly(entries);
        ActiveContent = ReadOnly(activeContent);
        RelatedStageIndependentContent = ReadOnly(
            relatedStageIndependentContent);
        Outcomes = ReadOnly(outcomes);
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
    }

    public string QuestSourceIdentifier { get; }

    public int StageNumber { get; }

    public string? StageNameOrLogText { get; }

    public string StageSourceIdentifier { get; }

    public bool IsSourceComplete { get; }

    public IReadOnlyList<StageNarrativeItem> Entries { get; }

    public IReadOnlyList<StageNarrativeItem> ActiveContent { get; }

    public IReadOnlyList<StageNarrativeItem>
        RelatedStageIndependentContent { get; }

    public IReadOnlyList<StageNarrativeItem> Outcomes { get; }

    public IReadOnlyList<StageSummaryDiagnostic> Diagnostics { get; }

    public int ConditionCount => ActiveContent.Sum(item =>
        item.Conditions.Count);

    private static IReadOnlyList<StageNarrativeItem> ReadOnly(
        IEnumerable<StageNarrativeItem> items) =>
        Array.AsReadOnly(items.ToArray());
}
