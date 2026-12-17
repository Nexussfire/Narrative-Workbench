using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimQuestProgress
{
    public SkyrimQuestProgress(
        string questSourceIdentifier,
        IEnumerable<SkyrimSourceQuestStage> stages,
        IEnumerable<SkyrimSourceQuestObjective> objectives,
        IEnumerable<QuestReadDiagnostic> diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questSourceIdentifier);
        ArgumentNullException.ThrowIfNull(stages);
        ArgumentNullException.ThrowIfNull(objectives);
        ArgumentNullException.ThrowIfNull(diagnostics);

        QuestSourceIdentifier = questSourceIdentifier;
        Stages = Array.AsReadOnly(stages.ToArray());
        Objectives = Array.AsReadOnly(objectives.ToArray());
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
    }

    public string QuestSourceIdentifier { get; }

    public IReadOnlyList<SkyrimSourceQuestStage> Stages { get; }

    public IReadOnlyList<SkyrimSourceQuestObjective> Objectives { get; }

    public IReadOnlyList<QuestReadDiagnostic> Diagnostics { get; }
}

public sealed record SkyrimSourceQuestStage
{
    public SkyrimSourceQuestStage(
        string sourceIdentifier,
        int stageNumber,
        string flags,
        IEnumerable<SkyrimSourceQuestLogEntry> logEntries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        ArgumentNullException.ThrowIfNull(logEntries);

        SourceIdentifier = sourceIdentifier;
        StageNumber = stageNumber;
        Flags = flags;
        LogEntries = Array.AsReadOnly(logEntries.ToArray());
    }

    public string SourceIdentifier { get; }

    public int StageNumber { get; }

    public string Flags { get; }

    public IReadOnlyList<SkyrimSourceQuestLogEntry> LogEntries { get; }
}

public sealed record SkyrimSourceQuestLogEntry
{
    public SkyrimSourceQuestLogEntry(
        string sourceIdentifier,
        int sourceOrder,
        string? text,
        SkyrimLocalizationState localizationState,
        string flags,
        string? nextQuestIdentity,
        string? nextQuestDisplay,
        string nextQuestResolutionState,
        bool hasScriptOrFragment,
        IEnumerable<string> fragmentFields,
        IEnumerable<SkyrimSourceProgressCondition> conditions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        ArgumentNullException.ThrowIfNull(fragmentFields);
        ArgumentNullException.ThrowIfNull(conditions);

        SourceIdentifier = sourceIdentifier;
        SourceOrder = sourceOrder;
        Text = text;
        LocalizationState = localizationState;
        Flags = flags;
        NextQuestIdentity = nextQuestIdentity;
        NextQuestDisplay = nextQuestDisplay;
        NextQuestResolutionState = nextQuestResolutionState;
        HasScriptOrFragment = hasScriptOrFragment;
        FragmentFields = Array.AsReadOnly(fragmentFields.ToArray());
        Conditions = Array.AsReadOnly(conditions.ToArray());
    }

    public string SourceIdentifier { get; }

    public int SourceOrder { get; }

    public string? Text { get; }

    public SkyrimLocalizationState LocalizationState { get; }

    public string Flags { get; }

    public string? NextQuestIdentity { get; }

    public string? NextQuestDisplay { get; }

    public string NextQuestResolutionState { get; }

    public bool HasScriptOrFragment { get; }

    public IReadOnlyList<string> FragmentFields { get; }

    public string FragmentSummary => FragmentFields.Count == 0
        ? "None"
        : string.Join(", ", FragmentFields);

    public IReadOnlyList<SkyrimSourceProgressCondition> Conditions { get; }
}

public sealed record SkyrimSourceQuestObjective
{
    public SkyrimSourceQuestObjective(
        string sourceIdentifier,
        int objectiveIndex,
        bool orWithPrevious,
        string? displayText,
        SkyrimLocalizationState localizationState,
        IEnumerable<SkyrimSourceQuestObjectiveTarget> targets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        ArgumentNullException.ThrowIfNull(targets);

        SourceIdentifier = sourceIdentifier;
        ObjectiveIndex = objectiveIndex;
        OrWithPrevious = orWithPrevious;
        DisplayText = displayText;
        LocalizationState = localizationState;
        Targets = Array.AsReadOnly(targets.ToArray());
    }

    public string SourceIdentifier { get; }

    public int ObjectiveIndex { get; }

    public bool OrWithPrevious { get; }

    public string? DisplayText { get; }

    public SkyrimLocalizationState LocalizationState { get; }

    public IReadOnlyList<SkyrimSourceQuestObjectiveTarget> Targets { get; }
}

public sealed record SkyrimSourceQuestObjectiveTarget
{
    public SkyrimSourceQuestObjectiveTarget(
        string sourceIdentifier,
        int sourceOrder,
        int aliasId,
        string aliasDisplay,
        bool aliasResolved,
        string flags,
        IEnumerable<SkyrimSourceProgressCondition> conditions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(aliasDisplay);
        ArgumentNullException.ThrowIfNull(conditions);

        SourceIdentifier = sourceIdentifier;
        SourceOrder = sourceOrder;
        AliasId = aliasId;
        AliasDisplay = aliasDisplay;
        AliasResolved = aliasResolved;
        Flags = flags;
        Conditions = Array.AsReadOnly(conditions.ToArray());
    }

    public string SourceIdentifier { get; }

    public int SourceOrder { get; }

    public int AliasId { get; }

    public string AliasDisplay { get; }

    public bool AliasResolved { get; }

    public string Flags { get; }

    public IReadOnlyList<SkyrimSourceProgressCondition> Conditions { get; }
}

public sealed record SkyrimSourceProgressCondition
{
    public SkyrimSourceProgressCondition(
        string sourceIdentifier,
        int sourceOrder,
        string displayLabel,
        IReadOnlyDictionary<string, string> metadata)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);
        ArgumentNullException.ThrowIfNull(metadata);

        SourceIdentifier = sourceIdentifier;
        SourceOrder = sourceOrder;
        DisplayLabel = displayLabel;
        Metadata = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(metadata, StringComparer.Ordinal));
    }

    public string SourceIdentifier { get; }

    public int SourceOrder { get; }

    public string DisplayLabel { get; }

    public IReadOnlyDictionary<string, string> Metadata { get; }
}
