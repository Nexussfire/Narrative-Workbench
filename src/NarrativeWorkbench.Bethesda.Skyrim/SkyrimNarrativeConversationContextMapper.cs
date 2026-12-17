using System.Globalization;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimNarrativeConversationContextMapper
{
    public static SkyrimNarrativeConversationContext Map(
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology topology)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(topology);

        var candidates = BuildRegionCandidates(projection, topology);
        var assignments = new Dictionary<string, RegionCandidate>(
            StringComparer.Ordinal);
        var alternateKeys = new Dictionary<string, List<string>>(
            StringComparer.Ordinal);
        var diagnostics = new List<string>();

        foreach (var node in projection.Nodes)
        {
            var matching = candidates
                .Where(candidate => candidate.MemberNodeIdentifiers.Contains(
                    node.ProjectionIdentifier))
                .OrderBy(candidate => candidate.Priority)
                .ThenBy(candidate => candidate.RegionKey, StringComparer.Ordinal)
                .ToArray();
            if (matching.Length == 0)
            {
                continue;
            }

            assignments[node.ProjectionIdentifier] = matching[0];
            if (matching.Length > 1)
            {
                var keys = matching.Skip(1)
                    .Select(candidate => candidate.RegionKey)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                alternateKeys[node.ProjectionIdentifier] = keys;
                diagnostics.Add(
                    $"Node '{node.ProjectionIdentifier}' has multiple proven conversation contexts; '{matching[0].DisplayLabel}' was selected as the primary region.");
            }
        }

        var unplaced = projection.Nodes
            .Where(node => !assignments.ContainsKey(node.ProjectionIdentifier))
            .Select(node => node.ProjectionIdentifier)
            .ToArray();
        if (unplaced.Length > 0)
        {
            var unplacedCandidate = new RegionCandidate(
                "region:unplaced",
                "Unplaced conversation content",
                SkyrimNarrativeRegionEvidenceKind.Unresolved,
                Priority: int.MaxValue,
                SkyrimNarrativeEvidenceStatus.Unresolved,
                "No proven branch, topic, scene, or Dialogue View membership was mapped.",
                [],
                []);
            foreach (var nodeId in unplaced)
            {
                assignments[nodeId] = unplacedCandidate;
            }
            candidates.Add(unplacedCandidate with
            {
                MemberNodeIdentifiers = unplaced.ToHashSet(StringComparer.Ordinal),
            });
            diagnostics.Add(
                $"{unplaced.Length.ToString(CultureInfo.InvariantCulture)} graph node(s) remain outside a proven conversation context.");
        }

        var regions = candidates
            .Where(candidate => candidate.MemberNodeIdentifiers.Any(
                nodeId => assignments.TryGetValue(nodeId, out var assigned)
                    && assigned.RegionKey == candidate.RegionKey))
            .Select(candidate => new SkyrimNarrativeRegionDescriptor(
                candidate.RegionKey,
                candidate.DisplayLabel,
                candidate.EvidenceKind,
                candidate.EvidenceStatus,
                assignments
                    .Where(pair => pair.Value.RegionKey == candidate.RegionKey)
                    .Select(pair => pair.Key),
                candidate.EvidenceIdentifiers,
                assignments
                    .Where(pair => alternateKeys.ContainsKey(pair.Key)
                        && pair.Value.RegionKey == candidate.RegionKey)
                    .SelectMany(pair => alternateKeys[pair.Key]),
                candidate.Diagnostic))
            .OrderBy(region => RegionPriority(region.EvidenceKind))
            .ThenBy(region => region.RegionKey, StringComparer.Ordinal)
            .ToArray();

        var nodeContexts = projection.Nodes.Select(node =>
        {
            var region = assignments.GetValueOrDefault(node.ProjectionIdentifier);
            var role = RoleFor(node.Kind);
            var (orderLabel, orderStatus) = OrderFor(
                node,
                projection,
                topology);
            var diagnostic = region?.Diagnostic;
            if (alternateKeys.TryGetValue(node.ProjectionIdentifier,
                    out var alternatives))
            {
                diagnostic = string.Join(
                    " ",
                    new[]
                    {
                        diagnostic,
                        "Additional proven contexts: "
                            + string.Join(", ", alternatives),
                    }.Where(value => !string.IsNullOrWhiteSpace(value)));
            }

            return new SkyrimNarrativeTurnNodeContext(
                node.ProjectionIdentifier,
                role,
                region?.RegionKey,
                orderLabel,
                orderStatus,
                diagnostic);
        });

        var connectionContexts = projection.Connections.Select(connection =>
        {
            var source = projection.FindNode(connection.SourceNodeIdentifier);
            var target = projection.FindNode(connection.TargetNodeIdentifier);
            var (kind, status, order, diagnostic) = RelationshipFor(
                connection,
                source,
                target,
                projection);
            return new SkyrimNarrativeTurnConnectionContext(
                connection.ProjectionIdentifier,
                kind,
                status,
                order,
                diagnostic);
        });

        return new SkyrimNarrativeConversationContext(
            regions,
            nodeContexts,
            connectionContexts,
            diagnostics);
    }

    private static List<RegionCandidate> BuildRegionCandidates(
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology topology)
    {
        var candidates = new List<RegionCandidate>();
        var sourceNodes = projection.Nodes.ToArray();

        foreach (var view in topology.Elements.Where(element =>
                     element.Kind == SkyrimTopologyElementKind.DialogueView))
        {
            var roots = topology.GetOutgoing(view.SourceIdentifier)
                .Where(relationship => relationship.Kind
                    == SkyrimTopologyRelationshipKind.Contains)
                .Select(relationship => topology.FindElement(
                    relationship.TargetIdentifier))
                .Where(element => element is not null)
                .Cast<SkyrimTopologyElement>()
                .ToArray();
            var members = MembersForRoots(roots, topology, sourceNodes);
            if (members.Count == 0)
            {
                continue;
            }

            candidates.Add(new RegionCandidate(
                $"region:dialog-view:{view.SourceIdentifier}",
                $"Conversation: {view.DisplayLabel}",
                SkyrimNarrativeRegionEvidenceKind.DialogueView,
                Priority: 0,
                SkyrimNarrativeEvidenceStatus.Proven,
                null,
                [view.SourceIdentifier],
                members));
        }

        foreach (var scene in topology.Elements.Where(element =>
                     element.Kind == SkyrimTopologyElementKind.Scene))
        {
            var roots = topology.GetOutgoing(scene.SourceIdentifier)
                .Where(relationship => relationship.Kind
                    == SkyrimTopologyRelationshipKind.References)
                .Select(relationship => topology.FindElement(
                    relationship.TargetIdentifier))
                .Where(element => element?.Kind
                    == SkyrimTopologyElementKind.DialogueTopic)
                .Cast<SkyrimTopologyElement>()
                .ToArray();
            var members = MembersForRoots(roots, topology, sourceNodes);
            if (members.Count == 0)
            {
                continue;
            }

            candidates.Add(new RegionCandidate(
                $"region:scene:{scene.SourceIdentifier}",
                $"Scene conversation: {scene.DisplayLabel}",
                SkyrimNarrativeRegionEvidenceKind.Scene,
                Priority: 1,
                SkyrimNarrativeEvidenceStatus.Proven,
                null,
                [scene.SourceIdentifier],
                members));
        }

        foreach (var branch in topology.Elements.Where(element =>
                     element.Kind == SkyrimTopologyElementKind.DialogueBranch))
        {
            var members = MembersForRoots(
                [branch],
                topology,
                sourceNodes);
            if (members.Count == 0)
            {
                continue;
            }

            candidates.Add(new RegionCandidate(
                $"region:branch:{branch.SourceIdentifier}",
                $"Conversation: {branch.DisplayLabel}",
                SkyrimNarrativeRegionEvidenceKind.Branch,
                Priority: 2,
                SkyrimNarrativeEvidenceStatus.Proven,
                null,
                [branch.SourceIdentifier],
                members));
        }

        foreach (var topic in topology.Elements.Where(element =>
                     element.Kind == SkyrimTopologyElementKind.DialogueTopic))
        {
            var members = MembersForRoots(
                [topic],
                topology,
                sourceNodes);
            if (members.Count == 0)
            {
                continue;
            }

            candidates.Add(new RegionCandidate(
                $"region:topic:{topic.SourceIdentifier}",
                $"Section: {topic.DisplayLabel}",
                SkyrimNarrativeRegionEvidenceKind.Topic,
                Priority: 3,
                SkyrimNarrativeEvidenceStatus.Proven,
                null,
                [topic.SourceIdentifier],
                members));
        }

        return candidates;
    }

    private static HashSet<string> MembersForRoots(
        IEnumerable<SkyrimTopologyElement> roots,
        SkyrimQuestTopology topology,
        IReadOnlyList<SkyrimNarrativeNode> nodes)
    {
        var sourceIds = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<SkyrimTopologyElement>(roots);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (!sourceIds.Add(current.SourceIdentifier))
            {
                continue;
            }

            foreach (var relationship in topology.GetOutgoing(
                         current.SourceIdentifier))
            {
                if (relationship.Kind is not SkyrimTopologyRelationshipKind.Contains
                    and not SkyrimTopologyRelationshipKind.LinksTo)
                {
                    continue;
                }

                if (topology.FindElement(relationship.TargetIdentifier)
                    is { } target
                    && target.Kind is SkyrimTopologyElementKind.DialogueBranch
                        or SkyrimTopologyElementKind.DialogueTopic
                        or SkyrimTopologyElementKind.DialogueInfo)
                {
                    pending.Push(target);
                }
            }
        }

        return nodes
            .Where(node => node.SourceIdentities.Any(identity =>
                sourceIds.Contains(identity.Identifier)))
            .Select(node => node.ProjectionIdentifier)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static SkyrimNarrativeTurnNodeRole RoleFor(
        SkyrimNarrativeNodeKind kind) => kind switch
        {
            SkyrimNarrativeNodeKind.DialogueEntry =>
                SkyrimNarrativeTurnNodeRole.Prompt,
            SkyrimNarrativeNodeKind.DialogueMenu =>
                SkyrimNarrativeTurnNodeRole.ChoiceSet,
            SkyrimNarrativeNodeKind.PlayerChoice =>
                SkyrimNarrativeTurnNodeRole.Choice,
            SkyrimNarrativeNodeKind.NpcResponse =>
                SkyrimNarrativeTurnNodeRole.Response,
            SkyrimNarrativeNodeKind.ConditionGate =>
                SkyrimNarrativeTurnNodeRole.Condition,
            SkyrimNarrativeNodeKind.Terminal =>
                SkyrimNarrativeTurnNodeRole.Terminal,
            SkyrimNarrativeNodeKind.SceneTransition =>
                SkyrimNarrativeTurnNodeRole.Scene,
            SkyrimNarrativeNodeKind.Unresolved =>
                SkyrimNarrativeTurnNodeRole.Unresolved,
            _ => SkyrimNarrativeTurnNodeRole.Unknown,
        };

    private static (string? Label, SkyrimNarrativeEvidenceStatus Status) OrderFor(
        SkyrimNarrativeNode node,
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology topology)
    {
        if (node.Kind == SkyrimNarrativeNodeKind.PlayerChoice)
        {
            var choice = projection.DialogueMenus
                .SelectMany(menu => menu.Choices.Select(value =>
                    (Menu: menu, Choice: value)))
                .FirstOrDefault(value => value.Choice.ChoiceNodeIdentifier
                    == node.ProjectionIdentifier);
            if (choice.Choice is not null)
            {
                return (
                    $"Choice {choice.Choice.SourceOrdinal.ToString(CultureInfo.InvariantCulture)}",
                    choice.Menu.OrderStatus == SkyrimDialogueMenuOrderStatus.Proven
                        ? SkyrimNarrativeEvidenceStatus.Proven
                        : SkyrimNarrativeEvidenceStatus.Unproven);
            }
        }

        if (node.Kind == SkyrimNarrativeNodeKind.NpcResponse
            && node.Metadata.GetValueOrDefault("CandidateOrder") is { } raw
            && int.TryParse(raw, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var candidateOrder))
        {
            return (
                $"Candidate {(candidateOrder + 1).ToString(CultureInfo.InvariantCulture)}",
                node.Metadata.GetValueOrDefault("CandidateOrderStatus")
                    == "Proven"
                    ? SkyrimNarrativeEvidenceStatus.Proven
                    : SkyrimNarrativeEvidenceStatus.Unproven);
        }

        return (null, SkyrimNarrativeEvidenceStatus.Unproven);
    }

    private static (
        SkyrimNarrativeTurnRelationshipKind Kind,
        SkyrimNarrativeEvidenceStatus Status,
        int? Order,
        string? Diagnostic) RelationshipFor(
        SkyrimNarrativeConnection connection,
        SkyrimNarrativeNode? source,
        SkyrimNarrativeNode? target,
        SkyrimNarrativeProjection projection)
    {
        if (source?.Kind == SkyrimNarrativeNodeKind.ConditionGate
            || connection.Kind == SkyrimNarrativeConnectionKind.Gate)
        {
            return (
                SkyrimNarrativeTurnRelationshipKind.ConditionGate,
                SkyrimNarrativeEvidenceStatus.Proven,
                null,
                null);
        }

        if (connection.Kind == SkyrimNarrativeConnectionKind.Unresolved
            || source is null
            || target is null)
        {
            return (
                SkyrimNarrativeTurnRelationshipKind.Unresolved,
                SkyrimNarrativeEvidenceStatus.Unresolved,
                null,
                "The connection endpoint is unresolved.");
        }

        if (connection.Kind == SkyrimNarrativeConnectionKind.EntryCandidate
            && source.Kind == SkyrimNarrativeNodeKind.DialogueEntry
            && target.Kind == SkyrimNarrativeNodeKind.NpcResponse)
        {
            var order = int.TryParse(target.Metadata.GetValueOrDefault(
                    "CandidateOrder"), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var candidateOrder)
                ? candidateOrder
                : (int?)null;
            return (
                SkyrimNarrativeTurnRelationshipKind.EntryCandidate,
                target.Metadata.GetValueOrDefault("CandidateOrderStatus")
                    == "Proven"
                    ? SkyrimNarrativeEvidenceStatus.Proven
                    : SkyrimNarrativeEvidenceStatus.Unproven,
                order,
                "Candidate order controls placement only; it does not imply execution.");
        }

        if (source.Kind == SkyrimNarrativeNodeKind.PlayerChoice)
        {
            var choice = projection.DialogueMenus
                .SelectMany(menu => menu.Choices.Select(value =>
                    (Menu: menu, Choice: value)))
                .FirstOrDefault(value => value.Choice.ChoiceNodeIdentifier
                    == source.ProjectionIdentifier);
            return (
                SkyrimNarrativeTurnRelationshipKind.ChoiceRoute,
                target.Kind == SkyrimNarrativeNodeKind.DialogueEntry
                    && choice.Choice is not null
                    ? choice.Menu.OrderStatus == SkyrimDialogueMenuOrderStatus.Proven
                        ? SkyrimNarrativeEvidenceStatus.Proven
                        : SkyrimNarrativeEvidenceStatus.Unproven
                    : SkyrimNarrativeEvidenceStatus.Partial,
                choice.Choice?.SourceOrdinal,
                target.Kind == SkyrimNarrativeNodeKind.DialogueEntry
                    ? null
                    : "The choice target is not a resolved dialogue entry.");
        }

        if (source.Kind == SkyrimNarrativeNodeKind.NpcResponse
            && target.Kind == SkyrimNarrativeNodeKind.DialogueMenu
            && connection.Kind == SkyrimNarrativeConnectionKind.MenuTransition)
        {
            return (
                SkyrimNarrativeTurnRelationshipKind.MenuTransition,
                SkyrimNarrativeEvidenceStatus.Proven,
                null,
                null);
        }

        if (source.Kind == SkyrimNarrativeNodeKind.NpcResponse
            && target.Kind == SkyrimNarrativeNodeKind.NpcResponse
            && connection.Kind == SkyrimNarrativeConnectionKind.Flow)
        {
            return (
                SkyrimNarrativeTurnRelationshipKind.ResponseContinuation,
                SkyrimNarrativeEvidenceStatus.Proven,
                null,
                null);
        }

        if (target.Kind == SkyrimNarrativeNodeKind.Terminal)
        {
            return (
                SkyrimNarrativeTurnRelationshipKind.Terminal,
                SkyrimNarrativeEvidenceStatus.Proven,
                null,
                null);
        }

        if (connection.Kind is SkyrimNarrativeConnectionKind.ReturnOrLink
            or SkyrimNarrativeConnectionKind.MenuReturn
            or SkyrimNarrativeConnectionKind.MenuTransition)
        {
            return (
                SkyrimNarrativeTurnRelationshipKind.ReturnOrReoffer,
                SkyrimNarrativeEvidenceStatus.Proven,
                null,
                null);
        }

        if (connection.Kind == SkyrimNarrativeConnectionKind.Scene)
        {
            return (
                SkyrimNarrativeTurnRelationshipKind.Scene,
                SkyrimNarrativeEvidenceStatus.Partial,
                null,
                "Scene participation is source evidence; runtime scene order is not inferred.");
        }

        return (
            SkyrimNarrativeTurnRelationshipKind.Entry,
            connection.Kind == SkyrimNarrativeConnectionKind.Flow
                ? SkyrimNarrativeEvidenceStatus.Proven
                : SkyrimNarrativeEvidenceStatus.Partial,
            null,
            null);
    }

    private static int RegionPriority(
        SkyrimNarrativeRegionEvidenceKind kind) => kind switch
        {
            SkyrimNarrativeRegionEvidenceKind.DialogueView => 0,
            SkyrimNarrativeRegionEvidenceKind.Scene => 1,
            SkyrimNarrativeRegionEvidenceKind.Branch => 2,
            SkyrimNarrativeRegionEvidenceKind.Topic => 3,
            _ => 4,
        };

    private sealed record RegionCandidate(
        string RegionKey,
        string DisplayLabel,
        SkyrimNarrativeRegionEvidenceKind EvidenceKind,
        int Priority,
        SkyrimNarrativeEvidenceStatus EvidenceStatus,
        string? Diagnostic,
        IReadOnlyList<string> EvidenceIdentifiers,
        HashSet<string> MemberNodeIdentifiers);
}
