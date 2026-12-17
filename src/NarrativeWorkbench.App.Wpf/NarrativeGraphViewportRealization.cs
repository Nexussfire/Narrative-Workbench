using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public interface INarrativeGraphViewportRealization
{
    ObservableCollection<NarrativeGraphNodeViewData> RealizedNodes { get; }

    ObservableCollection<NarrativeGraphConnectionViewData>
        RealizedConnections { get; }

    ObservableCollection<NarrativeGraphSimplifiedConnectionViewData>
        SimplifiedConnections { get; }

    void UpdateViewport(
        Rect logicalViewport,
        NarrativeGraphConnectionZoomTier zoomTier);

    void EnsureNodeRealized(NarrativeGraphNodeViewData node);

    Rect LogicalGraphBounds { get; }
}

/// <summary>
/// Keeps the complete graph model independent from the comparatively expensive
/// Nodify/WPF presentation set.  The index is deliberately presentation-only;
/// it never owns node identity, position, selection, or persistence.
/// </summary>
internal sealed class NarrativeGraphViewportRealization : IDisposable
{
    private const double MinimumOverscan = 600;
    private const double EnterOverscanFactor = 0.75;
    private const double RetainOverscanFactor = 1.25;
    private const double SpatialCellSize = 800;
    private const double OverviewNodeWidth = 230;
    private const double OverviewNodeHeight = 72;

    private readonly ObservableCollection<NarrativeGraphNodeViewData> _nodes;
    private readonly ObservableCollection<NarrativeGraphConnectionViewData>
        _connections;
    private readonly HashSet<NarrativeGraphNodeViewData> _pinned = [];
    private readonly Dictionary<NarrativeGraphNodeViewData, Rect> _bounds = [];
    private readonly Dictionary<(int X, int Y),
        HashSet<NarrativeGraphNodeViewData>> _cells = [];
    private readonly Dictionary<NarrativeGraphNodeViewData,
        EmbeddedChoicePresentation> _embeddedChoices = [];
    private bool _indexDirty = true;
    private Rect _lastViewport;
    private NarrativeGraphConnectionZoomTier _lastZoomTier =
        NarrativeGraphConnectionZoomTier.Detailed;

