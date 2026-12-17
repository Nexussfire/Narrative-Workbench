using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum SkyrimDialogueMenuOrderStatus
{
    Proven,
    Unproven,
}

public sealed record SkyrimDialogueMenuChoiceProjection
{
    public SkyrimDialogueMenuChoiceProjection(
        string choiceNodeIdentifier,
        int sourceOrdinal,
        string displayLabel,
        string labelSource,
        IEnumerable<string>? behaviorFlags = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(choiceNodeIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(labelSource);
        ChoiceNodeIdentifier = choiceNodeIdentifier.Trim();
        SourceOrdinal = sourceOrdinal;
        DisplayLabel = displayLabel.Trim();
        LabelSource = labelSource.Trim();
        BehaviorFlags = new ReadOnlyCollection<string>(
            (behaviorFlags ?? []).Distinct(StringComparer.Ordinal).ToArray());
    }

    public string ChoiceNodeIdentifier { get; }
    public int SourceOrdinal { get; }
    public string DisplayLabel { get; }
    public string LabelSource { get; }
    public IReadOnlyList<string> BehaviorFlags { get; }
}

public sealed record SkyrimDialogueMenuProjection
{
    public SkyrimDialogueMenuProjection(
        string projectionIdentifier,
        string presenterNodeIdentifier,
        IEnumerable<SkyrimDialogueMenuChoiceProjection> choices,
        SkyrimDialogueMenuOrderStatus orderStatus,
        string completenessMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectionIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(presenterNodeIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(completenessMessage);
        ProjectionIdentifier = projectionIdentifier.Trim();
        PresenterNodeIdentifier = presenterNodeIdentifier.Trim();
        Choices = new ReadOnlyCollection<SkyrimDialogueMenuChoiceProjection>(
            choices?.ToArray()
            ?? throw new ArgumentNullException(nameof(choices)));
        OrderStatus = orderStatus;
        CompletenessMessage = completenessMessage.Trim();
    }

    public string ProjectionIdentifier { get; }
    public string PresenterNodeIdentifier { get; }
    public IReadOnlyList<SkyrimDialogueMenuChoiceProjection> Choices { get; }
    public SkyrimDialogueMenuOrderStatus OrderStatus { get; }
    public string CompletenessMessage { get; }
}
