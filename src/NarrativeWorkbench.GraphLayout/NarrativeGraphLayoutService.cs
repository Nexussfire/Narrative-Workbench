namespace NarrativeWorkbench.GraphLayout;

public static class NarrativeGraphLayoutService
{
    private const double LayoutGridSize = 20;
    private const double ColumnGap = 40;
    private const double MinimumVerticalPitch = 150;
    private const double ComponentGap = 100;
    private const double ConditionIndent = 40;
    private const double ConditionGap = 20;
    private const double EstimatedNodeWidth = 220;
    private const int ApproximateCharactersPerLine = 29;
    private const double ApproximateCharacterWidth = 6.5;
    private const double ApproximateLineHeight = 18;
    private const double NodeChromeHeight = 62;
    private const double NodeGap = 40;
    private const int DenseGraphNodeThreshold = 180;
    private const double GroupPadding = 28;
    private const double GroupHeader = 38;
    private const double ExchangePadding = 18;
    private const double ExchangeHeader = 32;
    private const int DenseClusterNodeThreshold = 50;
    private const double DenseAspectThreshold = 4;
    private const double FlowBandHeight = 1800;
    private const double CompactBandHeight = 1200;
    private const double ClusterGap = 100;

    public static NarrativeGraphLayoutMode Recommend(NarrativeGraphLayoutRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Nodes.Count >= DenseGraphNodeThreshold)
        {
            return NarrativeGraphLayoutMode.Compact;
        }

        var positions = CreateDetailed(
                request,
                NarrativeGraphLayoutMode.Flow)
            .Positions;
        if (positions.Count < 2)
        {
            return NarrativeGraphLayoutMode.Flow;
        }

