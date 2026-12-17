using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimQuestTopologyCompleteness
{
    public SkyrimQuestTopologyCompleteness(
        bool isComplete,
        string relationshipScope,
        IEnumerable<string> limitations)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relationshipScope);
        ArgumentNullException.ThrowIfNull(limitations);

        IsComplete = isComplete;
        RelationshipScope = relationshipScope;
        Limitations = Array.AsReadOnly(limitations.ToArray());
    }

    public bool IsComplete { get; }

    public string RelationshipScope { get; }

    public IReadOnlyList<string> Limitations { get; }
}
