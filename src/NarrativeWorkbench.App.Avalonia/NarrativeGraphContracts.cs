namespace NarrativeWorkbench.App.Avalonia;

public enum NarrativeGraphNodeKind
{
    DialogueEntry,
    NpcResponse,
    PlayerChoice,
    Condition,
    QuestStage,
    Scene,
    Script,
    Terminal,
    Unresolved,
}

public enum NarrativeGraphConnectionKind
{
    Flow,
    Gate,
    TopicLink,
    Scene,
    Unresolved,
}

public sealed record NarrativeGraphNodeDefinition(
    string Id,
    string Label,
    string Detail,
    NarrativeGraphNodeKind Kind,
    double X,
    double Y,
    string? PathLabel = null,
    string? OrderKey = null,
    string? SourceIdentity = null,
    string SourceState = "Resolved",
    bool IsEntry = false,
    bool IsTerminal = false,
    int? QuestStageNumber = null);

public sealed record NarrativeGraphConnectionDefinition(
    string Id,
    string SourceId,
    string TargetId,
    NarrativeGraphConnectionKind Kind);

public sealed record NarrativeGraphDefinition
{
    public NarrativeGraphDefinition(
        string name,
        IReadOnlyList<NarrativeGraphNodeDefinition> nodes,
        IReadOnlyList<NarrativeGraphConnectionDefinition> connections)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(connections);
        Name = name.Trim();
        Nodes = Array.AsReadOnly(nodes.ToArray());
        Connections = Array.AsReadOnly(connections.ToArray());
    }

    public string Name { get; }

    public IReadOnlyList<NarrativeGraphNodeDefinition> Nodes { get; }

    public IReadOnlyList<NarrativeGraphConnectionDefinition> Connections { get; }
}
