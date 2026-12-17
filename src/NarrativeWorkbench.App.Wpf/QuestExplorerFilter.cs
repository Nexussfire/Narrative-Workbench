namespace NarrativeWorkbench.App.Wpf;

public static class QuestExplorerFilter
{
    public static IReadOnlyList<QuestExplorerItem> Apply(
        IEnumerable<QuestExplorerItem> items,
        string? query)
    {
        ArgumentNullException.ThrowIfNull(items);
        var source = items.ToArray();
        var tokens = query?.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries
                | StringSplitOptions.TrimEntries)
            ?? [];
        if (tokens.Length == 0)
        {
            return Array.AsReadOnly(source);
        }

        return Array.AsReadOnly(source.Where(item =>
        {
            var values = new[]
            {
                item.EditorId ?? string.Empty,
                item.AuthoringKey ?? string.Empty,
                item.DisplayName,
                item.StableSelectionKey,
                item.OwnershipLabel,
            };
            return tokens.All(token => values.Any(value => value.Contains(
                token,
                StringComparison.OrdinalIgnoreCase)));
        }).ToArray());
    }
}
