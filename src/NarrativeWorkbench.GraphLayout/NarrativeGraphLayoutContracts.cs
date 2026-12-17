namespace NarrativeWorkbench.GraphLayout;

public enum NarrativeGraphLayoutMode
{
    Flow,
    Compact,
}

public enum NarrativeGraphLayoutNodeKind
{
    Content,
    Condition,
}

public enum NarrativeGraphLayoutNodeRole
{
    Generic,
    Prompt,
    ChoiceSet,
    Choice,
    Response,
    Condition,
    Terminal,
    Scene,
    Unresolved,
}

public enum NarrativeGraphLayoutEdgeKind
{
    Flow,
    EntryCandidate,
    MenuTransition,
    MenuChoice,
    Gate,
    Choice,
    Continuation,
    Return,
    CrossRegion,
    Scene,
    Unresolved,
}

public readonly record struct NarrativeGraphLayoutPoint(double X, double Y);

public sealed record NarrativeGraphLayoutNode(
    string Identifier,
    NarrativeGraphLayoutNodeKind Kind,
    string? Label = null,
    string? OrderKey = null,
    double EstimatedWidth = 220,
    double EstimatedHeight = 0,
    string? GroupKey = null,
    string? GroupOrderKey = null,
    NarrativeGraphLayoutNodeRole Role = NarrativeGraphLayoutNodeRole.Generic,
    string? LayoutProxyIdentifier = null);

public sealed record NarrativeGraphLayoutEdge(
    string SourceIdentifier,
    string TargetIdentifier,
    NarrativeGraphLayoutEdgeKind Kind,
    int? Order = null,
    bool IsProven = true);

public sealed record NarrativeGraphLayoutGroupBounds(
    string GroupKey,
    NarrativeGraphLayoutPoint Location,
    double Width,
    double Height);

public sealed record NarrativeGraphLayoutExchangeBounds(
    string ExchangeKey,
    NarrativeGraphLayoutPoint Location,
    double Width,
    double Height);

public enum NarrativeGraphLayoutClusterKind
{
    Section,
    Conversation,
    FlowBand,
}

public sealed record NarrativeGraphLayoutCluster
{
    public NarrativeGraphLayoutCluster(
        string clusterKey,
        NarrativeGraphLayoutClusterKind kind,
        IEnumerable<string> memberNodeIdentifiers,
        string label,
        string? parentClusterKey = null,
        string? orderKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clusterKey);
        ArgumentNullException.ThrowIfNull(memberNodeIdentifiers);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ClusterKey = clusterKey;
        Kind = kind;
        MemberNodeIdentifiers = Array.AsReadOnly(memberNodeIdentifiers
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray());
        Label = label.Trim();
        ParentClusterKey = string.IsNullOrWhiteSpace(parentClusterKey)
            ? null
            : parentClusterKey.Trim();
        OrderKey = string.IsNullOrWhiteSpace(orderKey)
            ? clusterKey
            : orderKey.Trim();
    }

    public string ClusterKey { get; }
    public NarrativeGraphLayoutClusterKind Kind { get; }
    public IReadOnlyList<string> MemberNodeIdentifiers { get; }
    public string Label { get; }
    public string? ParentClusterKey { get; }
    public string OrderKey { get; }
}

public sealed record NarrativeGraphLayoutClusterBounds(
    string ClusterKey,
    NarrativeGraphLayoutClusterKind Kind,
    string Label,
    string? ParentClusterKey,
    NarrativeGraphLayoutPoint Location,
    double Width,
    double Height,
    IReadOnlyList<string> MemberNodeIdentifiers);

public sealed record NarrativeGraphLayoutExchange
{
    public NarrativeGraphLayoutExchange(
        string exchangeKey,
        string anchorIdentifier,
        IEnumerable<string> memberNodeIdentifiers,
        string? groupKey = null,
        string? orderKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exchangeKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(anchorIdentifier);
        ArgumentNullException.ThrowIfNull(memberNodeIdentifiers);

        ExchangeKey = exchangeKey;
        AnchorIdentifier = anchorIdentifier;
        MemberNodeIdentifiers = Array.AsReadOnly(memberNodeIdentifiers
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray());
        GroupKey = string.IsNullOrWhiteSpace(groupKey) ? null : groupKey;
        OrderKey = string.IsNullOrWhiteSpace(orderKey) ? null : orderKey;
    }

    public string ExchangeKey { get; }

    public string AnchorIdentifier { get; }

    public IReadOnlyList<string> MemberNodeIdentifiers { get; }

    public string? GroupKey { get; }

    public string? OrderKey { get; }
}

public sealed record NarrativeGraphLayoutResult(
    IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> Positions,
    IReadOnlyDictionary<string, NarrativeGraphLayoutGroupBounds> Groups)
{
    public IReadOnlyDictionary<string, NarrativeGraphLayoutExchangeBounds>
        Exchanges { get; init; } =
        new Dictionary<string, NarrativeGraphLayoutExchangeBounds>(
            StringComparer.Ordinal);

    public IReadOnlyDictionary<string, NarrativeGraphLayoutClusterBounds>
        Clusters { get; init; } =
        new Dictionary<string, NarrativeGraphLayoutClusterBounds>(
            StringComparer.Ordinal);
}