        var nodes = request.Nodes.ToDictionary(node => node.Identifier, StringComparer.Ordinal);
        var width = positions.Max(pair => pair.Value.X
                + NodeWidth(nodes[pair.Key]))
            - positions.Values.Min(point => point.X);
        var height = positions.Max(pair => pair.Value.Y
                + NodeHeight(nodes[pair.Key]))
            - positions.Values.Min(point => point.Y);
        var aspect = Math.Max(
            width / Math.Max(1, height),
            height / Math.Max(1, width));
        return aspect >= 4
            ? NarrativeGraphLayoutMode.Compact
            : NarrativeGraphLayoutMode.Flow;
    }

    public static IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> Create(
        NarrativeGraphLayoutRequest request,
        NarrativeGraphLayoutMode mode)
    {
        ArgumentNullException.ThrowIfNull(request);
        return CreateDetailed(request, mode).Positions;
    }

    public static NarrativeGraphLayoutResult CreateDetailed(
        NarrativeGraphLayoutRequest request,
        NarrativeGraphLayoutMode mode)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalized = NormalizeLayoutProxies(request);
        var workingRequest = normalized.Request;
        NarrativeGraphLayoutResult result;
        if (workingRequest.Nodes.All(node =>
                string.IsNullOrWhiteSpace(node.GroupKey))
            && workingRequest.Exchanges.Count == 0)
        {
            var positions = CreatePositions(workingRequest, mode);
            result = new NarrativeGraphLayoutResult(
                positions,
                new Dictionary<string, NarrativeGraphLayoutGroupBounds>(
                    StringComparer.Ordinal));
        }
        else
        {
            var arranged = ArrangeGroups(workingRequest, mode);
            result = new NarrativeGraphLayoutResult(
                arranged.Positions,
                arranged.Groups)
            {
                Exchanges = arranged.Exchanges,
            };
        }

        if (workingRequest.Clusters.Count > 0)
        {
            result = workingRequest.EnableDenseClusterPacking
                && ShouldPackDenseClusters(workingRequest, result)
                ? PackDenseClusters(workingRequest, result, mode)
                : result with
                {
                    Clusters = CalculateClusterBounds(
                        workingRequest,
                        result.Positions),
                };
        }

        if (normalized.ProxyByNode.Count == 0)
        {
            return result;
        }

        var allPositions = result.Positions.ToDictionary(
            pair => pair.Key,
            pair => pair.Value,
            StringComparer.Ordinal);
        foreach (var pair in normalized.ProxyByNode)
        {
            if (allPositions.TryGetValue(pair.Value, out var proxyPosition))
            {
                allPositions[pair.Key] = proxyPosition;
            }
        }

        return result with { Positions = allPositions };
    }

    /// <summary>
    /// Calculates transient group bounds around an existing set of node
    /// positions.  The supplied positions are never changed; this is used by
    /// authoring projections whose saved/manual locations are authoritative.
    /// </summary>
    public static IReadOnlyDictionary<string, NarrativeGraphLayoutGroupBounds>
        CalculateGroupBounds(
            NarrativeGraphLayoutRequest request,
            IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> positions)
        => CalculatePresentationBounds(request, positions).Groups;

    /// <summary>
    /// Calculates transient exchange and outer-region bounds around existing
    /// node positions without changing those positions.
    /// </summary>
    public static NarrativeGraphLayoutResult CalculatePresentationBounds(
        NarrativeGraphLayoutRequest request,
        IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> positions)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(positions);
        var workingRequest = NormalizeLayoutProxies(request).Request;
        var nodes = workingRequest.Nodes.ToDictionary(
            node => node.Identifier,
            StringComparer.Ordinal);
        var exchanges = CalculateExchangeBounds(
            workingRequest,
            positions,
            nodes);
        var groups = workingRequest.Nodes
            .Where(node => !string.IsNullOrWhiteSpace(node.GroupKey)
                && positions.ContainsKey(node.Identifier))
            .GroupBy(node => node.GroupKey!, StringComparer.Ordinal)
            .ToArray();
        var result = new Dictionary<string, NarrativeGraphLayoutGroupBounds>(
            StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var members = group.Select(node => node.Identifier).ToArray();
            var minX = members.Min(id => positions[id].X);
            var minY = members.Min(id => positions[id].Y);
            var maxX = members.Max(id => positions[id].X + NodeWidth(nodes[id]));
            var maxY = members.Max(id => positions[id].Y + NodeHeight(nodes[id]));
            var nested = workingRequest.Exchanges
                .Where(exchange => string.Equals(exchange.GroupKey, group.Key,
                    StringComparison.Ordinal)
                    && exchanges.ContainsKey(exchange.ExchangeKey))
                .Select(exchange => exchanges[exchange.ExchangeKey])
                .ToArray();
            if (nested.Length > 0)
            {
                minX = Math.Min(minX, nested.Min(value => value.Location.X));
                minY = Math.Min(minY, nested.Min(value => value.Location.Y));
                maxX = Math.Max(maxX, nested.Max(value =>
                    value.Location.X + value.Width));
                maxY = Math.Max(maxY, nested.Max(value =>
                    value.Location.Y + value.Height));
            }
            result[group.Key] = new NarrativeGraphLayoutGroupBounds(
                group.Key,
                new NarrativeGraphLayoutPoint(
                    minX - GroupPadding,
                    minY - GroupPadding - GroupHeader),
                Math.Max(220, maxX - minX + GroupPadding * 2),
                Math.Max(100, maxY - minY + GroupPadding * 2 + GroupHeader));
        }

        return new NarrativeGraphLayoutResult(positions, result)
        {
            Exchanges = exchanges,
            Clusters = CalculateClusterBounds(workingRequest, positions),
        };
    }

    public static double EstimateNodeHeight(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return NodeChromeHeight + ApproximateLineHeight;
        }

        var lineCount = label
            .Split(Environment.NewLine, StringSplitOptions.None)
            .Sum(line => Math.Max(
                1,
                (int)Math.Ceiling(
                    line.Length / (double)ApproximateCharactersPerLine)));
        return NodeChromeHeight + (lineCount * ApproximateLineHeight);
    }

    public static double EstimateNodeWidth(string? label)
    {
        var longestLine = string.IsNullOrWhiteSpace(label)
            ? 0
            : label.Split(Environment.NewLine, StringSplitOptions.None)
                .Max(line => line.Length);
        return Math.Clamp(
            36 + (longestLine * ApproximateCharacterWidth),
            190,
            390);
    }

    private static IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> CreateFlow(
        NarrativeGraphLayoutRequest request)
    {
        var nodes = request.Nodes.ToDictionary(node => node.Identifier, StringComparer.Ordinal);
        var nodeIds = request.Nodes
            .OrderBy(node => OrderKey(node), StringComparer.Ordinal)
            .Select(node => node.Identifier)
            .ToArray();
        var incomingCounts = nodeIds.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        var outgoing = nodeIds.ToDictionary(
            id => id,
            _ => new List<NarrativeGraphLayoutEdge>(),
            StringComparer.Ordinal);
        foreach (var edge in ForwardEdges(request))
        {
            incomingCounts[edge.TargetIdentifier]++;
            outgoing[edge.SourceIdentifier].Add(edge);
        }

        var layers = nodeIds.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        var remainingIncoming = new Dictionary<string, int>(incomingCounts, StringComparer.Ordinal);
        var ready = new SortedSet<(string Key, string Identifier)>(
            Comparer<(string Key, string Identifier)>.Create((left, right) =>
            {
                var comparison = string.CompareOrdinal(left.Key, right.Key);
                return comparison != 0
                    ? comparison
                    : string.CompareOrdinal(left.Identifier, right.Identifier);
            }));
        foreach (var id in nodeIds.Where(id => remainingIncoming[id] == 0))
        {
            ready.Add((OrderKey(nodes[id]), id));
        }

        var processed = new HashSet<string>(StringComparer.Ordinal);
        while (ready.Count > 0)
        {
            var source = ready.Min;
            ready.Remove(source);
            processed.Add(source.Identifier);
            foreach (var target in outgoing[source.Identifier]
                         .OrderBy(edge => edge.Order ?? int.MaxValue)
                         .ThenBy(edge => OrderKey(nodes[edge.TargetIdentifier]),
                             StringComparer.Ordinal))
            {
                layers[target.TargetIdentifier] = Math.Max(
                    layers[target.TargetIdentifier],
                    layers[source.Identifier] + 1);
                remainingIncoming[target.TargetIdentifier]--;
                if (remainingIncoming[target.TargetIdentifier] == 0)
                {
                    ready.Add((OrderKey(nodes[target.TargetIdentifier]),
                        target.TargetIdentifier));
                }
            }
        }

        var cycleLayer = layers.Values.DefaultIfEmpty().Max() + 1;
        foreach (var id in nodeIds.Where(id => !processed.Contains(id)))
        {
            layers[id] = cycleLayer;
        }

        var positions = new Dictionary<string, NarrativeGraphLayoutPoint>(StringComparer.Ordinal);
        var orderedLayers = nodeIds.GroupBy(id => layers[id])
            .OrderBy(group => group.Key)
            .ToArray();
        var layerX = new Dictionary<int, double>();
        var nextX = 60d;
        foreach (var layer in orderedLayers)
        {
            layerX[layer.Key] = nextX;
            nextX += SnapUp(layer.Max(id => NodeWidth(nodes[id]))) + ColumnGap;
        }

        foreach (var layer in orderedLayers)
        {
            var y = 40d;
            foreach (var id in layer.OrderBy(id => OrderKey(nodes[id]), StringComparer.Ordinal))
            {
                positions[id] = new NarrativeGraphLayoutPoint(
                    layerX[layer.Key],
                    y);
                y += SnapUp(Math.Max(
                    MinimumVerticalPitch,
                    NodeHeight(nodes[id]) + NodeGap));
            }
        }

        return AttachFlowConditionGates(request, positions, nodes);
    }

    private static IReadOnlyDictionary<string, NarrativeGraphLayoutPoint>
        AttachFlowConditionGates(
            NarrativeGraphLayoutRequest request,
            IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> original,
            IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes)
    {
        var positions = original.ToDictionary(
            pair => pair.Key,
            pair => pair.Value,
            StringComparer.Ordinal);
        var gateTargets = ValidEdges(request, NarrativeGraphLayoutEdgeKind.Gate)
            .Where(edge => nodes[edge.SourceIdentifier].Kind
                == NarrativeGraphLayoutNodeKind.Condition)
            .GroupBy(edge => edge.SourceIdentifier, StringComparer.Ordinal)
            .Select(group => group
                .OrderBy(edge => OrderKey(nodes[edge.TargetIdentifier]),
                    StringComparer.Ordinal)
                .ThenBy(edge => edge.TargetIdentifier, StringComparer.Ordinal)
                .First())
            .Where(edge => positions.ContainsKey(edge.TargetIdentifier))
            .GroupBy(edge => edge.TargetIdentifier, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(edge => edge.SourceIdentifier)
                    .OrderBy(id => OrderKey(nodes[id]), StringComparer.Ordinal)
                    .ThenBy(id => id, StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);

        foreach (var target in gateTargets.Keys
                     .OrderBy(id => OrderKey(nodes[id]), StringComparer.Ordinal))
        {
            var targetPosition = positions[target];
            var y = targetPosition.Y + NodeHeight(nodes[target]) + ConditionGap;
            foreach (var conditionId in gateTargets[target])
            {
                positions[conditionId] = new NarrativeGraphLayoutPoint(
                    targetPosition.X + ConditionIndent,
                    SnapUp(y));
                y = SnapUp(y + NodeHeight(nodes[conditionId]) + ConditionGap);
            }
        }

        return positions;
    }

    private static IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> CreateCompact(
        NarrativeGraphLayoutRequest request)
    {
        var nodes = request.Nodes.ToDictionary(node => node.Identifier, StringComparer.Ordinal);
        var conditionIds = request.Nodes
            .Where(node => node.Kind == NarrativeGraphLayoutNodeKind.Condition)
            .Select(node => node.Identifier)
            .ToHashSet(StringComparer.Ordinal);
        var primaryIds = nodes.Keys.Where(id => !conditionIds.Contains(id)).ToArray();
        var flowEdges = ForwardEdges(request)
            .Where(edge => !conditionIds.Contains(edge.SourceIdentifier)
                && !conditionIds.Contains(edge.TargetIdentifier))
            .Select(edge => (
                Source: edge.SourceIdentifier,
                Target: edge.TargetIdentifier,
                IsReturn: false))
            .Concat(ValidEdges(request, NarrativeGraphLayoutEdgeKind.Return)
                .Where(edge => !conditionIds.Contains(edge.SourceIdentifier)
                    && !conditionIds.Contains(edge.TargetIdentifier))
                .Select(edge => (
                    Source: edge.SourceIdentifier,
                    Target: edge.TargetIdentifier,
                    IsReturn: true)))
            .ToArray();
        var gateTargets = ValidEdges(request, NarrativeGraphLayoutEdgeKind.Gate)
            .Where(edge => conditionIds.Contains(edge.SourceIdentifier))
            .GroupBy(edge => edge.SourceIdentifier)
            .Select(group => group.OrderBy(
                    edge => OrderKey(nodes[edge.TargetIdentifier]),
                    StringComparer.Ordinal)
                .First())
            .ToArray();
        var gatesByTarget = gateTargets
            .GroupBy(edge => edge.TargetIdentifier)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(edge => edge.SourceIdentifier)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(id => OrderKey(nodes[id]), StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);
        var attachedConditions = gateTargets
            .Select(edge => edge.SourceIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var components = WeakComponents(primaryIds, flowEdges, nodes)
            .Select(component => LayoutComponent(
                component,
                flowEdges,
                gatesByTarget,
                nodes))
            .ToList();
        foreach (var conditionId in conditionIds
                     .Where(id => !attachedConditions.Contains(id))
                     .OrderBy(id => OrderKey(nodes[id]), StringComparer.Ordinal))
        {
            components.Add(new ComponentLayout(
                new Dictionary<string, NarrativeGraphLayoutPoint>(StringComparer.Ordinal)
                {
                    [conditionId] = new(0, 0),
                },
                NodeWidth(nodes[conditionId]),
                NodeHeight(nodes[conditionId]),
                OrderKey(nodes[conditionId])));
        }

        if (components.Count == 0)
        {
            return new Dictionary<string, NarrativeGraphLayoutPoint>(StringComparer.Ordinal);
        }

        var ordered = components.OrderBy(component => component.OrderKey, StringComparer.Ordinal).ToArray();
        var totalArea = ordered.Sum(component =>
            (component.Width + ComponentGap) * (component.Height + ComponentGap));
        var targetWidth = Math.Max(
            ordered.Max(component => component.Width),
            Math.Sqrt(totalArea * 1.6));
        var result = new Dictionary<string, NarrativeGraphLayoutPoint>(StringComparer.Ordinal);
        var x = 60d;
        var y = 40d;
        var rowHeight = 0d;
        foreach (var component in ordered)
        {
            if (x > 60 && x + component.Width > 60 + targetWidth)
            {
                x = 60;
                y += rowHeight + ComponentGap;
                rowHeight = 0;
            }

            foreach (var pair in component.Positions)
            {
                result[pair.Key] = new NarrativeGraphLayoutPoint(x + pair.Value.X, y + pair.Value.Y);
            }

            x += SnapUp(component.Width) + ComponentGap;
            rowHeight = Math.Max(rowHeight, SnapUp(component.Height));
        }

        return result;
    }

    private static ComponentLayout LayoutComponent(
        IReadOnlyList<string> nodeIds,
        IReadOnlyList<(string Source, string Target, bool IsReturn)> allFlowEdges,
        IReadOnlyDictionary<string, IReadOnlyList<string>> gatesByTarget,
        IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes)
    {
        var members = nodeIds.ToHashSet(StringComparer.Ordinal);
        var edges = allFlowEdges.Where(edge => members.Contains(edge.Source)
            && members.Contains(edge.Target)).ToArray();
        var stronglyConnected = StronglyConnectedComponents(nodeIds, edges, nodes);
        var componentByNode = stronglyConnected
            .SelectMany((component, index) => component.Select(node => (node, index)))
            .ToDictionary(pair => pair.node, pair => pair.index, StringComparer.Ordinal);
        var componentEdges = edges
            .Where(edge => !edge.IsReturn)
            .Select(edge => (Source: componentByNode[edge.Source], Target: componentByNode[edge.Target]))
            .Where(edge => edge.Source != edge.Target)
            .Distinct()
            .ToArray();
        var incoming = Enumerable.Range(0, stronglyConnected.Count).ToDictionary(index => index, _ => 0);
        var outgoing = Enumerable.Range(0, stronglyConnected.Count).ToDictionary(index => index, _ => new List<int>());
        foreach (var edge in componentEdges)
        {
            incoming[edge.Target]++;
            outgoing[edge.Source].Add(edge.Target);
        }

        var ranks = incoming.Keys.ToDictionary(index => index, _ => 0);
        var ready = new SortedSet<(string Key, int Index)>(
            Comparer<(string Key, int Index)>.Create((left, right) =>
            {
                var comparison = string.CompareOrdinal(left.Key, right.Key);
                return comparison != 0 ? comparison : left.Index.CompareTo(right.Index);
            }));
        foreach (var index in incoming.Keys.Where(index => incoming[index] == 0))
        {
            ready.Add((ComponentOrderKey(stronglyConnected[index], nodes), index));
        }

        while (ready.Count > 0)
        {
            var current = ready.Min;
            ready.Remove(current);
            foreach (var target in outgoing[current.Index])
            {
                ranks[target] = Math.Max(ranks[target], ranks[current.Index] + 1);
                incoming[target]--;
                if (incoming[target] == 0)
                {
                    ready.Add((ComponentOrderKey(stronglyConnected[target], nodes), target));
                }
            }
        }

        var rankGroups = stronglyConnected
            .Select((component, index) => (component, index))
            .GroupBy(value => ranks[value.index])
            .OrderBy(group => group.Key)
            .ToArray();
        var rankX = new Dictionary<int, double>();
        var nextRankX = 0d;
        foreach (var rank in rankGroups)
        {
            rankX[rank.Key] = nextRankX;
            var rankWidth = rank
                .SelectMany(value => value.component)
                .Select(id => NodeWidth(nodes[id])
                    + (nodes[id].Kind == NarrativeGraphLayoutNodeKind.Condition
                        ? ConditionIndent
                        : 0))
                .DefaultIfEmpty(EstimatedNodeWidth)
                .Max();
            nextRankX += SnapUp(rankWidth) + ColumnGap;
        }

        var positions = new Dictionary<string, NarrativeGraphLayoutPoint>(StringComparer.Ordinal);
        var maxHeight = 0d;
        foreach (var rank in rankGroups)
        {
            var columnY = 0d;
            foreach (var value in rank.OrderBy(
                         item => ComponentOrderKey(item.component, nodes),
                         StringComparer.Ordinal))
            {
                foreach (var nodeId in value.component.OrderBy(
                             id => OrderKey(nodes[id]),
                             StringComparer.Ordinal))
                {
                    positions[nodeId] = new NarrativeGraphLayoutPoint(
                        rankX[rank.Key],
                        columnY);
                    columnY = SnapUp(columnY + NodeHeight(nodes[nodeId]));
                    if (gatesByTarget.TryGetValue(nodeId, out var conditions))
                    {
                        foreach (var conditionId in conditions)
                        {
                            columnY += ConditionGap;
                            positions[conditionId] = new NarrativeGraphLayoutPoint(
                                rankX[rank.Key] + ConditionIndent,
                                columnY);
                            columnY = SnapUp(
                                columnY + NodeHeight(nodes[conditionId]));
                        }
                    }

                    columnY += NodeGap;
                }
            }

            maxHeight = Math.Max(maxHeight, Math.Max(0, columnY - NodeGap));
        }

        var width = positions.Count == 0
            ? 0
            : positions.Max(pair => pair.Value.X + NodeWidth(nodes[pair.Key]));
        return new ComponentLayout(
            positions,
            width,
            maxHeight,
            ComponentOrderKey(nodeIds, nodes));
    }

    private static IReadOnlyList<IReadOnlyList<string>> WeakComponents(
        IEnumerable<string> nodeIds,
        IEnumerable<(string Source, string Target, bool IsReturn)> edges,
        IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes)
    {
        var adjacency = nodeIds.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var edge in edges)
        {
            adjacency[edge.Source].Add(edge.Target);
            adjacency[edge.Target].Add(edge.Source);
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<IReadOnlyList<string>>();
        foreach (var root in adjacency.Keys.OrderBy(id => OrderKey(nodes[id]), StringComparer.Ordinal))
        {
            if (!visited.Add(root))
            {
                continue;
            }

            var component = new List<string>();
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                component.Add(current);
                foreach (var neighbor in adjacency[current]
                             .OrderByDescending(id => OrderKey(nodes[id]), StringComparer.Ordinal))
                {
                    if (visited.Add(neighbor))
                    {
                        pending.Push(neighbor);
                    }
                }
            }

            result.Add(component);
        }

        return result;
    }

    private static IReadOnlyList<IReadOnlyList<string>> StronglyConnectedComponents(
        IReadOnlyList<string> nodeIds,
        IReadOnlyList<(string Source, string Target, bool IsReturn)> edges,
        IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes)
    {
        var outgoing = nodeIds.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var edge in edges)
        {
            outgoing[edge.Source].Add(edge.Target);
        }

        var index = 0;
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        var lowLinks = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        var onStack = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<IReadOnlyList<string>>();

        void Visit(string nodeId)
        {
            indices[nodeId] = index;
            lowLinks[nodeId] = index++;
            stack.Push(nodeId);
            onStack.Add(nodeId);
            foreach (var target in outgoing[nodeId].OrderBy(id => OrderKey(nodes[id]), StringComparer.Ordinal))
            {
                if (!indices.ContainsKey(target))
                {
                    Visit(target);
                    lowLinks[nodeId] = Math.Min(lowLinks[nodeId], lowLinks[target]);
                }
                else if (onStack.Contains(target))
                {
                    lowLinks[nodeId] = Math.Min(lowLinks[nodeId], indices[target]);
                }
            }

            if (lowLinks[nodeId] != indices[nodeId])
            {
                return;
            }

            var component = new List<string>();
            string member;
            do
            {
                member = stack.Pop();
                onStack.Remove(member);
                component.Add(member);
            } while (!string.Equals(member, nodeId, StringComparison.Ordinal));
            result.Add(component);
        }

        foreach (var nodeId in nodeIds.OrderBy(id => OrderKey(nodes[id]), StringComparer.Ordinal))
        {
            if (!indices.ContainsKey(nodeId))
            {
                Visit(nodeId);
            }
        }

        return result;
    }

    private static IEnumerable<NarrativeGraphLayoutEdge> ValidEdges(
        NarrativeGraphLayoutRequest request,
        NarrativeGraphLayoutEdgeKind kind)
    {
        var nodeIds = request.Nodes.Select(node => node.Identifier).ToHashSet(StringComparer.Ordinal);
        return request.Edges.Where(edge => edge.Kind == kind
            && nodeIds.Contains(edge.SourceIdentifier)
            && nodeIds.Contains(edge.TargetIdentifier)
            && !string.Equals(edge.SourceIdentifier, edge.TargetIdentifier, StringComparison.Ordinal));
    }

    private static IEnumerable<NarrativeGraphLayoutEdge> ForwardEdges(
        NarrativeGraphLayoutRequest request)
    {
        var nodeIds = request.Nodes
            .Select(node => node.Identifier)
            .ToHashSet(StringComparer.Ordinal);
        return request.Edges.Where(edge => edge.Kind is
                NarrativeGraphLayoutEdgeKind.Flow
                or NarrativeGraphLayoutEdgeKind.EntryCandidate
                or NarrativeGraphLayoutEdgeKind.MenuTransition
                or NarrativeGraphLayoutEdgeKind.MenuChoice
                or NarrativeGraphLayoutEdgeKind.Choice
                or NarrativeGraphLayoutEdgeKind.Continuation
                or NarrativeGraphLayoutEdgeKind.CrossRegion
            && nodeIds.Contains(edge.SourceIdentifier)
            && nodeIds.Contains(edge.TargetIdentifier)
            && !string.Equals(edge.SourceIdentifier,
                edge.TargetIdentifier,
                StringComparison.Ordinal));
    }

    private static IReadOnlyDictionary<string, NarrativeGraphLayoutPoint>
        CreatePositions(
            NarrativeGraphLayoutRequest request,
            NarrativeGraphLayoutMode mode) => mode == NarrativeGraphLayoutMode.Compact
                ? CreateCompact(request)
                : CreateFlow(request);

    private static NormalizedLayoutRequest NormalizeLayoutProxies(
        NarrativeGraphLayoutRequest request)
    {
        var proxyByNode = request.Nodes
            .Where(node => !string.IsNullOrWhiteSpace(
                node.LayoutProxyIdentifier))
            .ToDictionary(
                node => node.Identifier,
                node => node.LayoutProxyIdentifier!,
                StringComparer.Ordinal);
        if (proxyByNode.Count == 0)
        {
            return new NormalizedLayoutRequest(
                request,
                proxyByNode);
        }

        string Resolve(string identifier)
        {
            var current = identifier;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (proxyByNode.TryGetValue(current, out var proxy))
            {
                if (!visited.Add(current))
                {
                    throw new ArgumentException(
                        "Layout proxy relationships cannot contain a cycle.",
                        nameof(request));
                }

                current = proxy;
            }

            return current;
        }

        var nodes = request.Nodes
            .Where(node => !proxyByNode.ContainsKey(node.Identifier))
            .Select(node => node with { LayoutProxyIdentifier = null })
            .ToArray();
        var edges = request.Edges
            .Select(edge => edge with
            {
                SourceIdentifier = Resolve(edge.SourceIdentifier),
                TargetIdentifier = Resolve(edge.TargetIdentifier),
            })
            .Where(edge => !string.Equals(
                edge.SourceIdentifier,
                edge.TargetIdentifier,
                StringComparison.Ordinal))
            .GroupBy(edge => (
                edge.SourceIdentifier,
                edge.TargetIdentifier,
                edge.Kind))
            .Select(group => group
                .OrderByDescending(edge => edge.IsProven)
                .ThenBy(edge => edge.Order ?? int.MaxValue)
                .First())
            .ToArray();
        var activeIds = nodes.Select(node => node.Identifier)
            .ToHashSet(StringComparer.Ordinal);
        var exchanges = request.Exchanges
            .Select(exchange => new NarrativeGraphLayoutExchange(
                exchange.ExchangeKey,
                Resolve(exchange.AnchorIdentifier),
                exchange.MemberNodeIdentifiers
                    .Select(Resolve)
                    .Where(activeIds.Contains),
                exchange.GroupKey,
                exchange.OrderKey))
            .Where(exchange => exchange.MemberNodeIdentifiers.Contains(
                exchange.AnchorIdentifier,
                StringComparer.Ordinal))
            .ToArray();
        var clusters = request.Clusters
            .Select(cluster => new NarrativeGraphLayoutCluster(
                cluster.ClusterKey,
                cluster.Kind,
                cluster.MemberNodeIdentifiers.Select(Resolve)
                    .Where(activeIds.Contains),
                cluster.Label,
                cluster.ParentClusterKey,
                cluster.OrderKey))
            .Where(cluster => cluster.MemberNodeIdentifiers.Count > 0)
            .ToArray();
        return new NormalizedLayoutRequest(
            new NarrativeGraphLayoutRequest(
                nodes,
                edges,
                exchanges,
                clusters,
                request.EnableDenseClusterPacking),
            proxyByNode);
    }

    private static bool ShouldPackDenseClusters(
        NarrativeGraphLayoutRequest request,
        NarrativeGraphLayoutResult result)
    {
        if (request.Nodes.Count >= DenseClusterNodeThreshold)
        {
            return true;
        }
        if (result.Positions.Count < 2)
        {
            return false;
        }
        var nodes = request.Nodes.ToDictionary(node => node.Identifier,
            StringComparer.Ordinal);
        var minX = result.Positions.Values.Min(point => point.X);
        var minY = result.Positions.Values.Min(point => point.Y);
        var maxX = result.Positions.Max(pair => pair.Value.X
            + NodeWidth(nodes[pair.Key]));
        var maxY = result.Positions.Max(pair => pair.Value.Y
            + NodeHeight(nodes[pair.Key]));
        var width = Math.Max(1, maxX - minX);
        var height = Math.Max(1, maxY - minY);
        return Math.Max(width / height, height / width) > DenseAspectThreshold;
    }

    private static NarrativeGraphLayoutResult PackDenseClusters(
        NarrativeGraphLayoutRequest request,
        NarrativeGraphLayoutResult result,
        NarrativeGraphLayoutMode mode)
    {
        var positions = result.Positions.ToDictionary(pair => pair.Key,
            pair => pair.Value, StringComparer.Ordinal);
        var nodes = request.Nodes.ToDictionary(node => node.Identifier,
            StringComparer.Ordinal);
        var maximumHeight = mode == NarrativeGraphLayoutMode.Compact
            ? CompactBandHeight
            : FlowBandHeight;
        var generatedBands = new Dictionary<string, GeneratedBand>(
            StringComparer.Ordinal);
        foreach (var conversation in request.Clusters
                     .Where(cluster => cluster.Kind
                         == NarrativeGraphLayoutClusterKind.Conversation)
                     .OrderBy(cluster => cluster.OrderKey,
                         StringComparer.Ordinal)
                     .ThenBy(cluster => cluster.ClusterKey,
                         StringComparer.Ordinal))
        {
            var members = conversation.MemberNodeIdentifiers
                .Where(positions.ContainsKey)
                .ToArray();
            if (members.Length == 0)
            {
                continue;
            }
            var originX = members.Min(id => positions[id].X);
            var originY = members.Min(id => positions[id].Y);
            var atoms = BuildDenseAtomicUnits(members, request, nodes)
                .Select(group => BoundsFor(group, positions, nodes))
                .OrderBy(atom => atom.Location.X)
                .ThenBy(atom => atom.Location.Y)
                .ThenBy(atom => atom.Identifiers[0], StringComparer.Ordinal)
                .ToArray();
            if (atoms.Sum(atom => atom.Height + NodeGap) <= maximumHeight)
            {
                continue;
            }

            var columnX = originX;
            var columnY = originY;
            var columnWidth = 0d;
            var band = 0;
            var bandMembers = new List<string>();
            void CompleteBand()
            {
                if (bandMembers.Count == 0)
                {
                    return;
                }
                var key = $"{conversation.ClusterKey}/band/{band}";
                generatedBands[key] = new GeneratedBand(
                    key,
                    band == 0
                        ? conversation.Label
                        : $"{conversation.Label} — continued {band + 1}",
                    conversation.ClusterKey,
                    bandMembers.ToArray());
                bandMembers.Clear();
                band++;
            }

            foreach (var atom in atoms)
            {
                if (columnY > originY
                    && columnY + atom.Height > originY + maximumHeight)
                {
                    CompleteBand();
                    columnX += columnWidth + ClusterGap;
                    columnY = originY;
                    columnWidth = 0;
                }
                Move(atom.Identifiers, positions,
                    columnX - atom.Location.X,
                    columnY - atom.Location.Y);
                bandMembers.AddRange(atom.Identifiers);
                columnY += atom.Height + NodeGap;
                columnWidth = Math.Max(columnWidth, atom.Width);
            }
            CompleteBand();
        }

        PackSectionChildren(request, positions, nodes, maximumHeight);
        PackSections(request, positions, nodes);

        var presentation = CalculatePresentationBounds(request, positions);
        var clusters = presentation.Clusters.ToDictionary(pair => pair.Key,
            pair => pair.Value, StringComparer.Ordinal);
        foreach (var band in generatedBands)
        {
            var bounds = BoundsFor(band.Value.MemberNodeIdentifiers,
                positions, nodes);
            clusters[band.Key] = new NarrativeGraphLayoutClusterBounds(
                band.Key,
                NarrativeGraphLayoutClusterKind.FlowBand,
                band.Value.Label,
                band.Value.ParentClusterKey,
                new NarrativeGraphLayoutPoint(
                    bounds.Location.X - GroupPadding,
                    bounds.Location.Y - GroupPadding - GroupHeader),
                bounds.Width + GroupPadding * 2,
                bounds.Height + GroupPadding * 2 + GroupHeader,
                band.Value.MemberNodeIdentifiers);
        }
        return new NarrativeGraphLayoutResult(positions, presentation.Groups)
        {
            Exchanges = presentation.Exchanges,
            Clusters = clusters,
        };
    }

    private static IReadOnlyList<IReadOnlyList<string>> BuildDenseAtomicUnits(
        IReadOnlyList<string> members,
        NarrativeGraphLayoutRequest request,
        IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes)
    {
        var memberSet = members.ToHashSet(StringComparer.Ordinal);
        var parent = members.ToDictionary(id => id, id => id,
            StringComparer.Ordinal);
        string Find(string id)
        {
            var current = id;
            while (!string.Equals(parent[current], current,
                       StringComparison.Ordinal))
            {
                current = parent[current];
            }
            var root = current;
            current = id;
            while (!string.Equals(parent[current], current,
                       StringComparison.Ordinal))
            {
                var next = parent[current];
                parent[current] = root;
                current = next;
            }
            return root;
        }
        void Union(IEnumerable<string> values)
        {
            var ids = values.Where(memberSet.Contains).Distinct(
                StringComparer.Ordinal).ToArray();
            if (ids.Length < 2)
            {
                return;
            }
            var root = Find(ids[0]);
            foreach (var id in ids.Skip(1))
            {
                parent[Find(id)] = root;
            }
        }

        foreach (var exchange in request.Exchanges)
        {
            Union(exchange.MemberNodeIdentifiers);
        }
        var cycleEdges = request.Edges.Where(edge =>
                memberSet.Contains(edge.SourceIdentifier)
                && memberSet.Contains(edge.TargetIdentifier)
                && edge.Kind is NarrativeGraphLayoutEdgeKind.Flow
                    or NarrativeGraphLayoutEdgeKind.MenuTransition
                    or NarrativeGraphLayoutEdgeKind.MenuChoice
                    or NarrativeGraphLayoutEdgeKind.Choice
                    or NarrativeGraphLayoutEdgeKind.Continuation
                    or NarrativeGraphLayoutEdgeKind.Return)
            .Select(edge => (
                Source: edge.SourceIdentifier,
                Target: edge.TargetIdentifier,
                IsReturn: edge.Kind == NarrativeGraphLayoutEdgeKind.Return))
            .ToArray();
        foreach (var component in StronglyConnectedComponents(
                     members,
                     cycleEdges,
                     nodes))
        {
            Union(component);
        }
        return members.GroupBy(Find, StringComparer.Ordinal)
            .Select(group => (IReadOnlyList<string>)group.ToArray())
            .ToArray();
    }

    private static void PackSectionChildren(
        NarrativeGraphLayoutRequest request,
        Dictionary<string, NarrativeGraphLayoutPoint> positions,
        IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes,
        double maximumHeight)
    {
        foreach (var section in request.Clusters
                     .Where(cluster => cluster.Kind
                         == NarrativeGraphLayoutClusterKind.Section)
                     .OrderBy(cluster => cluster.OrderKey,
                         StringComparer.Ordinal))
        {
            var children = request.Clusters
                .Where(cluster => cluster.Kind
                    == NarrativeGraphLayoutClusterKind.Conversation
                    && cluster.ParentClusterKey == section.ClusterKey)
                .OrderBy(cluster => cluster.OrderKey, StringComparer.Ordinal)
                .ThenBy(cluster => cluster.ClusterKey, StringComparer.Ordinal)
                .Select(cluster => BoundsFor(
                    cluster.MemberNodeIdentifiers.Where(positions.ContainsKey)
                        .ToArray(), positions, nodes))
                .Where(bounds => bounds.Identifiers.Count > 0)
                .ToArray();
            if (children.Length < 2)
            {
                continue;
            }
            var originX = children.Min(value => value.Location.X);
            var originY = children.Min(value => value.Location.Y);
            var x = originX;
            var y = originY;
            var columnWidth = 0d;
            foreach (var child in children)
            {
                if (y > originY && y + child.Height > originY + maximumHeight)
                {
                    x += columnWidth + ClusterGap;
                    y = originY;
                    columnWidth = 0;
                }
                Move(child.Identifiers, positions,
                    x - child.Location.X, y - child.Location.Y);
                y += child.Height + ClusterGap;
                columnWidth = Math.Max(columnWidth, child.Width);
            }
        }
    }

    private static void PackSections(
        NarrativeGraphLayoutRequest request,
        Dictionary<string, NarrativeGraphLayoutPoint> positions,
        IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes)
    {
        var sections = request.Clusters
            .Where(cluster => cluster.Kind
                == NarrativeGraphLayoutClusterKind.Section)
            .OrderBy(cluster => cluster.OrderKey, StringComparer.Ordinal)
            .ThenBy(cluster => cluster.ClusterKey, StringComparer.Ordinal)
            .Select(cluster => BoundsFor(
                cluster.MemberNodeIdentifiers.Where(positions.ContainsKey)
                    .ToArray(), positions, nodes))
            .Where(bounds => bounds.Identifiers.Count > 0)
            .ToArray();
        if (sections.Length < 2)
        {
            return;
        }
        var totalArea = sections.Sum(section =>
            (section.Width + ClusterGap) * (section.Height + ClusterGap));
        var targetWidth = Math.Max(1600, Math.Sqrt(totalArea * 1.6));
        var originX = sections.Min(value => value.Location.X);
        var originY = sections.Min(value => value.Location.Y);
        var x = originX;
        var y = originY;
        var rowHeight = 0d;
        foreach (var section in sections)
        {
            if (x > originX && x + section.Width > originX + targetWidth)
            {
                x = originX;
                y += rowHeight + ClusterGap;
                rowHeight = 0;
            }
            Move(section.Identifiers, positions,
                x - section.Location.X, y - section.Location.Y);
            x += section.Width + ClusterGap;
            rowHeight = Math.Max(rowHeight, section.Height);
        }
    }

    private static IReadOnlyDictionary<string,
        NarrativeGraphLayoutClusterBounds> CalculateClusterBounds(
        NarrativeGraphLayoutRequest request,
        IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> positions)
    {
        var nodes = request.Nodes.ToDictionary(node => node.Identifier,
            StringComparer.Ordinal);
        var result = new Dictionary<string,
            NarrativeGraphLayoutClusterBounds>(StringComparer.Ordinal);
        foreach (var cluster in request.Clusters)
        {
            var members = cluster.MemberNodeIdentifiers
                .Where(id => positions.ContainsKey(id) && nodes.ContainsKey(id))
                .ToArray();
            if (members.Length == 0)
            {
                continue;
            }
            var bounds = BoundsFor(members, positions, nodes);
            result[cluster.ClusterKey] = new NarrativeGraphLayoutClusterBounds(
                cluster.ClusterKey,
                cluster.Kind,
                cluster.Label,
                cluster.ParentClusterKey,
                new NarrativeGraphLayoutPoint(
                    bounds.Location.X - GroupPadding,
                    bounds.Location.Y - GroupPadding - GroupHeader),
                bounds.Width + GroupPadding * 2,
                bounds.Height + GroupPadding * 2 + GroupHeader,
                members);
        }
        return result;
    }

    private static NodeBounds BoundsFor(
        IReadOnlyList<string> identifiers,
        IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> positions,
        IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes)
    {
        if (identifiers.Count == 0)
        {
            return new NodeBounds([], new NarrativeGraphLayoutPoint(0, 0), 0, 0);
        }
        var minX = identifiers.Min(id => positions[id].X);
        var minY = identifiers.Min(id => positions[id].Y);
        var maxX = identifiers.Max(id => positions[id].X + NodeWidth(nodes[id]));
        var maxY = identifiers.Max(id => positions[id].Y + NodeHeight(nodes[id]));
        return new NodeBounds(identifiers,
            new NarrativeGraphLayoutPoint(minX, minY),
            maxX - minX, maxY - minY);
    }

    private static void Move(
        IEnumerable<string> identifiers,
        IDictionary<string, NarrativeGraphLayoutPoint> positions,
        double deltaX,
        double deltaY)
    {
        foreach (var identifier in identifiers)
        {
            var current = positions[identifier];
            positions[identifier] = new NarrativeGraphLayoutPoint(
                SnapUp(current.X + deltaX),
                SnapUp(current.Y + deltaY));
        }
    }

    private static IReadOnlyDictionary<string,
        NarrativeGraphLayoutExchangeBounds> CalculateExchangeBounds(
            NarrativeGraphLayoutRequest request,
            IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> positions,
            IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes)
    {
        var result = new Dictionary<string,
            NarrativeGraphLayoutExchangeBounds>(StringComparer.Ordinal);
        foreach (var exchange in request.Exchanges)
        {
            var members = exchange.MemberNodeIdentifiers
                .Where(id => positions.ContainsKey(id)
                    && nodes.ContainsKey(id))
                .ToArray();
            if (members.Length == 0)
            {
                continue;
            }

            var minX = members.Min(id => positions[id].X);
            var minY = members.Min(id => positions[id].Y);
            var maxX = members.Max(id => positions[id].X
                + NodeWidth(nodes[id]));
            var maxY = members.Max(id => positions[id].Y
                + NodeHeight(nodes[id]));
            result[exchange.ExchangeKey] =
                new NarrativeGraphLayoutExchangeBounds(
                    exchange.ExchangeKey,
                    new NarrativeGraphLayoutPoint(
                        minX - ExchangePadding,
                        minY - ExchangePadding - ExchangeHeader),
                    Math.Max(220, maxX - minX + ExchangePadding * 2),
                    Math.Max(100, maxY - minY + ExchangePadding * 2
                        + ExchangeHeader));
        }

        return result;
    }

    private static ExchangeArrangement ArrangeExchanges(
        NarrativeGraphLayoutRequest request,
        NarrativeGraphLayoutMode mode)
    {
        var nodes = request.Nodes.ToDictionary(
            node => node.Identifier,
            StringComparer.Ordinal);
        var exchangeByNode = request.Exchanges
            .SelectMany(exchange => exchange.MemberNodeIdentifiers.Select(
                nodeId => (nodeId, exchange.ExchangeKey)))
            .ToDictionary(pair => pair.nodeId, pair => pair.ExchangeKey,
                StringComparer.Ordinal);
        var units = request.Exchanges
            .OrderBy(exchange => exchange.OrderKey ?? exchange.ExchangeKey,
                StringComparer.Ordinal)
            .Select(exchange => CreateExchangeUnit(
                exchange,
                request,
                nodes,
                mode))
            .Concat(request.Nodes
                .Where(node => !exchangeByNode.ContainsKey(node.Identifier))
                .OrderBy(node => OrderKey(node), StringComparer.Ordinal)
                .Select(CreateStandaloneExchangeUnit))
            .ToArray();
        var unitByNode = units
            .SelectMany(unit => unit.NodeIds.Select(nodeId => (nodeId, unit)))
            .ToDictionary(pair => pair.nodeId, pair => pair.unit,
                StringComparer.Ordinal);
        var macroNodes = units.Select(unit => new NarrativeGraphLayoutNode(
            unit.Key,
            NarrativeGraphLayoutNodeKind.Content,
            unit.Key,
            unit.OrderKey,
            unit.Width,
            unit.Height)).ToArray();
        var macroEdges = request.Edges
            .Where(edge => unitByNode.ContainsKey(edge.SourceIdentifier)
                && unitByNode.ContainsKey(edge.TargetIdentifier)
                && !string.Equals(
                    unitByNode[edge.SourceIdentifier].Key,
                    unitByNode[edge.TargetIdentifier].Key,
                    StringComparison.Ordinal)
                && IsMacroEdge(edge.Kind))
            .Select(edge => edge with
            {
                SourceIdentifier = unitByNode[edge.SourceIdentifier].Key,
                TargetIdentifier = unitByNode[edge.TargetIdentifier].Key,
            })
            .GroupBy(edge => (
                edge.SourceIdentifier,
                edge.TargetIdentifier,
                edge.Kind))
            .Select(group => group
                .OrderBy(edge => edge.Order ?? int.MaxValue)
                .ThenByDescending(edge => edge.IsProven)
                .First())
            .ToArray();
        var macroPositions = CreatePositions(
            new NarrativeGraphLayoutRequest(macroNodes, macroEdges),
            mode);
        var positions = new Dictionary<string, NarrativeGraphLayoutPoint>(
            StringComparer.Ordinal);
        var exchanges = new Dictionary<string,
            NarrativeGraphLayoutExchangeBounds>(StringComparer.Ordinal);
        foreach (var unit in units)
        {
            var macro = macroPositions[unit.Key];
            foreach (var nodeId in unit.NodeIds)
            {
                var local = unit.Positions[nodeId];
                positions[nodeId] = new NarrativeGraphLayoutPoint(
                    SnapUp(macro.X + local.X),
                    SnapUp(macro.Y + local.Y));
            }

            if (unit.ExchangeKey is not null)
            {
                exchanges[unit.ExchangeKey] =
                    new NarrativeGraphLayoutExchangeBounds(
                        unit.ExchangeKey,
                        new NarrativeGraphLayoutPoint(
                            SnapUp(macro.X),
                            SnapUp(macro.Y)),
                        unit.Width,
                        unit.Height);
            }
        }

        return new ExchangeArrangement(positions, exchanges);
    }

    private static ExchangeLayoutUnit CreateExchangeUnit(
        NarrativeGraphLayoutExchange exchange,
        NarrativeGraphLayoutRequest request,
        IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes,
        NarrativeGraphLayoutMode mode)
    {
        var memberIds = exchange.MemberNodeIdentifiers
            .ToHashSet(StringComparer.Ordinal);
        var members = exchange.MemberNodeIdentifiers
            .Select(id => nodes[id])
            .ToArray();
        var anchor = nodes[exchange.AnchorIdentifier];
        var responses = OrderedExchangeResponses(
            members.Where(node =>
                node.Role == NarrativeGraphLayoutNodeRole.Response
                && node.Identifier != anchor.Identifier),
            request.Edges.Where(edge =>
                memberIds.Contains(edge.SourceIdentifier)
                && memberIds.Contains(edge.TargetIdentifier)),
            nodes);
        var positions = new Dictionary<string, NarrativeGraphLayoutPoint>(
            StringComparer.Ordinal)
        {
            [anchor.Identifier] = new(ExchangePadding,
                ExchangePadding + ExchangeHeader),
        };
        var responseX = SnapUp(ExchangePadding + NodeWidth(anchor) + ColumnGap);
        var responseY = ExchangePadding + ExchangeHeader;
        var gatesByTarget = request.Edges
            .Where(edge => edge.Kind == NarrativeGraphLayoutEdgeKind.Gate
                && memberIds.Contains(edge.SourceIdentifier)
                && memberIds.Contains(edge.TargetIdentifier)
                && nodes[edge.SourceIdentifier].Kind
                    == NarrativeGraphLayoutNodeKind.Condition)
            .GroupBy(edge => edge.TargetIdentifier, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(edge => edge.SourceIdentifier)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(id => OrderKey(nodes[id]), StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);

        void PlaceGates(string targetIdentifier)
        {
            if (!gatesByTarget.TryGetValue(targetIdentifier, out var gates))
            {
                return;
            }

            var target = positions[targetIdentifier];
            var y = target.Y + NodeHeight(nodes[targetIdentifier])
                + ConditionGap;
            foreach (var gateId in gates)
            {
                positions[gateId] = new NarrativeGraphLayoutPoint(
                    target.X + ConditionIndent,
                    SnapUp(y));
                y = SnapUp(y + NodeHeight(nodes[gateId]) + ConditionGap);
            }
        }

        PlaceGates(anchor.Identifier);
        foreach (var response in responses)
        {
            positions[response.Identifier] = new NarrativeGraphLayoutPoint(
                responseX,
                SnapUp(responseY));
            PlaceGates(response.Identifier);
            var responseBottom = positions[response.Identifier].Y
                + NodeHeight(response);
            var gateBottom = gatesByTarget
                .GetValueOrDefault(response.Identifier, [])
                .Where(positions.ContainsKey)
                .Select(id => positions[id].Y + NodeHeight(nodes[id]))
                .DefaultIfEmpty(responseBottom)
                .Max();
            responseY = SnapUp(Math.Max(responseBottom, gateBottom)
                + (mode == NarrativeGraphLayoutMode.Compact ? 20 : NodeGap));
        }

        var remaining = members
            .Where(node => !positions.ContainsKey(node.Identifier))
            .OrderBy(node => OrderKey(node), StringComparer.Ordinal)
            .ToArray();
        var remainingX = responses.Count > 0
            ? responseX
            : SnapUp(ExchangePadding + NodeWidth(anchor) + ColumnGap);
        foreach (var node in remaining)
        {
            positions[node.Identifier] = new NarrativeGraphLayoutPoint(
                remainingX,
                SnapUp(responseY));
            responseY = SnapUp(responseY + NodeHeight(node) + NodeGap);
        }

        var maxX = positions.Max(pair => pair.Value.X
            + NodeWidth(nodes[pair.Key]));
        var maxY = positions.Max(pair => pair.Value.Y
            + NodeHeight(nodes[pair.Key]));
        return new ExchangeLayoutUnit(
            $"\u001fexchange:{exchange.ExchangeKey}",
            exchange.ExchangeKey,
            exchange.OrderKey ?? OrderKey(anchor),
            exchange.MemberNodeIdentifiers,
            positions,
            Math.Max(220, maxX + ExchangePadding),
            Math.Max(100, maxY + ExchangePadding));
    }

    private static IReadOnlyList<NarrativeGraphLayoutNode>
        OrderedExchangeResponses(
            IEnumerable<NarrativeGraphLayoutNode> responseNodes,
            IEnumerable<NarrativeGraphLayoutEdge> edges,
            IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes)
    {
        var responses = responseNodes.ToDictionary(
            node => node.Identifier,
            StringComparer.Ordinal);
        var outgoing = responses.Keys.ToDictionary(
            id => id,
            _ => new List<NarrativeGraphLayoutEdge>(),
            StringComparer.Ordinal);
        var incoming = responses.Keys.ToDictionary(
            id => id,
            _ => 0,
            StringComparer.Ordinal);
        foreach (var edge in edges.Where(edge => edge.Kind
                     == NarrativeGraphLayoutEdgeKind.Continuation
                && responses.ContainsKey(edge.SourceIdentifier)
                && responses.ContainsKey(edge.TargetIdentifier)))
        {
            outgoing[edge.SourceIdentifier].Add(edge);
            incoming[edge.TargetIdentifier]++;
        }

        var ready = new SortedSet<(string OrderKey, string Identifier)>(
            Comparer<(string OrderKey, string Identifier)>.Create((left, right) =>
            {
                var comparison = string.CompareOrdinal(
                    left.OrderKey,
                    right.OrderKey);
                return comparison != 0
                    ? comparison
                    : string.CompareOrdinal(left.Identifier, right.Identifier);
            }));
        foreach (var id in responses.Keys.Where(id => incoming[id] == 0))
        {
            ready.Add((OrderKey(nodes[id]), id));
        }

        var result = new List<NarrativeGraphLayoutNode>();
        while (ready.Count > 0)
        {
            var current = ready.Min;
            ready.Remove(current);
            result.Add(responses[current.Identifier]);
            foreach (var edge in outgoing[current.Identifier]
                         .OrderBy(edge => edge.Order ?? int.MaxValue)
                         .ThenBy(edge => OrderKey(nodes[edge.TargetIdentifier]),
                             StringComparer.Ordinal))
            {
                incoming[edge.TargetIdentifier]--;
                if (incoming[edge.TargetIdentifier] == 0)
                {
                    ready.Add((OrderKey(nodes[edge.TargetIdentifier]),
                        edge.TargetIdentifier));
                }
            }
        }

        result.AddRange(responses.Values
            .Where(node => result.All(value => value.Identifier
                != node.Identifier))
            .OrderBy(node => OrderKey(node), StringComparer.Ordinal)
            .ThenBy(node => node.Identifier, StringComparer.Ordinal));
        return result;
    }

    private static ExchangeLayoutUnit CreateStandaloneExchangeUnit(
        NarrativeGraphLayoutNode node) => new(
            $"\u001fnode:{node.Identifier}",
            null,
            OrderKey(node),
            [node.Identifier],
            new Dictionary<string, NarrativeGraphLayoutPoint>(
                StringComparer.Ordinal)
            {
                [node.Identifier] = new(0, 0),
            },
            NodeWidth(node),
            NodeHeight(node));

    private static GroupArrangement ArrangeGroups(
        NarrativeGraphLayoutRequest request,
        NarrativeGraphLayoutMode mode)
    {
        // Regions are layout units, not a post-processing decoration: first
        // solve each local conversation, then solve the proven relationships
        // between those units.  This keeps a long conversation compact while
        // retaining the graph's authoritative node identities and edges.
        var exchangeByNode = request.Exchanges
            .SelectMany(exchange => exchange.MemberNodeIdentifiers.Select(
                nodeId => (nodeId, exchange.ExchangeKey)))
            .ToDictionary(pair => pair.nodeId, pair => pair.ExchangeKey,
                StringComparer.Ordinal);
        var units = request.Nodes
            .GroupBy(node => LayoutUnitKey(node, exchangeByNode),
                StringComparer.Ordinal)
            .Select(group => CreateLayoutUnit(
                group.OrderBy(node => OrderKey(node), StringComparer.Ordinal)
                    .ThenBy(node => node.Identifier, StringComparer.Ordinal)
                    .ToArray(),
                request,
                mode))
            .OrderBy(unit => unit.OrderKey, StringComparer.Ordinal)
            .ThenBy(unit => unit.Key, StringComparer.Ordinal)
            .ToArray();
        if (units.Length == 0)
        {
            return new GroupArrangement(
                new Dictionary<string, NarrativeGraphLayoutPoint>(
                    StringComparer.Ordinal),
                new Dictionary<string, NarrativeGraphLayoutGroupBounds>(
                    StringComparer.Ordinal),
                new Dictionary<string, NarrativeGraphLayoutExchangeBounds>(
                    StringComparer.Ordinal));
        }

        var unitByNode = units
            .SelectMany(unit => unit.NodeIds.Select(nodeId => (nodeId, unit)))
            .ToDictionary(pair => pair.nodeId, pair => pair.unit,
                StringComparer.Ordinal);
        var macroNodes = units
            .Select(unit => new NarrativeGraphLayoutNode(
                unit.Key,
                NarrativeGraphLayoutNodeKind.Content,
                unit.GroupKey ?? unit.Key,
                unit.OrderKey,
                unit.Width,
                unit.Height))
            .ToArray();
        var macroEdges = request.Edges
            .Where(edge => edge.IsProven
                && unitByNode.TryGetValue(edge.SourceIdentifier,
                    out var sourceUnit)
                && unitByNode.TryGetValue(edge.TargetIdentifier,
                    out var targetUnit)
                && !string.Equals(sourceUnit.Key, targetUnit.Key,
                    StringComparison.Ordinal)
                && IsMacroEdge(edge.Kind))
            .Select(edge => new NarrativeGraphLayoutEdge(
                unitByNode[edge.SourceIdentifier].Key,
                unitByNode[edge.TargetIdentifier].Key,
                edge.Kind,
                edge.Order,
                edge.IsProven))
            .GroupBy(edge => (edge.SourceIdentifier, edge.TargetIdentifier,
                edge.Kind))
            .Select(group => group
                .OrderBy(edge => edge.Order ?? int.MaxValue)
                .First())
            .OrderBy(edge => edge.SourceIdentifier, StringComparer.Ordinal)
            .ThenBy(edge => edge.TargetIdentifier, StringComparer.Ordinal)
            .ThenBy(edge => edge.Kind)
            .ToArray();
        var macroRequest = new NarrativeGraphLayoutRequest(
            macroNodes,
            macroEdges);
        var hasForwardMacroEdges = macroEdges.Any(edge =>
            edge.Kind is NarrativeGraphLayoutEdgeKind.Flow
                or NarrativeGraphLayoutEdgeKind.Choice
                or NarrativeGraphLayoutEdgeKind.Continuation
                or NarrativeGraphLayoutEdgeKind.CrossRegion);
        var macroPositions = CreatePositions(
            macroRequest,
            hasForwardMacroEdges
                ? mode
                : NarrativeGraphLayoutMode.Compact);
        var positions = new Dictionary<string, NarrativeGraphLayoutPoint>(
            StringComparer.Ordinal);
        var groups = new Dictionary<string, NarrativeGraphLayoutGroupBounds>(
            StringComparer.Ordinal);
        var exchanges = new Dictionary<string,
            NarrativeGraphLayoutExchangeBounds>(StringComparer.Ordinal);

        foreach (var unit in units)
        {
            var macroPosition = macroPositions[unit.Key];
            foreach (var nodeId in unit.NodeIds)
            {
                var localPosition = unit.LocalPositions[nodeId];
                positions[nodeId] = new NarrativeGraphLayoutPoint(
                    SnapUp(macroPosition.X + unit.ContentOffsetX
                        + localPosition.X),
                    SnapUp(macroPosition.Y + unit.ContentOffsetY
                        + localPosition.Y));
            }

            if (unit.GroupKey is not null)
            {
                groups[unit.GroupKey] = new NarrativeGraphLayoutGroupBounds(
                    unit.GroupKey,
                    new NarrativeGraphLayoutPoint(
                        SnapUp(macroPosition.X),
                        SnapUp(macroPosition.Y)),
                    unit.Width,
                    unit.Height);
            }

            foreach (var exchange in unit.LocalExchanges.Values)
            {
                exchanges[exchange.ExchangeKey] =
                    new NarrativeGraphLayoutExchangeBounds(
                        exchange.ExchangeKey,
                        new NarrativeGraphLayoutPoint(
                            SnapUp(macroPosition.X + unit.ContentOffsetX
                                + exchange.Location.X),
                            SnapUp(macroPosition.Y + unit.ContentOffsetY
                                + exchange.Location.Y)),
                        exchange.Width,
                        exchange.Height);
            }
        }

        return new GroupArrangement(positions, groups, exchanges);
    }

    private static LayoutUnit CreateLayoutUnit(
        IReadOnlyList<NarrativeGraphLayoutNode> members,
        NarrativeGraphLayoutRequest request,
        NarrativeGraphLayoutMode mode)
    {
        var memberIds = members
            .Select(node => node.Identifier)
            .ToHashSet(StringComparer.Ordinal);
        var localNodes = members
            .Select(node => node with
            {
                OrderKey = string.IsNullOrWhiteSpace(node.GroupOrderKey)
                    ? node.OrderKey
                    : node.GroupOrderKey,
                GroupKey = null,
                GroupOrderKey = null,
            })
            .ToArray();
        var localEdges = request.Edges
            .Where(edge => memberIds.Contains(edge.SourceIdentifier)
                && memberIds.Contains(edge.TargetIdentifier))
            .ToArray();
        var exchanges = request.Exchanges
            .Where(exchange => exchange.MemberNodeIdentifiers.Any(
                memberIds.Contains))
            .Select(exchange => new NarrativeGraphLayoutExchange(
                exchange.ExchangeKey,
                exchange.AnchorIdentifier,
                exchange.MemberNodeIdentifiers.Where(memberIds.Contains),
                groupKey: null,
                orderKey: exchange.OrderKey))
            .Where(exchange => exchange.MemberNodeIdentifiers.Contains(
                exchange.AnchorIdentifier, StringComparer.Ordinal))
            .ToArray();
        var localRequest = new NarrativeGraphLayoutRequest(
            localNodes,
            localEdges,
            exchanges);
        var generatedResult = exchanges.Length == 0
            ? new ExchangeArrangement(
                CreatePositions(localRequest, mode),
                new Dictionary<string, NarrativeGraphLayoutExchangeBounds>(
                    StringComparer.Ordinal))
            : ArrangeExchanges(localRequest, mode);
        var generated = generatedResult.Positions;
        var minX = generated.Values.Min(point => point.X);
        var minY = generated.Values.Min(point => point.Y);
        var localPositions = generated.ToDictionary(
            pair => pair.Key,
            pair => new NarrativeGraphLayoutPoint(
                pair.Value.X - minX,
                pair.Value.Y - minY),
            StringComparer.Ordinal);
        var membersById = members.ToDictionary(
            node => node.Identifier,
            StringComparer.Ordinal);
        var localExchanges = generatedResult.Exchanges.ToDictionary(
            pair => pair.Key,
            pair => pair.Value with
            {
                Location = new NarrativeGraphLayoutPoint(
                    pair.Value.Location.X - minX,
                    pair.Value.Location.Y - minY),
            },
            StringComparer.Ordinal);
        var maxX = localPositions.Max(pair =>
            pair.Value.X + NodeWidth(membersById[pair.Key]));
        var maxY = localPositions.Max(pair =>
            pair.Value.Y + NodeHeight(membersById[pair.Key]));
        if (localExchanges.Count > 0)
        {
            maxX = Math.Max(maxX, localExchanges.Values.Max(value =>
                value.Location.X + value.Width));
            maxY = Math.Max(maxY, localExchanges.Values.Max(value =>
                value.Location.Y + value.Height));
        }
        var groupKey = members
            .Select(node => node.GroupKey)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        var isGrouped = groupKey is not null;
        var width = isGrouped
            ? Math.Max(220, maxX + GroupPadding * 2)
            : maxX;
        var height = isGrouped
            ? Math.Max(100, maxY + GroupPadding * 2 + GroupHeader)
            : maxY;
        var orderKey = members
            .Select(node => node.GroupOrderKey ?? node.OrderKey
                ?? node.Identifier)
            .OrderBy(value => value, StringComparer.Ordinal)
            .First();
        var unitKey = groupKey is not null
            ? $"\u001fgroup:{groupKey}"
            : exchanges.FirstOrDefault() is { } exchange
                ? $"\u001fexchange:{exchange.ExchangeKey}"
                : $"\u001fnode:{members[0].Identifier}";
        return new LayoutUnit(
            unitKey,
            groupKey,
            orderKey,
            members.Select(node => node.Identifier).ToArray(),
            localPositions,
            localExchanges,
            width,
            height,
            isGrouped ? GroupPadding : 0,
            isGrouped ? GroupPadding + GroupHeader : 0);
    }

    private static string LayoutUnitKey(
        NarrativeGraphLayoutNode node,
        IReadOnlyDictionary<string, string> exchangeByNode) =>
        !string.IsNullOrWhiteSpace(node.GroupKey)
            ? $"\u001fgroup:{node.GroupKey}"
            : exchangeByNode.TryGetValue(node.Identifier, out var exchangeKey)
                ? $"\u001fexchange:{exchangeKey}"
                : $"\u001fnode:{node.Identifier}";

    private static bool IsMacroEdge(NarrativeGraphLayoutEdgeKind kind) =>
        kind is NarrativeGraphLayoutEdgeKind.Flow
            or NarrativeGraphLayoutEdgeKind.EntryCandidate
            or NarrativeGraphLayoutEdgeKind.MenuTransition
            or NarrativeGraphLayoutEdgeKind.MenuChoice
            or NarrativeGraphLayoutEdgeKind.Choice
            or NarrativeGraphLayoutEdgeKind.Continuation
            or NarrativeGraphLayoutEdgeKind.CrossRegion
            or NarrativeGraphLayoutEdgeKind.Return;

    private static string ComponentOrderKey(
        IEnumerable<string> nodeIds,
        IReadOnlyDictionary<string, NarrativeGraphLayoutNode> nodes) =>
        nodeIds.Select(id => OrderKey(nodes[id]))
            .OrderBy(value => value, StringComparer.Ordinal)
            .First();

    private static string OrderKey(NarrativeGraphLayoutNode node) =>
        NaturalOrderKey(node.OrderKey ?? node.Identifier);

    private static string NaturalOrderKey(string value)
    {
        var result = new System.Text.StringBuilder(value.Length + 16);
        for (var index = 0; index < value.Length;)
        {
            if (!char.IsDigit(value[index]))
            {
                result.Append(value[index]);
                index++;
                continue;
            }

            var start = index;
            while (index < value.Length && char.IsDigit(value[index]))
            {
                index++;
            }

            var digits = value[start..index].TrimStart('0');
            if (digits.Length == 0)
            {
                digits = "0";
            }
            result.Append('\u001e');
            result.Append(digits.Length.ToString("D4",
                System.Globalization.CultureInfo.InvariantCulture));
            result.Append(digits);
            result.Append('\u001f');
        }

        return result.ToString();
    }

    private static double NodeWidth(NarrativeGraphLayoutNode node) =>
        node.EstimatedWidth > 0 ? node.EstimatedWidth : EstimatedNodeWidth;

    private static double NodeHeight(NarrativeGraphLayoutNode node) =>
        node.EstimatedHeight > 0
            ? node.EstimatedHeight
            : EstimateNodeHeight(node.Label);

    private static double SnapUp(double value) =>
        Math.Ceiling(value / LayoutGridSize) * LayoutGridSize;

    private sealed record GroupArrangement(
        IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> Positions,
        IReadOnlyDictionary<string, NarrativeGraphLayoutGroupBounds> Groups,
        IReadOnlyDictionary<string, NarrativeGraphLayoutExchangeBounds>
            Exchanges);

    private sealed record ExchangeArrangement(
        IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> Positions,
        IReadOnlyDictionary<string, NarrativeGraphLayoutExchangeBounds>
            Exchanges);

    private sealed record ExchangeLayoutUnit(
        string Key,
        string? ExchangeKey,
        string OrderKey,
        IReadOnlyList<string> NodeIds,
        IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> Positions,
        double Width,
        double Height);

    private sealed record NormalizedLayoutRequest(
        NarrativeGraphLayoutRequest Request,
        IReadOnlyDictionary<string, string> ProxyByNode);

    private sealed record LayoutUnit(
        string Key,
        string? GroupKey,
        string OrderKey,
        IReadOnlyList<string> NodeIds,
        IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> LocalPositions,
        IReadOnlyDictionary<string, NarrativeGraphLayoutExchangeBounds>
            LocalExchanges,
        double Width,
        double Height,
        double ContentOffsetX,
        double ContentOffsetY);

    private sealed record ComponentLayout(
        IReadOnlyDictionary<string, NarrativeGraphLayoutPoint> Positions,
        double Width,
        double Height,
        string OrderKey);

    private sealed record NodeBounds(
        IReadOnlyList<string> Identifiers,
        NarrativeGraphLayoutPoint Location,
        double Width,
        double Height);

    private sealed record GeneratedBand(
        string Key,
        string Label,
        string ParentClusterKey,
        IReadOnlyList<string> MemberNodeIdentifiers);
}
