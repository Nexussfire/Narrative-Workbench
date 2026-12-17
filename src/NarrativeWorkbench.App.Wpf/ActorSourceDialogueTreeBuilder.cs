using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public sealed record ActorSourceDialogueTreeItem(
    string Identifier,
    string Label,
    string Kind,
    string SourceDisplay,
    IReadOnlyList<ActorSourceDialogueTreeItem> Children)
{
    public string Header => $"{Kind}: {Label}";
}

public static class ActorSourceDialogueTreeBuilder
{
    public static IReadOnlyList<ActorSourceDialogueTreeItem> Build(
        SkyrimNarrativeProjection projection)
    {
        ArgumentNullException.ThrowIfNull(projection);
        var nodes = projection.Nodes.ToDictionary(
            value => value.ProjectionIdentifier,
            StringComparer.Ordinal);
        var outgoing = projection.Connections
            .GroupBy(value => value.SourceNodeIdentifier, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderBy(value => value.Kind)
                    .ThenBy(value => value.ProjectionIdentifier,
                        StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);
        var flowTargets = projection.Connections
            .Where(value => value.Kind == SkyrimNarrativeConnectionKind.Flow)
            .Select(value => value.TargetNodeIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var roots = projection.Nodes
            .Where(value => !flowTargets.Contains(value.ProjectionIdentifier))
            .OrderBy(value => value.ProjectionIdentifier, StringComparer.Ordinal)
            .ToList();
        if (roots.Count == 0 && projection.Nodes.Count > 0)
        {
            roots.Add(projection.Nodes
                .OrderBy(value => value.ProjectionIdentifier,
                    StringComparer.Ordinal)
                .First());
        }

        var result = roots
            .Select(value => BuildNode(value, nodes, outgoing, visited))
            .ToList();
        result.AddRange(projection.Nodes
            .Where(value => !visited.Contains(value.ProjectionIdentifier))
            .OrderBy(value => value.ProjectionIdentifier, StringComparer.Ordinal)
            .Select(value => BuildNode(value, nodes, outgoing, visited)));
        return result.AsReadOnly();
    }

    private static ActorSourceDialogueTreeItem BuildNode(
        SkyrimNarrativeNode node,
        IReadOnlyDictionary<string, SkyrimNarrativeNode> nodes,
        IReadOnlyDictionary<string, SkyrimNarrativeConnection[]> outgoing,
        ISet<string> visited)
    {
        visited.Add(node.ProjectionIdentifier);
        var children = new List<ActorSourceDialogueTreeItem>();
        foreach (var connection in outgoing.GetValueOrDefault(
                     node.ProjectionIdentifier,
                     []))
        {
            if (!nodes.TryGetValue(connection.TargetNodeIdentifier, out var target))
            {
                continue;
            }

            var relationship = connection.DisplayLabel ?? connection.Kind.ToString();
            if (visited.Contains(target.ProjectionIdentifier))
            {
                children.Add(new ActorSourceDialogueTreeItem(
                    connection.ProjectionIdentifier,
                    $"{relationship} -> {target.DisplayLabel}",
                    "Reference",
                    target.ProjectionIdentifier,
                    []));
                continue;
            }

            var child = BuildNode(target, nodes, outgoing, visited);
            children.Add(child with
            {
                Label = $"{relationship} -> {child.Label}",
            });
        }

        return new ActorSourceDialogueTreeItem(
            node.ProjectionIdentifier,
            node.DisplayLabel,
            node.Kind.ToString(),
            string.Join(", ", node.SourceIdentities.Select(value => value.Identifier)),
            children.AsReadOnly());
    }
}