public sealed record NarrativeGraphLayoutRequest
{
    public NarrativeGraphLayoutRequest(
        IEnumerable<NarrativeGraphLayoutNode> nodes,
        IEnumerable<NarrativeGraphLayoutEdge> edges,
        IEnumerable<NarrativeGraphLayoutExchange>? exchanges = null,
        IEnumerable<NarrativeGraphLayoutCluster>? clusters = null,
        bool enableDenseClusterPacking = false)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);
        Nodes = Array.AsReadOnly(nodes.ToArray());
        Edges = Array.AsReadOnly(edges.ToArray());
        Exchanges = Array.AsReadOnly((exchanges ?? []).ToArray());
        Clusters = Array.AsReadOnly((clusters ?? []).ToArray());
        EnableDenseClusterPacking = enableDenseClusterPacking;

        var identifiers = Nodes.Select(node => node.Identifier).ToArray();
        if (identifiers.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Graph node identifiers cannot be blank.", nameof(nodes));
        }

        if (identifiers.Distinct(StringComparer.Ordinal).Count() != identifiers.Length)
        {
            throw new ArgumentException("Graph node identifiers must be unique.", nameof(nodes));
        }

        var identifierSet = identifiers.ToHashSet(StringComparer.Ordinal);
        foreach (var node in Nodes.Where(node =>
                     !string.IsNullOrWhiteSpace(node.LayoutProxyIdentifier)))
        {
            if (!identifierSet.Contains(node.LayoutProxyIdentifier!))
            {
                throw new ArgumentException(
                    $"Layout proxy '{node.LayoutProxyIdentifier}' must identify another graph node.",
                    nameof(nodes));
            }

            if (string.Equals(node.Identifier, node.LayoutProxyIdentifier,
                    StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "A graph node cannot use itself as its layout proxy.",
                    nameof(nodes));
            }
        }

        var exchangeKeys = Exchanges.Select(value => value.ExchangeKey).ToArray();
        if (exchangeKeys.Distinct(StringComparer.Ordinal).Count()
            != exchangeKeys.Length)
        {
            throw new ArgumentException(
                "Exchange keys must be unique.",
                nameof(exchanges));
        }

        var primaryMembership = new HashSet<string>(StringComparer.Ordinal);
        foreach (var exchange in Exchanges)
        {
            if (!identifierSet.Contains(exchange.AnchorIdentifier)
                || exchange.MemberNodeIdentifiers.Any(value =>
                    !identifierSet.Contains(value)))
            {
                throw new ArgumentException(
                    $"Exchange '{exchange.ExchangeKey}' contains an unknown graph node.",
                    nameof(exchanges));
            }

            if (!exchange.MemberNodeIdentifiers.Contains(
                    exchange.AnchorIdentifier,
                    StringComparer.Ordinal))
            {
                throw new ArgumentException(
                    $"Exchange '{exchange.ExchangeKey}' must contain its anchor node.",
                    nameof(exchanges));
            }

            if (exchange.MemberNodeIdentifiers.Any(value =>
                    !primaryMembership.Add(value)))
            {
                throw new ArgumentException(
                    "A graph node cannot be a primary member of multiple exchanges.",
                    nameof(exchanges));
            }
        }

        var clusterKeys = Clusters.Select(value => value.ClusterKey).ToArray();
        if (clusterKeys.Distinct(StringComparer.Ordinal).Count()
            != clusterKeys.Length)
        {
            throw new ArgumentException("Cluster keys must be unique.",
                nameof(clusters));
        }
        var clusterKeySet = clusterKeys.ToHashSet(StringComparer.Ordinal);
        foreach (var cluster in Clusters)
        {
            if (cluster.MemberNodeIdentifiers.Any(value =>
                    !identifierSet.Contains(value)))
            {
                throw new ArgumentException(
                    $"Cluster '{cluster.ClusterKey}' contains an unknown graph node.",
                    nameof(clusters));
            }
            if (cluster.ParentClusterKey is { } parent
                && !clusterKeySet.Contains(parent))
            {
                throw new ArgumentException(
                    $"Cluster '{cluster.ClusterKey}' has unknown parent '{parent}'.",
                    nameof(clusters));
            }
        }
    }

    public IReadOnlyList<NarrativeGraphLayoutNode> Nodes { get; }

    public IReadOnlyList<NarrativeGraphLayoutEdge> Edges { get; }

    public IReadOnlyList<NarrativeGraphLayoutExchange> Exchanges { get; }

    public IReadOnlyList<NarrativeGraphLayoutCluster> Clusters { get; }

    public bool EnableDenseClusterPacking { get; }
}
