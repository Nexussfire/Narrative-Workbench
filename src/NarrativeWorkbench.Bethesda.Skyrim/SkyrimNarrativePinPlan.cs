using System.Collections.ObjectModel;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum SkyrimNarrativePinBindingStatus
{
    Resolved,
    Unresolved,
    Ambiguous,
}

public sealed record SkyrimNarrativeNodePinPlan
{
    public SkyrimNarrativeNodePinPlan(
        string nodeIdentifier,
        AuthoringNodeKind nodeKind,
        IEnumerable<AuthoringPinDefinition> pins)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeIdentifier);
        ArgumentNullException.ThrowIfNull(pins);

        NodeIdentifier = nodeIdentifier;
        NodeKind = nodeKind;
        Pins = Array.AsReadOnly(pins.ToArray());
    }

    public string NodeIdentifier { get; }

    public AuthoringNodeKind NodeKind { get; }

    public IReadOnlyList<AuthoringPinDefinition> Pins { get; }
}

public sealed record SkyrimNarrativeConnectionPinBinding
{
    public SkyrimNarrativeConnectionPinBinding(
        string connectionIdentifier,
        string sourceNodeIdentifier,
        string targetNodeIdentifier,
        SkyrimNarrativePinBindingStatus status,
        string? sourcePinId,
        string? targetPinId,
        string? diagnostic)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceNodeIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetNodeIdentifier);
        if (status == SkyrimNarrativePinBindingStatus.Resolved
            && (string.IsNullOrWhiteSpace(sourcePinId)
                || string.IsNullOrWhiteSpace(targetPinId)))
        {
            throw new ArgumentException(
                "Resolved narrative relationships require exact endpoint pin IDs.");
        }

        ConnectionIdentifier = connectionIdentifier;
        SourceNodeIdentifier = sourceNodeIdentifier;
        TargetNodeIdentifier = targetNodeIdentifier;
        Status = status;
        SourcePinId = string.IsNullOrWhiteSpace(sourcePinId) ? null : sourcePinId;
        TargetPinId = string.IsNullOrWhiteSpace(targetPinId) ? null : targetPinId;
        Diagnostic = string.IsNullOrWhiteSpace(diagnostic) ? null : diagnostic;
    }

    public string ConnectionIdentifier { get; }

    public string SourceNodeIdentifier { get; }

    public string TargetNodeIdentifier { get; }

    public SkyrimNarrativePinBindingStatus Status { get; }

    public string? SourcePinId { get; }

    public string? TargetPinId { get; }

    public string? Diagnostic { get; }
}

public sealed class SkyrimNarrativePinPlan
{
    private readonly IReadOnlyDictionary<string, SkyrimNarrativeNodePinPlan>
        _nodesById;
    private readonly IReadOnlyDictionary<
        string,
        SkyrimNarrativeConnectionPinBinding> _connectionsById;

    public SkyrimNarrativePinPlan(
        IEnumerable<SkyrimNarrativeNodePinPlan> nodes,
        IEnumerable<SkyrimNarrativeConnectionPinBinding> connections)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(connections);

        Nodes = Array.AsReadOnly(nodes.ToArray());
        Connections = Array.AsReadOnly(connections.ToArray());
        _nodesById = new ReadOnlyDictionary<string, SkyrimNarrativeNodePinPlan>(
            Nodes.ToDictionary(node => node.NodeIdentifier, StringComparer.Ordinal));
        _connectionsById = new ReadOnlyDictionary<
            string,
            SkyrimNarrativeConnectionPinBinding>(
            Connections.ToDictionary(
                connection => connection.ConnectionIdentifier,
                StringComparer.Ordinal));
    }

    public IReadOnlyList<SkyrimNarrativeNodePinPlan> Nodes { get; }

    public IReadOnlyList<SkyrimNarrativeConnectionPinBinding> Connections { get; }

    public SkyrimNarrativeNodePinPlan GetNode(string nodeIdentifier) =>
        _nodesById[nodeIdentifier];

    public SkyrimNarrativeConnectionPinBinding GetConnection(
        string connectionIdentifier) =>
        _connectionsById[connectionIdentifier];
}

public sealed class SkyrimNarrativePinPlanBuilder
{
    public static SkyrimNarrativePinPlanBuilder Default { get; } = new();

    private readonly IAuthoringPinRegistry _pinRegistry;

    public SkyrimNarrativePinPlanBuilder(IAuthoringPinRegistry? pinRegistry = null)
    {
        _pinRegistry = pinRegistry ?? AuthoringPinRegistry.Default;
    }

