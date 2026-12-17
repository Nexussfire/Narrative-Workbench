using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Authoring;

public sealed record AuthoringNarrativeProjectionNode(
    string NodeId,
    AuthoringNodeKind Kind,
    string DisplayLabel,
    AuthoringPoint Position,
    ConversationId? ConversationId,
    bool IsSourceBacked,
    AuthoringChangeState ChangeState);

public sealed record AuthoringNarrativeProjectionConnection(
    string ConnectionId,
    string SourceNodeId,
    string TargetNodeId,
    ConditionConnectionKind Kind,
    string? Label);

public sealed record AuthoringNarrativeProjectionDiagnostic(
    AuthoringDiagnosticSeverity Severity,
    string Code,
    string Message,
    string? ElementId = null,
    string? ParameterId = null);

public sealed record AuthoringNarrativeProjection
{
    public AuthoringNarrativeProjection(
        AuthoringQuestId questId,
        IEnumerable<AuthoringNarrativeProjectionNode> nodes,
        IEnumerable<AuthoringNarrativeProjectionConnection> connections,
        IEnumerable<string> ungroupedNodeIds,
        IEnumerable<AuthoringNarrativeProjectionDiagnostic> diagnostics)
    {
        QuestId = questId ?? throw new ArgumentNullException(nameof(questId));
        Nodes = ReadOnly(nodes, value => value.NodeId);
        Connections = ReadOnly(connections, value => value.ConnectionId);
        UngroupedNodeIds = new ReadOnlyCollection<string>(ungroupedNodeIds
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray());
        Diagnostics = ReadOnly(diagnostics, value =>
            $"{value.Code}:{value.ElementId}:{value.ParameterId}");
    }

    public AuthoringQuestId QuestId { get; }
    public IReadOnlyList<AuthoringNarrativeProjectionNode> Nodes { get; }
    public IReadOnlyList<AuthoringNarrativeProjectionConnection> Connections { get; }
    public IReadOnlyList<string> UngroupedNodeIds { get; }
    public IReadOnlyList<AuthoringNarrativeProjectionDiagnostic> Diagnostics { get; }
    public bool IsEmpty => Nodes.Count == 0;

    private static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> values, Func<T, string> key)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new ReadOnlyCollection<T>(values.OrderBy(key, StringComparer.Ordinal).ToArray());
    }
}

public sealed class AuthoringNarrativeProjectionService
{
    public AuthoringNarrativeProjection Project(NarrativeAuthoringDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var membership = document.NarrativeFlow.Conversations
            .SelectMany(conversation => conversation.OrderedNodeIds.Select(nodeId =>
                (nodeId, conversation.ConversationId)))
            .GroupBy(value => value.nodeId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(value => value.ConversationId).First(),
                StringComparer.Ordinal);
        var nodes = document.Nodes.Select(node => new AuthoringNarrativeProjectionNode(
            node.AuthoringNodeId,
            node.Kind,
            node.DisplayTitle,
            node.Position,
            membership.GetValueOrDefault(node.AuthoringNodeId),
            node.IsSourceBacked,
            node.ChangeState)).ToArray();
        var nodeIds = nodes.Select(node => node.NodeId).ToHashSet(StringComparer.Ordinal);
        var connections = document.Connections
            .Where(connection => nodeIds.Contains(connection.SourceNodeId)
                && nodeIds.Contains(connection.TargetNodeId))
            .Select(connection => new AuthoringNarrativeProjectionConnection(
                connection.AuthoringConnectionId,
                connection.SourceNodeId,
                connection.TargetNodeId,
                connection.Kind,
                connection.Label))
            .ToArray();
        var ungrouped = nodes.Where(node => node.ConversationId is null)
            .Select(node => node.NodeId)
            .ToArray();
        var diagnostics = document.ValidationIssues.Select(issue =>
            new AuthoringNarrativeProjectionDiagnostic(
                issue.Severity,
                issue.Code,
                issue.Message,
                issue.ElementId,
                issue.ParameterId)).ToList();
        if (ungrouped.Length > 0)
        {
            diagnostics.Add(new AuthoringNarrativeProjectionDiagnostic(
                AuthoringDiagnosticSeverity.Information,
                "NARRATIVE_NODES_UNGROUPED",
                $"{ungrouped.Length} dialogue graph node(s) have no proven authored conversation membership."));
        }
        return new AuthoringNarrativeProjection(
            document.AuthoringQuestId,
            nodes,
            connections,
            ungrouped,
            diagnostics);
    }
}
