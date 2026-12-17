using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.GraphLayout;

namespace NarrativeWorkbench.App.Wpf;

internal sealed record NarrativeGraphExchangeDescriptor(
    string ExchangeKey,
    string? RegionKey,
    string HeaderText,
    string EvidenceText,
    string AnchorNodeIdentifier,
    string OrderKey,
    IReadOnlyList<string> IncomingChoiceNodeIdentifiers,
    IReadOnlyList<string> MemberNodeIdentifiers)
{
    public NarrativeGraphLayoutExchange ToLayoutExchange() => new(
        ExchangeKey,
        AnchorNodeIdentifier,
        MemberNodeIdentifiers,
        RegionKey,
        OrderKey);
}

internal sealed record NarrativeGraphExchangePresentation(
    IReadOnlyList<NarrativeGraphExchangeDescriptor> Exchanges,
    IReadOnlyDictionary<string, string> ChoiceMenuByNode)
{
    public static NarrativeGraphExchangePresentation Empty { get; } = new(
        [],
        new Dictionary<string, string>(StringComparer.Ordinal));
}

internal static class NarrativeGraphExchangeAssembler
{
    public static NarrativeGraphExchangePresentation Build(
        SkyrimNarrativeProjection projection,
        SkyrimNarrativeConversationContext conversationContext)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(conversationContext);
        return Build(
            projection.Nodes.Select(node => new NodeEvidence(
                node.ProjectionIdentifier, node.DisplayLabel)),
            projection.Connections.Select(connection => new ConnectionEvidence(
                connection.ProjectionIdentifier,
                connection.SourceNodeIdentifier,
                connection.TargetNodeIdentifier)),
            projection.DialogueMenus.Select(menu => new MenuEvidence(
                menu.ProjectionIdentifier,
                menu.Choices.Select(choice => new ChoiceEvidence(
                    choice.ChoiceNodeIdentifier)).ToArray())),
            conversationContext);
    }

    public static NarrativeGraphExchangePresentation Build(
        AuthoringNarrativeProjection projection,
        NarrativeAuthoringDocument document,
        SkyrimNarrativeConversationContext conversationContext)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(conversationContext);
        var nodesById = projection.Nodes.ToDictionary(
            node => node.NodeId,
            StringComparer.Ordinal);
        return Build(
            projection.Nodes.Select(node => new NodeEvidence(
                node.NodeId, node.DisplayLabel)),
            projection.Connections.Select(connection => new ConnectionEvidence(
                connection.ConnectionId,
                connection.SourceNodeId,
                connection.TargetNodeId)),
            document.NarrativeFlow.DialogueMenus
                .Where(menu => nodesById.ContainsKey(menu.MenuNodeId))
                .Select(menu => new MenuEvidence(
                    menu.MenuNodeId,
                    menu.Choices.Select(choice => new ChoiceEvidence(
                        choice.ChoiceNodeId)).ToArray())),
            conversationContext);
    }

    private static NarrativeGraphExchangePresentation Build(
        IEnumerable<NodeEvidence> nodeValues,
        IEnumerable<ConnectionEvidence> connectionValues,
        IEnumerable<MenuEvidence> menuValues,
        SkyrimNarrativeConversationContext context)
    {
        var nodes = nodeValues.ToDictionary(
            node => node.Identifier,
            StringComparer.Ordinal);
        var connections = connectionValues.ToArray();
        var menus = menuValues.ToArray();
        var choiceMenuByNode = menus
            .SelectMany(menu => menu.Choices.Select(choice =>
                (choice.NodeIdentifier, menu.MenuNodeIdentifier)))
            .GroupBy(value => value.NodeIdentifier, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.First().MenuNodeIdentifier,
                StringComparer.Ordinal);
        var exchanges = context.NodeContexts.Values
            .Where(value => value.Role == SkyrimNarrativeTurnNodeRole.Response
                && nodes.ContainsKey(value.NodeIdentifier))
            .OrderBy(value => value.RegionKey, StringComparer.Ordinal)
            .ThenBy(value => value.OrderLabel, StringComparer.Ordinal)
            .ThenBy(value => value.NodeIdentifier, StringComparer.Ordinal)
            .Select(response => CreateInfoBundle(
                response, nodes, connections, menus, context))
            .ToArray();
        return new NarrativeGraphExchangePresentation(
            exchanges,
            choiceMenuByNode);
    }

    private static NarrativeGraphExchangeDescriptor CreateInfoBundle(
        SkyrimNarrativeTurnNodeContext response,
        IReadOnlyDictionary<string, NodeEvidence> nodes,
        IReadOnlyList<ConnectionEvidence> connections,
        IReadOnlyList<MenuEvidence> menus,
        SkyrimNarrativeConversationContext context)
    {
        var memberIds = new HashSet<string>(StringComparer.Ordinal)
        {
            response.NodeIdentifier,
        };
        foreach (var gate in connections.Where(connection =>
                     connection.TargetIdentifier == response.NodeIdentifier
                     && IsProven(connection, context,
                         SkyrimNarrativeTurnRelationshipKind.ConditionGate)
                     && IsRole(connection.SourceIdentifier, context,
                         SkyrimNarrativeTurnNodeRole.Condition)
                     && SameRegion(connection.SourceIdentifier, response,
                         context)
                     && nodes.ContainsKey(connection.SourceIdentifier)))
        {
            memberIds.Add(gate.SourceIdentifier);
        }

        var menuTargets = connections.Where(connection =>
                connection.SourceIdentifier == response.NodeIdentifier
                && IsProven(connection, context,
                    SkyrimNarrativeTurnRelationshipKind.MenuTransition)
                && IsRole(connection.TargetIdentifier, context,
                    SkyrimNarrativeTurnNodeRole.ChoiceSet)
                && nodes.ContainsKey(connection.TargetIdentifier))
            .Select(connection => connection.TargetIdentifier)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        memberIds.UnionWith(menuTargets);

        var terminalTargets = connections.Where(connection =>
                connection.SourceIdentifier == response.NodeIdentifier
                && IsProven(connection, context,
                    SkyrimNarrativeTurnRelationshipKind.Terminal)
                && nodes.ContainsKey(connection.TargetIdentifier))
            .Select(connection => connection.TargetIdentifier)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        memberIds.UnionWith(terminalTargets);

        var choiceCount = menuTargets.Sum(menuId => menus
            .FirstOrDefault(menu => menu.MenuNodeIdentifier == menuId)
            ?.Choices.Count ?? 0);
        var evidence = string.Join(" · ", new[]
        {
            response.EvidenceStatus == SkyrimNarrativeEvidenceStatus.Proven
                ? "INFO candidate order proven"
                : "INFO candidate order unproven",
            menuTargets.Length > 0
                ? $"{choiceCount} choice{(choiceCount == 1 ? string.Empty : "s")} after INFO"
                : null,
            terminalTargets.Length > 0 ? "Proven terminal" : null,
        }.Where(value => value is not null));
        return new NarrativeGraphExchangeDescriptor(
            $"info-bundle:{response.NodeIdentifier}",
            response.RegionKey,
            nodes[response.NodeIdentifier].DisplayLabel,
            evidence,
            response.NodeIdentifier,
            response.OrderLabel ?? response.NodeIdentifier,
            [],
            memberIds.Order(StringComparer.Ordinal).ToArray());
    }

    private static bool IsProven(
        ConnectionEvidence connection,
        SkyrimNarrativeConversationContext context,
        SkyrimNarrativeTurnRelationshipKind kind) =>
        context.ConnectionContexts.GetValueOrDefault(connection.Identifier)
            is { EvidenceStatus: SkyrimNarrativeEvidenceStatus.Proven } value
        && value.RelationshipKind == kind;

    private static bool IsRole(
        string nodeIdentifier,
        SkyrimNarrativeConversationContext context,
        SkyrimNarrativeTurnNodeRole role) =>
        context.NodeContexts.GetValueOrDefault(nodeIdentifier)?.Role == role;

    private static bool SameRegion(
        string nodeIdentifier,
        SkyrimNarrativeTurnNodeContext response,
        SkyrimNarrativeConversationContext context) =>
        string.Equals(
            context.NodeContexts.GetValueOrDefault(nodeIdentifier)?.RegionKey,
            response.RegionKey,
            StringComparison.Ordinal);

    private sealed record NodeEvidence(string Identifier, string DisplayLabel);

    private sealed record ConnectionEvidence(
        string Identifier,
        string SourceIdentifier,
        string TargetIdentifier);

    private sealed record ChoiceEvidence(string NodeIdentifier);

    private sealed record MenuEvidence(
        string MenuNodeIdentifier,
        IReadOnlyList<ChoiceEvidence> Choices);
}
