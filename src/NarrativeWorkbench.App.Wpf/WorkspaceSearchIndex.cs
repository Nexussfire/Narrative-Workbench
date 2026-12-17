using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Core;

namespace NarrativeWorkbench.App.Wpf;

public sealed record WorkspaceSearchResult(
    Quest Quest,
    string DisplayText,
    string? NarrativeNodeIdentifier,
    string? TopologyElementIdentifier,
    IReadOnlyList<string> SearchTerms);

public sealed class WorkspaceSearchIndex
{
    private readonly IReadOnlyList<WorkspaceSearchResult> _entries;
    private readonly IReadOnlyDictionary<
        string,
        IReadOnlyList<WorkspaceSearchResult>> _entriesByQuest;

    public WorkspaceSearchIndex(SkyrimQuestReadResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var entries = new List<WorkspaceSearchResult>();
        foreach (var quest in result.Quests)
        {
            entries.Add(
                new WorkspaceSearchResult(
                    quest,
                    $"Quest: {quest.EditorId ?? quest.DisplayName ?? quest.SourceIdentifier}",
                    null,
                    null,
                    Compact(
                        quest.EditorId,
                        quest.DisplayName,
                        quest.SourceIdentifier,
                        quest.Stages.Select(stage => $"Stage {stage.Number}"),
                        quest.Stages.Select(stage => stage.LogText))));

            if (result.QuestTopologies.TryGetValue(
                quest.SourceIdentifier,
                out var topology))
            {
                entries.AddRange(topology.Elements.Select(element =>
                    new WorkspaceSearchResult(
                        quest,
                        $"{VisualSemantics.ForTopologyElement(element.Kind).Title}: {element.DisplayLabel}",
                        null,
                        element.SourceIdentifier,
                        Compact(
                            element.DisplayLabel,
                            element.SourceIdentifier,
                            element.SourceIdentity.SourcePlugin,
                            element.Metadata.Values))));
            }

            if (result.NarrativeProjections.TryGetValue(
                quest.SourceIdentifier,
                out var projection))
            {
                entries.AddRange(projection.Nodes.Select(node =>
                    new WorkspaceSearchResult(
                        quest,
                        $"{VisualSemantics.ForNarrativeNode(node.Kind).Title}: {node.DisplayLabel}",
                        node.ProjectionIdentifier,
                        null,
                        Compact(
                            node.DisplayLabel,
                            node.ProjectionIdentifier,
                            node.Conditions,
                            node.SourceIdentities.Select(
                                identity => identity.Identifier)))));
            }
        }

        _entries = entries;
        _entriesByQuest = entries
            .GroupBy(entry => entry.Quest.SourceIdentifier,
                StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<WorkspaceSearchResult>)
                    group.ToArray(),
                StringComparer.Ordinal);
    }

    public IReadOnlyList<WorkspaceSearchResult> Search(
        string? query,
        int maximumResults = 100)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var tokens = Tokens(query);
        return _entries
            .Where(entry => Matches(entry, tokens))
            .Take(maximumResults)
            .ToArray();
    }

    public bool QuestMatches(Quest quest, string? query)
    {
        ArgumentNullException.ThrowIfNull(quest);
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        var tokens = Tokens(query);
        return _entriesByQuest.TryGetValue(
                quest.SourceIdentifier,
                out var entries)
            && entries.Any(entry => Matches(entry, tokens));
    }

    private static string[] Tokens(string query) => query.Split(
        ' ',
        StringSplitOptions.RemoveEmptyEntries
            | StringSplitOptions.TrimEntries);

    private static bool Matches(
        WorkspaceSearchResult entry,
        IReadOnlyList<string> tokens) => tokens.All(token =>
        entry.SearchTerms.Any(term => term.Contains(
            token,
            StringComparison.OrdinalIgnoreCase)));

    private static IReadOnlyList<string> Compact(
        params object?[] values)
    {
        return values
            .SelectMany(value => value switch
            {
                null => [],
                string text => [text],
                IEnumerable<string?> sequence => sequence,
                _ => [value.ToString()],
            })
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
