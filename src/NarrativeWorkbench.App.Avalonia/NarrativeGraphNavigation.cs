using Avalonia;
using NarrativeWorkbench.GraphLayout;

namespace NarrativeWorkbench.App.Avalonia;

public enum NarrativeGraphFocusCategory
{
    Dialogue,
    Condition,
    Scene,
    Script,
    Unresolved,
}

public sealed record NarrativeGraphQuestStageFocusOption(
    int? StageNumber,
    string DisplayLabel)
{
    public static NarrativeGraphQuestStageFocusOption AllStages { get; } =
        new(null, "Quest Stage: All");

    public bool IsAllStages => StageNumber is null;
}

internal static class NarrativeGraphLayoutAdapter
{
    public static NarrativeGraphLayoutMode Recommend(
        IReadOnlyList<NarrativeGraphNodeViewModel> nodes,
        IReadOnlyList<NarrativeGraphConnectionViewModel> connections) =>
        NarrativeGraphLayoutService.Recommend(CreateRequest(nodes, connections));

    public static void Apply(
        IReadOnlyList<NarrativeGraphNodeViewModel> nodes,
        IReadOnlyList<NarrativeGraphConnectionViewModel> connections,
        NarrativeGraphLayoutMode mode)
    {
        var positions = NarrativeGraphLayoutService.Create(
            CreateRequest(nodes, connections),
            mode);
        foreach (var node in nodes)
        {
            if (positions.TryGetValue(node.Id, out var position))
            {
                node.Location = new Point(position.X, position.Y);
            }
        }
    }

    private static NarrativeGraphLayoutRequest CreateRequest(
        IReadOnlyList<NarrativeGraphNodeViewModel> nodes,
        IReadOnlyList<NarrativeGraphConnectionViewModel> connections) =>
        new(
            nodes.Select(node => new NarrativeGraphLayoutNode(
                node.Id,
                node.NodeKind == NarrativeGraphNodeKind.Condition
                    ? NarrativeGraphLayoutNodeKind.Condition
                    : NarrativeGraphLayoutNodeKind.Content,
                string.Join(
                    Environment.NewLine,
                    new[] { node.Title, node.PathLabel }
                        .Where(value => !string.IsNullOrWhiteSpace(value))),
                node.OrderKey)),
            connections
                .Where(connection => connection.Kind is
                    NarrativeGraphConnectionKind.Flow or
                    NarrativeGraphConnectionKind.Gate)
                .Select(connection => new NarrativeGraphLayoutEdge(
                    connection.SourceNodeId,
                    connection.TargetNodeId,
                    connection.Kind == NarrativeGraphConnectionKind.Gate
                        ? NarrativeGraphLayoutEdgeKind.Gate
                        : NarrativeGraphLayoutEdgeKind.Flow)));
}