    public SkyrimNarrativePinPlan Build(SkyrimNarrativeProjection projection)
    {
        ArgumentNullException.ThrowIfNull(projection);

        var incoming = projection.Connections
            .Select(connection => connection.TargetNodeIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var outgoing = projection.Connections
            .Select(connection => connection.SourceNodeIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var nodes = projection.Nodes.Select(node =>
        {
            var kind = MapNodeKind(node.Kind);
            return new SkyrimNarrativeNodePinPlan(
                node.ProjectionIdentifier,
                kind,
                _pinRegistry.GetPins(
                    kind,
                    incoming.Contains(node.ProjectionIdentifier),
                    outgoing.Contains(node.ProjectionIdentifier),
                    entryRoles: MapEntryRoles(node.EntryRoles)));
        }).ToArray();
        var nodesById = nodes.ToDictionary(
            node => node.NodeIdentifier,
            StringComparer.Ordinal);
        var sourceNodesById = projection.Nodes.ToDictionary(
            node => node.ProjectionIdentifier,
            StringComparer.Ordinal);
        var connections = projection.Connections.Select(connection =>
            BindConnection(
                connection,
                sourceNodesById[connection.SourceNodeIdentifier],
                sourceNodesById[connection.TargetNodeIdentifier],
                nodesById[connection.SourceNodeIdentifier],
                nodesById[connection.TargetNodeIdentifier])).ToArray();

        return new SkyrimNarrativePinPlan(nodes, connections);
    }

    internal static AuthoringNodeKind MapNodeKind(
        SkyrimNarrativeNodeKind kind) => kind switch
    {
        SkyrimNarrativeNodeKind.DialogueEntry => AuthoringNodeKind.DialogueEntry,
        SkyrimNarrativeNodeKind.DialogueMenu => AuthoringNodeKind.DialogueMenu,
        SkyrimNarrativeNodeKind.NpcResponse => AuthoringNodeKind.NpcResponse,
        SkyrimNarrativeNodeKind.PlayerChoice => AuthoringNodeKind.PlayerChoice,
        SkyrimNarrativeNodeKind.ConditionGate => AuthoringNodeKind.Condition,
        SkyrimNarrativeNodeKind.QuestStageReference =>
            AuthoringNodeKind.QuestStageReference,
        SkyrimNarrativeNodeKind.SceneTransition =>
            AuthoringNodeKind.SceneTransition,
        SkyrimNarrativeNodeKind.Terminal => AuthoringNodeKind.Terminal,
        SkyrimNarrativeNodeKind.Unresolved => AuthoringNodeKind.Unresolved,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    internal static DialogueEntryRole MapEntryRoles(
        SkyrimDialogueEntryRole roles) => (DialogueEntryRole)(int)roles;

    private static SkyrimNarrativeConnectionPinBinding BindConnection(
        SkyrimNarrativeConnection connection,
        SkyrimNarrativeNode sourceNode,
        SkyrimNarrativeNode targetNode,
        SkyrimNarrativeNodePinPlan source,
        SkyrimNarrativeNodePinPlan target)
    {
        var sourceResult = SelectPin(
            source.Pins,
            AuthoringPinDirection.Output,
            SourceSemantics(connection.Kind, sourceNode.Kind));
        var targetResult = SelectPin(
            target.Pins,
            AuthoringPinDirection.Input,
            TargetSemantics(connection.Kind, targetNode.Kind));
        var status = sourceResult.Status == SkyrimNarrativePinBindingStatus.Ambiguous
            || targetResult.Status == SkyrimNarrativePinBindingStatus.Ambiguous
                ? SkyrimNarrativePinBindingStatus.Ambiguous
                : sourceResult.Status == SkyrimNarrativePinBindingStatus.Unresolved
                    || targetResult.Status == SkyrimNarrativePinBindingStatus.Unresolved
                    ? SkyrimNarrativePinBindingStatus.Unresolved
                    : SkyrimNarrativePinBindingStatus.Resolved;
        var diagnostic = status == SkyrimNarrativePinBindingStatus.Resolved
            ? null
            : $"Relationship '{connection.ProjectionIdentifier}' pin mapping "
                + $"is {status.ToString().ToLowerInvariant()}. "
                + $"Source: {sourceResult.Diagnostic} Target: {targetResult.Diagnostic}";
        return new SkyrimNarrativeConnectionPinBinding(
            connection.ProjectionIdentifier,
            connection.SourceNodeIdentifier,
            connection.TargetNodeIdentifier,
            status,
            sourceResult.Pin?.PinId,
            targetResult.Pin?.PinId,
            diagnostic);
    }

    private static PinSelection SelectPin(
        IReadOnlyList<AuthoringPinDefinition> pins,
        AuthoringPinDirection direction,
        IReadOnlyList<AuthoringPinSemantic> semantics)
    {
        foreach (var semantic in semantics)
        {
            var matches = pins.Where(pin => pin.Direction == direction
                    && pin.Semantic == semantic)
                .ToArray();
            if (matches.Length == 1)
            {
                return new PinSelection(
                    matches[0],
                    SkyrimNarrativePinBindingStatus.Resolved,
                    string.Empty);
            }

            if (matches.Length > 1)
            {
                return new PinSelection(
                    null,
                    SkyrimNarrativePinBindingStatus.Ambiguous,
                    $"Multiple {direction} pins match semantic '{semantic}'.");
            }
        }

        var available = pins.Count == 0
            ? "none"
            : string.Join(", ", pins.Select(pin =>
                $"{pin.PinId}:{pin.Semantic}"));
        return new PinSelection(
            null,
            SkyrimNarrativePinBindingStatus.Unresolved,
            $"No {direction} pin matches semantic "
                + $"'{string.Join(" / ", semantics)}'. Available pins: {available}.");
    }

    private static IReadOnlyList<AuthoringPinSemantic> SourceSemantics(
        SkyrimNarrativeConnectionKind kind,
        SkyrimNarrativeNodeKind sourceKind) => kind switch
    {
        SkyrimNarrativeConnectionKind.Gate => [AuthoringPinSemantic.AppliesTo],
        SkyrimNarrativeConnectionKind.ReturnOrLink =>
            [AuthoringPinSemantic.SelectedPath, AuthoringPinSemantic.Continue],
        SkyrimNarrativeConnectionKind.MenuReturn or
            SkyrimNarrativeConnectionKind.MenuTransition =>
            [AuthoringPinSemantic.SelectedPath, AuthoringPinSemantic.Continue,
                AuthoringPinSemantic.Complete],
        SkyrimNarrativeConnectionKind.Scene => [AuthoringPinSemantic.Complete],
        SkyrimNarrativeConnectionKind.Unresolved =>
            [AuthoringPinSemantic.Continue, AuthoringPinSemantic.SelectedPath,
                AuthoringPinSemantic.Start, AuthoringPinSemantic.Complete],
        _ => sourceKind switch
        {
            SkyrimNarrativeNodeKind.DialogueEntry => [AuthoringPinSemantic.Start],
            SkyrimNarrativeNodeKind.NpcResponse => [AuthoringPinSemantic.Continue],
            SkyrimNarrativeNodeKind.PlayerChoice =>
                [AuthoringPinSemantic.SelectedPath],
            SkyrimNarrativeNodeKind.SceneTransition =>
                [AuthoringPinSemantic.Complete],
            _ => [AuthoringPinSemantic.Continue],
        },
    };

    private static IReadOnlyList<AuthoringPinSemantic> TargetSemantics(
        SkyrimNarrativeConnectionKind kind,
        SkyrimNarrativeNodeKind targetKind) => kind switch
    {
        SkyrimNarrativeConnectionKind.Gate => [AuthoringPinSemantic.Conditions],
        SkyrimNarrativeConnectionKind.ReturnOrLink =>
            [AuthoringPinSemantic.ContinueIntoTopic],
        SkyrimNarrativeConnectionKind.MenuReturn =>
            [AuthoringPinSemantic.ReturnToMenu],
        SkyrimNarrativeConnectionKind.MenuTransition =>
            [AuthoringPinSemantic.EnterMenu],
        SkyrimNarrativeConnectionKind.Scene =>
            [AuthoringPinSemantic.SceneIntoTopic],
        SkyrimNarrativeConnectionKind.Unresolved =>
            [AuthoringPinSemantic.Flow, AuthoringPinSemantic.ContinueIntoTopic,
                AuthoringPinSemantic.SceneIntoTopic],
        _ => targetKind switch
        {
            SkyrimNarrativeNodeKind.PlayerChoice =>
                [AuthoringPinSemantic.PresentedBy],
            SkyrimNarrativeNodeKind.Terminal => [AuthoringPinSemantic.EndFlow],
            _ => [AuthoringPinSemantic.Flow],
        },
    };

    private sealed record PinSelection(
        AuthoringPinDefinition? Pin,
        SkyrimNarrativePinBindingStatus Status,
        string Diagnostic);
}
