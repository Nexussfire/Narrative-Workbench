using NarrativeWorkbench.App.Avalonia;

namespace NarrativeWorkbench.App.Avalonia.Tests;

internal static class NarrativeGraphFixtureFactory
{
    public static NarrativeGraphDefinition Create(int nodeCount)
    {
        if (nodeCount is < 2 or > 2_000)
        {
            throw new ArgumentOutOfRangeException(
                nameof(nodeCount),
                "Fixtures support between 2 and 2,000 nodes.");
        }

        var columns = Math.Max(4, (int)Math.Ceiling(Math.Sqrt(nodeCount * 1.45)));
        var nodes = Enumerable.Range(0, nodeCount)
            .Select(index => CreateNode(index, columns))
            .ToArray();
        var connections = CreateConnections(nodeCount, columns);
        return new NarrativeGraphDefinition(
            $"Deterministic {nodeCount}-node dialogue fixture",
            nodes,
            connections);
    }

    private static NarrativeGraphNodeDefinition CreateNode(int index, int columns)
    {
        var kind = (NarrativeGraphNodeKind)(index
            % Enum.GetValues<NarrativeGraphNodeKind>().Length);
        var column = index % columns;
        var row = index / columns;
        var branchOffset = row % 2 == 0 ? 0d : 64d;
        return new NarrativeGraphNodeDefinition(
            $"node-{index:D4}",
            Label(kind, index),
            $"Path {column + 1}.{row + 1} | deterministic stress fixture",
            kind,
            column * 270d + branchOffset,
            row * 164d,
            IsEntry: kind == NarrativeGraphNodeKind.DialogueEntry,
            IsTerminal: kind == NarrativeGraphNodeKind.Terminal,
            QuestStageNumber: kind == NarrativeGraphNodeKind.QuestStage
                ? index % 100
                : null);
    }

    private static IReadOnlyList<NarrativeGraphConnectionDefinition> CreateConnections(
        int nodeCount,
        int columns)
    {
        var edges = new HashSet<(int Source, int Target)>();
        var result = new List<NarrativeGraphConnectionDefinition>();

        for (var index = 0; index < nodeCount; index++)
        {
            Add(index, index + 1, NarrativeGraphConnectionKind.Flow);
            Add(index, index + columns, NarrativeGraphConnectionKind.TopicLink);
            if (index % 3 == 0)
            {
                Add(index, index + 2, NarrativeGraphConnectionKind.Gate);
            }

            if (index > columns && index % 11 == 0)
            {
                Add(index, index - columns, NarrativeGraphConnectionKind.Unresolved);
            }
        }

        return Array.AsReadOnly(result.ToArray());

        void Add(int source, int target, NarrativeGraphConnectionKind kind)
        {
            if (target < 0 || target >= nodeCount || source == target
                || !edges.Add((source, target)))
            {
                return;
            }

            result.Add(new NarrativeGraphConnectionDefinition(
                $"edge-{result.Count:D5}",
                $"node-{source:D4}",
                $"node-{target:D4}",
                kind));
        }
    }

    private static string Label(NarrativeGraphNodeKind kind, int index) => kind switch
    {
        NarrativeGraphNodeKind.DialogueEntry => $"Greeting {index + 1}",
        NarrativeGraphNodeKind.NpcResponse => $"NPC Response {index + 1}",
        NarrativeGraphNodeKind.PlayerChoice => $"Player Choice {index + 1}",
        NarrativeGraphNodeKind.Condition => $"Condition Gate {index + 1}",
        NarrativeGraphNodeKind.QuestStage => $"Quest Stage {index % 100}",
        NarrativeGraphNodeKind.Scene => $"Scene Transition {index + 1}",
        NarrativeGraphNodeKind.Script => $"Script Attachment {index + 1}",
        NarrativeGraphNodeKind.Terminal => $"Terminal {index + 1}",
        _ => $"Unresolved Link {index + 1}",
    };
}