    public NarrativeGraphViewportRealization(
        ObservableCollection<NarrativeGraphNodeViewData> nodes,
        ObservableCollection<NarrativeGraphConnectionViewData> connections)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        _connections = connections
            ?? throw new ArgumentNullException(nameof(connections));
        _nodes.CollectionChanged += Nodes_CollectionChanged;
        _connections.CollectionChanged += Connections_CollectionChanged;
        foreach (var node in _nodes)
        {
            Subscribe(node);
        }
    }

    public ObservableCollection<NarrativeGraphNodeViewData> RealizedNodes
        { get; } = [];

    public ObservableCollection<NarrativeGraphConnectionViewData>
        RealizedConnections { get; } = [];

    public ObservableCollection<NarrativeGraphSimplifiedConnectionViewData>
        SimplifiedConnections { get; } = [];

    public Rect LogicalGraphBounds
    {
        get
        {
            EnsureIndex();
            if (_bounds.Count == 0)
            {
                return Rect.Empty;
            }

            var result = _bounds.Values.First();
            foreach (var bounds in _bounds.Values.Skip(1))
            {
                result.Union(bounds);
            }
            return result;
        }
    }

    public void EnsureNodeRealized(NarrativeGraphNodeViewData node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!_nodes.Contains(node))
        {
            return;
        }

        // Stacked choices are selected and edited through their menu rows.
        // Realizing their hidden graph item would still pay Nodify's container
        // and template cost even though ItemContainer later collapses it.
        if (!node.IsGraphVisible)
        {
            return;
        }

        _pinned.Add(node);
        if (!RealizedNodes.Contains(node))
        {
            InsertInLogicalOrder(RealizedNodes, node, _nodes);
        }
        node.IsOverviewPresentation = false;
        RefreshConnections(_lastViewport, _lastZoomTier);
    }

    public void ReleasePinnedNode(NarrativeGraphNodeViewData node)
    {
        if (_pinned.Remove(node) && !_lastViewport.IsEmpty)
        {
            UpdateViewport(_lastViewport, _lastZoomTier);
        }
    }

    public void UpdateViewport(
        Rect logicalViewport,
        NarrativeGraphConnectionZoomTier zoomTier)
    {
        if (logicalViewport.IsEmpty
            || logicalViewport.Width <= 0
            || logicalViewport.Height <= 0)
        {
            return;
        }

        _lastViewport = logicalViewport;
        _lastZoomTier = zoomTier;
        EnsureIndex();

        var enter = Expand(logicalViewport, EnterOverscanFactor);
        var retain = Expand(logicalViewport, RetainOverscanFactor);
        var previouslyRealized = RealizedNodes.ToHashSet();
        var wanted = Query(enter);
        wanted.UnionWith(_pinned);
        wanted.UnionWith(previouslyRealized.Where(node =>
            _bounds.TryGetValue(node, out var bounds)
            && retain.IntersectsWith(bounds)));

        Reconcile(RealizedNodes, _nodes.Where(wanted.Contains));
        foreach (var node in RealizedNodes)
        {
            node.IsOverviewPresentation =
                zoomTier is not NarrativeGraphConnectionZoomTier.Detailed
                && !_pinned.Contains(node);
        }
        RefreshConnections(logicalViewport, zoomTier);
    }

    public void Dispose()
    {
        _nodes.CollectionChanged -= Nodes_CollectionChanged;
        _connections.CollectionChanged -= Connections_CollectionChanged;
        foreach (var node in _nodes)
        {
            Unsubscribe(node);
        }
    }

    internal void RefreshConnectionPresentation() =>
        RefreshConnections(_lastViewport, _lastZoomTier);

    private void RefreshConnections(
        Rect viewport,
        NarrativeGraphConnectionZoomTier zoomTier)
    {
        if (viewport.IsEmpty)
        {
            Reconcile(RealizedConnections, []);
            Reconcile(SimplifiedConnections, []);
            return;
        }

        EnsureIndex();
        var realized = RealizedNodes.ToHashSet();
        var detailed = new List<NarrativeGraphConnectionViewData>();
        var simplified = new List<NarrativeGraphConnectionViewData>();
        var candidates = QueryConnections(viewport, zoomTier);
        candidates.UnionWith(_connections.Where(connection =>
            realized.Contains(connection.Source)
            || realized.Contains(connection.Target)));
        foreach (var connection in _connections.Where(candidates.Contains))
        {
            if (!ShouldPresent(connection, zoomTier))
            {
                continue;
            }
            var sourceRealized = realized.Contains(connection.Source);
            var targetRealized = realized.Contains(connection.Target);

            if (zoomTier == NarrativeGraphConnectionZoomTier.Detailed
                && sourceRealized
                && targetRealized)
            {
                detailed.Add(connection);
            }
            else
            {
                simplified.Add(connection);
            }
        }

        Reconcile(RealizedConnections, detailed);
        ReconcileSimplified(
            SimplifiedConnections,
            BuildSimplifiedPresentation(
                simplified,
                realized,
                zoomTier));
    }

    private void EnsureIndex()
    {
        if (!_indexDirty)
        {
            return;
        }

        _bounds.Clear();
        _cells.Clear();
        _embeddedChoices.Clear();
        foreach (var node in _nodes.Where(node => node.IsGraphVisible))
        {
            var bounds = new Rect(
                node.Location,
                new Size(
                    node.LogicalPresentationWidth,
                    Math.Max(60, node.MinimapHeight)));
            _bounds[node] = bounds;
            foreach (var cell in CellsFor(bounds))
            {
                if (!_cells.TryGetValue(cell, out var members))
                {
                    members = [];
                    _cells[cell] = members;
                }
                members.Add(node);
            }
        }
        foreach (var menu in _nodes.Where(node =>
                     node.IsDialogueMenu && node.MenuChoices.Count > 0))
        {
            for (var index = 0; index < menu.MenuChoices.Count; index++)
            {
                _embeddedChoices[menu.MenuChoices[index].Node] = new(
                    menu,
                    index,
                    menu.MenuChoices.Count);
            }
        }
        _indexDirty = false;
    }

    private HashSet<NarrativeGraphNodeViewData> Query(Rect bounds)
    {
        var result = new HashSet<NarrativeGraphNodeViewData>();
        foreach (var cell in CellsFor(bounds))
        {
            if (_cells.TryGetValue(cell, out var members))
            {
                result.UnionWith(members.Where(node =>
                    _bounds[node].IntersectsWith(bounds)));
            }
        }
        return result;
    }

    private HashSet<NarrativeGraphConnectionViewData> QueryConnections(
        Rect bounds,
        NarrativeGraphConnectionZoomTier zoomTier)
    {
        // A long edge can span thousands of spatial cells in dense layouts.
        // Scanning the comparatively small logical edge set avoids multiplying
        // memory and index-build work by the edge's rectangular extent.
        return _connections.Where(connection =>
                SegmentIntersects(
                    PresentationAnchor(connection, source: true, zoomTier),
                    PresentationAnchor(connection, source: false, zoomTier),
                    bounds))
            .ToHashSet();
    }

    private IReadOnlyList<NarrativeGraphSimplifiedConnectionViewData>
        BuildSimplifiedPresentation(
            IReadOnlyList<NarrativeGraphConnectionViewData> connections,
            IReadOnlySet<NarrativeGraphNodeViewData> realized,
            NarrativeGraphConnectionZoomTier zoomTier)
    {
        var groups = new Dictionary<string, SimplifiedConnectionGroup>(
            StringComparer.Ordinal);
        foreach (var connection in connections)
        {
            var source = PresentationAnchor(connection, source: true, zoomTier);
            var target = PresentationAnchor(connection, source: false, zoomTier);
            var key = EmbeddedChoiceVisualKey(
                connection,
                source,
                target,
                realized,
                zoomTier)
                ?? $"edge:{connection.Identifier}";
            if (!groups.TryGetValue(key, out var group))
            {
                group = new SimplifiedConnectionGroup(
                    key,
                    source,
                    target,
                    connection);
                groups.Add(key, group);
            }
            group.Add(connection.Identifier, source, target);
        }
        return groups.Values.Select(group =>
            new NarrativeGraphSimplifiedConnectionViewData(
                group.Key,
                group.AverageSource,
                group.AverageTarget,
                group.Connection.ConnectionBrush,
                group.Connection.StrokeDashArray is { } dash
                    ? Array.AsReadOnly(dash.ToArray())
                    : null,
                group.Connection.PresentationOpacity,
                group.Connection.IsSelectedNeighborConnection ? 2 : 1,
                group.Connection.ConversationRelationshipKind,
                Array.AsReadOnly(group.ConnectionIdentifiers.ToArray())))
            .ToArray();
    }

    private static string? EmbeddedChoiceVisualKey(
        NarrativeGraphConnectionViewData connection,
        Point source,
        Point target,
        IReadOnlySet<NarrativeGraphNodeViewData> realized,
        NarrativeGraphConnectionZoomTier zoomTier)
    {
        if (connection.Source.IsEmbeddedChoice
            && !connection.Source.IsGraphVisible)
        {
            var visibleDestination =
                zoomTier == NarrativeGraphConnectionZoomTier.Extreme
                ? "skeleton"
                : realized.Contains(connection.Target)
                ? connection.Target.ProjectionIdentifier
                : "offscreen";
            return FormattableString.Invariant(
                $"source:{source.X:F1}:{source.Y:F1}:{visibleDestination}:{connection.ConnectionKind}");
        }
        if (connection.Target.IsEmbeddedChoice
            && !connection.Target.IsGraphVisible)
        {
            var visibleSource =
                zoomTier == NarrativeGraphConnectionZoomTier.Extreme
                ? "skeleton"
                : realized.Contains(connection.Source)
                ? connection.Source.ProjectionIdentifier
                : "offscreen";
            return FormattableString.Invariant(
                $"target:{target.X:F1}:{target.Y:F1}:{visibleSource}:{connection.ConnectionKind}");
        }
        return null;
    }

    private Point PresentationAnchor(
        NarrativeGraphConnectionViewData connection,
        bool source,
        NarrativeGraphConnectionZoomTier zoomTier)
    {
        var node = source ? connection.Source : connection.Target;
        var endpoint = source
            ? connection.SourceEndpoint
            : connection.TargetEndpoint;
        if (zoomTier == NarrativeGraphConnectionZoomTier.Detailed
            || _pinned.Contains(node))
        {
            return endpoint.DisplayAnchor;
        }

        if (_embeddedChoices.TryGetValue(node, out var embedded)
            && embedded.Menu.UsesVirtualChoiceStack)
        {
            var bucketCount = Math.Min(
                NarrativeGraphNodeViewData.ChoiceRouteBucketCount,
                embedded.ChoiceCount);
            var bucket = (((embedded.Index + 1) * bucketCount) - 1)
                / embedded.ChoiceCount;
            return new Point(
                embedded.Menu.Location.X
                    + (source ? OverviewNodeWidth : 0),
                embedded.Menu.Location.Y
                    + ((bucket + 0.5) * OverviewNodeHeight / bucketCount));
        }

        return new Point(
            node.Location.X + (source ? OverviewNodeWidth : 0),
            node.Location.Y + OverviewNodeHeight / 2);
    }

    private static bool ShouldPresent(
        NarrativeGraphConnectionViewData connection,
        NarrativeGraphConnectionZoomTier zoomTier)
    {
        if (zoomTier == NarrativeGraphConnectionZoomTier.Detailed
            || connection.IsSelectedNeighborConnection)
        {
            return true;
        }

        var relationship = connection.ConversationRelationshipKind;
        if (zoomTier == NarrativeGraphConnectionZoomTier.Extreme)
        {
            return relationship is
                    SkyrimNarrativeTurnRelationshipKind.Entry
                    or SkyrimNarrativeTurnRelationshipKind.EntryCandidate
                    or SkyrimNarrativeTurnRelationshipKind.MenuTransition
                    or SkyrimNarrativeTurnRelationshipKind.ChoiceRoute
                    or SkyrimNarrativeTurnRelationshipKind.ResponseContinuation
                    or SkyrimNarrativeTurnRelationshipKind.Terminal
                || relationship is null
                && (connection.ConnectionKind is
                        SkyrimNarrativeConnectionKind.Flow
                        or SkyrimNarrativeConnectionKind.MenuTransition
                    || connection.Target.IsTerminal);
        }

        return relationship is not (
                SkyrimNarrativeTurnRelationshipKind.ConditionGate
                or SkyrimNarrativeTurnRelationshipKind.Scene
                or SkyrimNarrativeTurnRelationshipKind.Unresolved)
            && connection.ConnectionKind is not (
                SkyrimNarrativeConnectionKind.Gate
                or SkyrimNarrativeConnectionKind.Scene
                or SkyrimNarrativeConnectionKind.Unresolved);
    }

    private sealed record EmbeddedChoicePresentation(
        NarrativeGraphNodeViewData Menu,
        int Index,
        int ChoiceCount);

    private sealed class SimplifiedConnectionGroup(
        string key,
        Point source,
        Point target,
        NarrativeGraphConnectionViewData connection)
    {
        public string Key { get; } = key;
        public NarrativeGraphConnectionViewData Connection { get; } = connection;
        public List<string> ConnectionIdentifiers { get; } = [];
        private double SourceX { get; set; } = source.X;
        private double SourceY { get; set; } = source.Y;
        private double TargetX { get; set; } = target.X;
        private double TargetY { get; set; } = target.Y;
        private int PointCount { get; set; } = 1;

        public Point AverageSource => new(
            SourceX / PointCount,
            SourceY / PointCount);

        public Point AverageTarget => new(
            TargetX / PointCount,
            TargetY / PointCount);

        public void Add(string identifier, Point nextSource, Point nextTarget)
        {
            if (ConnectionIdentifiers.Count > 0)
            {
                SourceX += nextSource.X;
                SourceY += nextSource.Y;
                TargetX += nextTarget.X;
                TargetY += nextTarget.Y;
                PointCount++;
            }
            ConnectionIdentifiers.Add(identifier);
        }
    }

    private static bool SegmentIntersects(Point start, Point end, Rect bounds)
    {
        if (bounds.Contains(start) || bounds.Contains(end))
        {
            return true;
        }

        var deltaX = end.X - start.X;
        var deltaY = end.Y - start.Y;
        var minimum = 0d;
        var maximum = 1d;
        return Clip(-deltaX, start.X - bounds.Left, ref minimum, ref maximum)
            && Clip(deltaX, bounds.Right - start.X, ref minimum, ref maximum)
            && Clip(-deltaY, start.Y - bounds.Top, ref minimum, ref maximum)
            && Clip(deltaY, bounds.Bottom - start.Y, ref minimum, ref maximum);
    }

    private static bool Clip(
        double direction,
        double distance,
        ref double minimum,
        ref double maximum)
    {
        if (Math.Abs(direction) < double.Epsilon)
        {
            return distance >= 0;
        }
        var ratio = distance / direction;
        if (direction < 0)
        {
            if (ratio > maximum) return false;
            if (ratio > minimum) minimum = ratio;
        }
        else
        {
            if (ratio < minimum) return false;
            if (ratio < maximum) maximum = ratio;
        }
        return true;
    }

    private static IEnumerable<(int X, int Y)> CellsFor(Rect bounds)
    {
        var minX = (int)Math.Floor(bounds.Left / SpatialCellSize);
        var maxX = (int)Math.Floor(bounds.Right / SpatialCellSize);
        var minY = (int)Math.Floor(bounds.Top / SpatialCellSize);
        var maxY = (int)Math.Floor(bounds.Bottom / SpatialCellSize);
        for (var x = minX; x <= maxX; x++)
        {
            for (var y = minY; y <= maxY; y++)
            {
                yield return (x, y);
            }
        }
    }

    private static Rect Expand(Rect viewport, double factor)
    {
        var horizontal = Math.Max(MinimumOverscan, viewport.Width * factor);
        var vertical = Math.Max(MinimumOverscan, viewport.Height * factor);
        viewport.Inflate(horizontal, vertical);
        return viewport;
    }

    private void Nodes_CollectionChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (NarrativeGraphNodeViewData node in e.OldItems)
            {
                Unsubscribe(node);
                _pinned.Remove(node);
                RealizedNodes.Remove(node);
            }
        }
        if (e.NewItems is not null)
        {
            foreach (NarrativeGraphNodeViewData node in e.NewItems)
            {
                Subscribe(node);
            }
        }
        _indexDirty = true;
    }

    private void Connections_CollectionChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (NarrativeGraphConnectionViewData connection in e.OldItems)
            {
                RealizedConnections.Remove(connection);
            }
        }
        SimplifiedConnections.Clear();
        _indexDirty = true;
    }

    private void Node_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NarrativeGraphNodeViewData.Location)
            or nameof(NarrativeGraphNodeViewData.MinimapHeight)
            or nameof(NarrativeGraphNodeViewData.IsGraphVisible))
        {
            _indexDirty = true;
            if (sender is NarrativeGraphNodeViewData
                { IsGraphVisible: false } node)
            {
                _pinned.Remove(node);
                RealizedNodes.Remove(node);
            }
        }
    }

    private void Subscribe(NarrativeGraphNodeViewData node) =>
        node.PropertyChanged += Node_PropertyChanged;

    private void Unsubscribe(NarrativeGraphNodeViewData node) =>
        node.PropertyChanged -= Node_PropertyChanged;

    private static void InsertInLogicalOrder<T>(
        ObservableCollection<T> target,
        T item,
        IReadOnlyList<T> logical)
    {
        var logicalIndex = logical.IndexOf(item);
        var targetIndex = 0;
        while (targetIndex < target.Count
               && logical.IndexOf(target[targetIndex]) < logicalIndex)
        {
            targetIndex++;
        }
        target.Insert(targetIndex, item);
    }

    private static void Reconcile<T>(
        ObservableCollection<T> target,
        IEnumerable<T> desiredItems)
    {
        var desired = desiredItems.ToArray();
        var desiredSet = desired.ToHashSet();
        for (var index = target.Count - 1; index >= 0; index--)
        {
            if (!desiredSet.Contains(target[index]))
            {
                target.RemoveAt(index);
            }
        }

        for (var index = 0; index < desired.Length; index++)
        {
            if (index < target.Count
                && EqualityComparer<T>.Default.Equals(target[index], desired[index]))
            {
                continue;
            }

            var existing = target.IndexOf(desired[index]);
            if (existing >= 0)
            {
                target.Move(existing, index);
            }
            else
            {
                target.Insert(index, desired[index]);
            }
        }
    }

    private static void ReconcileSimplified(
        ObservableCollection<NarrativeGraphSimplifiedConnectionViewData> target,
        IEnumerable<NarrativeGraphSimplifiedConnectionViewData> desiredItems)
    {
        var desired = desiredItems.ToArray();
        var desiredKeys = desired.Select(item => item.PresentationKey)
            .ToHashSet(StringComparer.Ordinal);
        for (var index = target.Count - 1; index >= 0; index--)
        {
            if (!desiredKeys.Contains(target[index].PresentationKey))
            {
                target.RemoveAt(index);
            }
        }

        for (var index = 0; index < desired.Length; index++)
        {
            var item = desired[index];
            var existingIndex = -1;
            for (var candidate = 0; candidate < target.Count; candidate++)
            {
                if (target[candidate].PresentationKey == item.PresentationKey)
                {
                    existingIndex = candidate;
                    break;
                }
            }
            if (existingIndex >= 0)
            {
                if (!Equivalent(target[existingIndex], item))
                {
                    target[existingIndex] = item;
                }
                if (existingIndex != index)
                {
                    target.Move(existingIndex, index);
                }
            }
            else
            {
                target.Insert(index, item);
            }
        }
    }

    private static bool Equivalent(
        NarrativeGraphSimplifiedConnectionViewData left,
        NarrativeGraphSimplifiedConnectionViewData right) =>
        left.Source == right.Source
        && left.Target == right.Target
        && ReferenceEquals(left.Stroke, right.Stroke)
        && left.Opacity.Equals(right.Opacity)
        && left.StrokeThickness.Equals(right.StrokeThickness)
        && left.RelationshipKind == right.RelationshipKind
        && DashEquals(left.StrokeDashArray, right.StrokeDashArray)
        && left.LogicalConnectionIdentifiers.SequenceEqual(
            right.LogicalConnectionIdentifiers,
            StringComparer.Ordinal);

    private static bool DashEquals(
        IReadOnlyList<double>? left,
        IReadOnlyList<double>? right) =>
        ReferenceEquals(left, right)
        || left is not null
        && right is not null
        && left.SequenceEqual(right);
}
