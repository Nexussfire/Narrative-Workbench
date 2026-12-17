using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimNarrativeProjection
{
    private readonly IReadOnlyDictionary<string, SkyrimNarrativeNode> _nodesById;

    public SkyrimNarrativeProjection(
        string questSourceIdentifier,
        IEnumerable<SkyrimNarrativeNode> nodes,
        IEnumerable<SkyrimNarrativeConnection> connections,
        IEnumerable<SkyrimNarrativeProjectionDiagnostic> diagnostics,
        bool isComplete,
        IEnumerable<SkyrimDialogueMenuProjection>? dialogueMenus = null,
        SkyrimNarrativeConversationContext? conversationContext = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questSourceIdentifier);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(diagnostics);

        QuestSourceIdentifier = questSourceIdentifier;
        Nodes = Array.AsReadOnly(nodes.ToArray());
        Connections = Array.AsReadOnly(connections.ToArray());
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        IsComplete = isComplete;
        DialogueMenus = Array.AsReadOnly((dialogueMenus ?? []).ToArray());
        ConversationContext = conversationContext
            ?? SkyrimNarrativeConversationContext.Empty;
        _nodesById = new ReadOnlyDictionary<string, SkyrimNarrativeNode>(
            Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                StringComparer.Ordinal));

        var missingEndpoint = Connections.FirstOrDefault(connection =>
            !_nodesById.ContainsKey(connection.SourceNodeIdentifier)
            || !_nodesById.ContainsKey(connection.TargetNodeIdentifier));
        if (missingEndpoint is not null)
        {
            throw new ArgumentException(
                "Every narrative connection endpoint must exist in the projection.",
                nameof(connections));
        }
    }

    public string QuestSourceIdentifier { get; }

    public IReadOnlyList<SkyrimNarrativeNode> Nodes { get; }

    public IReadOnlyList<SkyrimNarrativeConnection> Connections { get; }

    public IReadOnlyList<SkyrimNarrativeProjectionDiagnostic> Diagnostics { get; }

    public bool IsComplete { get; }

    public IReadOnlyList<SkyrimDialogueMenuProjection> DialogueMenus { get; }

    public SkyrimNarrativeConversationContext ConversationContext { get; }

    public SkyrimNarrativeNode? FindNode(string projectionIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectionIdentifier);
        return _nodesById.GetValueOrDefault(projectionIdentifier);
    }
}
