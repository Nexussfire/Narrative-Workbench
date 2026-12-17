namespace NarrativeWorkbench.App.Wpf;

public sealed record QuestStageFocusOption
{
    private QuestStageFocusOption(
        int? stageNumber,
        string displayLabel,
        IReadOnlySet<string> contextNodeIdentifiers)
    {
        StageNumber = stageNumber;
        DisplayLabel = displayLabel;
        ContextNodeIdentifiers = contextNodeIdentifiers;
    }

    public static QuestStageFocusOption AllStages { get; } =
        new(null, "Quest Stage: All", new HashSet<string>());

    public static QuestStageFocusOption Create(
        int stageNumber,
        IEnumerable<string> contextNodeIdentifiers)
    {
        ArgumentNullException.ThrowIfNull(contextNodeIdentifiers);
        return new QuestStageFocusOption(
            stageNumber,
            $"Quest Stage: {stageNumber}",
            contextNodeIdentifiers.ToHashSet(StringComparer.Ordinal));
    }

    public int? StageNumber { get; }

    public string DisplayLabel { get; }

    internal IReadOnlySet<string> ContextNodeIdentifiers { get; }

    public bool IsAllStages => StageNumber is null;

    public override string ToString() => DisplayLabel;
}
