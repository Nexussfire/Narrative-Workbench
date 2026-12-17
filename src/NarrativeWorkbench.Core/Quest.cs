namespace NarrativeWorkbench.Core;

public sealed record Quest
{
    public Quest(
        string sourceIdentifier,
        string? editorId,
        string? displayName,
        IEnumerable<QuestStage> stages)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        ArgumentNullException.ThrowIfNull(stages);

        SourceIdentifier = sourceIdentifier;
        EditorId = editorId;
        DisplayName = displayName;
        Stages = Array.AsReadOnly(stages.ToArray());
    }

    public string SourceIdentifier { get; }

    public string? EditorId { get; }

    public string? DisplayName { get; }

    public IReadOnlyList<QuestStage> Stages { get; }
}
