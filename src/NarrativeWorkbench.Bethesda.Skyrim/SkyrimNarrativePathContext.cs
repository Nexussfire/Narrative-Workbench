using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimNarrativeNodePathContext
{
    public SkyrimNarrativeNodePathContext(
        string nodeIdentifier,
        string? pathLabel,
        IEnumerable<string>? hierarchy = null,
        string? localOrderLabel = null,
        string? appliesToPathLabel = null,
        bool isLocalOrderSourceProven = false,
        string? orderingEvidence = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeIdentifier);
        NodeIdentifier = nodeIdentifier;
        PathLabel = Clean(pathLabel);
        Hierarchy = Array.AsReadOnly((hierarchy ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .ToArray());
        LocalOrderLabel = Clean(localOrderLabel);
        AppliesToPathLabel = Clean(appliesToPathLabel);
        IsLocalOrderSourceProven = isLocalOrderSourceProven;
        OrderingEvidence = Clean(orderingEvidence);
    }

    public string NodeIdentifier { get; }

    public string? PathLabel { get; }

    public IReadOnlyList<string> Hierarchy { get; }

    public string? LocalOrderLabel { get; }

    public string? AppliesToPathLabel { get; }

    public bool IsLocalOrderSourceProven { get; }

    public string? OrderingEvidence { get; }

    public string CompactLabel => string.Join(
        " | ",
        new[]
        {
            AppliesToPathLabel is null
                ? PathLabel
                : $"Applies to {AppliesToPathLabel}",
            LocalOrderLabel,
        }.Where(value => !string.IsNullOrWhiteSpace(value)));

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class SkyrimNarrativePathCatalog
{
    private readonly IReadOnlyDictionary<
        string,
        SkyrimNarrativeNodePathContext> _nodes;

    public SkyrimNarrativePathCatalog(
        IEnumerable<SkyrimNarrativeNodePathContext> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        _nodes = new ReadOnlyDictionary<
            string,
            SkyrimNarrativeNodePathContext>(nodes.ToDictionary(
                node => node.NodeIdentifier,
                StringComparer.Ordinal));
    }

    public IReadOnlyCollection<SkyrimNarrativeNodePathContext> Nodes =>
        Array.AsReadOnly(_nodes.Values.ToArray());

    public SkyrimNarrativeNodePathContext? Find(string nodeIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeIdentifier);
        return _nodes.GetValueOrDefault(nodeIdentifier);
    }
}
