namespace NarrativeWorkbench.Bethesda.Skyrim;

public static class SkyrimNarrativePathContextMapper
{
    public static SkyrimNarrativePathCatalog Map(
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology topology)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(topology);

        var contexts = new Dictionary<
            string,
            SkyrimNarrativeNodePathContext>(StringComparer.Ordinal);
        var topics = topology.Elements
            .Where(element =>
                element.Kind == SkyrimTopologyElementKind.DialogueTopic)
            .ToDictionary(
                element => element.SourceIdentifier,
                StringComparer.Ordinal);
        var branches = topology.Elements
            .Where(element =>
                element.Kind == SkyrimTopologyElementKind.DialogueBranch)
            .ToArray();

        foreach (var topic in topics.Values.OrderBy(
            value => value.SourceIdentifier,
            StringComparer.Ordinal))
        {
            var entryId = $"dialogue-entry:{topic.SourceIdentifier}";
            if (projection.FindNode(entryId) is null)
            {
                continue;
            }

            var owningBranches = branches.Where(branch =>
                    topology.GetOutgoing(branch.SourceIdentifier).Any(
                        relationship => relationship.TargetIdentifier
                                == topic.SourceIdentifier
                            && relationship.Kind is
                                SkyrimTopologyRelationshipKind.Contains
                                or SkyrimTopologyRelationshipKind.LinksTo))
                .OrderBy(
                    branch => branch.SourceIdentifier,
                    StringComparer.Ordinal)
                .ToArray();
            var branch = owningBranches.Length == 1
                ? owningBranches[0]
                : null;
            var hierarchy = new List<string>();
            if (branch is not null)
            {
                hierarchy.Add($"Branch: {branch.DisplayLabel}");
            }
            hierarchy.Add($"Topic: {topic.DisplayLabel}");
            var entryPath = PathFor(branch, topic);
            var isStartingTopic = branch is not null
                && topology.GetOutgoing(branch.SourceIdentifier).Any(
                    relationship => relationship.Kind
                            == SkyrimTopologyRelationshipKind.LinksTo
                        && relationship.TargetIdentifier
                            == topic.SourceIdentifier);
            contexts[entryId] = new SkyrimNarrativeNodePathContext(
                entryId,
                entryPath,
                hierarchy,
                isStartingTopic ? "Starting topic" : null,
                orderingEvidence: isStartingTopic
                    ? "The branch explicitly identifies this starting topic."
                    : null);

            MapResponses(
                projection,
                topology,
                topic,
                entryPath,
                hierarchy,
                contexts);
        }

        MapDependentNodes(projection, topology, contexts);
        return new SkyrimNarrativePathCatalog(contexts.Values.OrderBy(
            context => context.NodeIdentifier,
            StringComparer.Ordinal));
    }

    private static void MapResponses(
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology topology,
        SkyrimTopologyElement topic,
        string entryPath,
        IReadOnlyList<string> hierarchy,
        IDictionary<string, SkyrimNarrativeNodePathContext> contexts)
    {
        var infos = topology.GetOutgoing(topic.SourceIdentifier)
            .Where(relationship => relationship.Kind
                == SkyrimTopologyRelationshipKind.Contains)
            .Select(relationship =>
                topology.FindElement(relationship.TargetIdentifier))
            .Where(element =>
                element?.Kind == SkyrimTopologyElementKind.DialogueInfo)
            .Cast<SkyrimTopologyElement>()
            .DistinctBy(
                element => element.SourceIdentifier,
                StringComparer.Ordinal)
            .ToArray();
        var provenOrder = TryGetProvenInfoOrder(topology, infos);
        for (var index = 0; index < infos.Length; index++)
        {
            var info = infos[index];
            var responseId = $"npc-response:{info.SourceIdentifier}";
            if (projection.FindNode(responseId) is null)
            {
                continue;
            }
            var provenIndex = provenOrder is null
                ? -1
                : Array.FindIndex(
                    provenOrder,
                    candidate => candidate.SourceIdentifier
                        == info.SourceIdentifier);
            var responsePath = provenIndex >= 0
                ? $"{entryPath}.R{provenIndex + 1}"
                : entryPath;
            contexts[responseId] = new SkyrimNarrativeNodePathContext(
                responseId,
                responsePath,
                hierarchy.Append($"INFO: {info.DisplayLabel}"),
                provenIndex >= 0
                    ? $"Response {provenIndex + 1} of {infos.Length}"
                    : "Response order is not proven",
                isLocalOrderSourceProven: provenIndex >= 0,
                orderingEvidence: provenIndex >= 0
                    ? "INFO PreviousDialog links form one complete, "
                        + "unambiguous chain within this topic."
                    : "No ordinal is assigned because INFO predecessor "
                        + "links do not prove one complete local sequence.");
        }
    }

    private static SkyrimTopologyElement[]? TryGetProvenInfoOrder(
        SkyrimQuestTopology topology,
        IReadOnlyList<SkyrimTopologyElement> infos)
    {
        if (infos.Count == 0)
        {
            return [];
        }
        var byId = infos.ToDictionary(
            info => info.SourceIdentifier,
            StringComparer.Ordinal);
        var next = infos.ToDictionary(
            info => info.SourceIdentifier,
            _ => new List<string>(),
            StringComparer.Ordinal);
        var predecessorCount = infos.ToDictionary(
            info => info.SourceIdentifier,
            _ => 0,
            StringComparer.Ordinal);
        foreach (var info in infos)
        {
            foreach (var relationship in topology
                .GetOutgoing(info.SourceIdentifier)
                .Where(relationship =>
                    relationship.Kind
                        == SkyrimTopologyRelationshipKind.LinksTo
                    && byId.ContainsKey(relationship.TargetIdentifier)))
            {
                next[info.SourceIdentifier].Add(
                    relationship.TargetIdentifier);
                predecessorCount[relationship.TargetIdentifier]++;
            }
        }
        var roots = infos.Where(info =>
            predecessorCount[info.SourceIdentifier] == 0).ToArray();
        if (roots.Length != 1
            || next.Values.Any(targets => targets.Count > 1)
            || predecessorCount.Values.Any(count => count > 1))
        {
            return null;
        }
        var ordered = new List<SkyrimTopologyElement>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = roots[0].SourceIdentifier;
        while (visited.Add(current))
        {
            ordered.Add(byId[current]);
            var targets = next[current];
            if (targets.Count == 0)
            {
                break;
            }
            current = targets[0];
        }
        return ordered.Count == infos.Count ? ordered.ToArray() : null;
    }

    private static void MapDependentNodes(
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology topology,
        IDictionary<string, SkyrimNarrativeNodePathContext> contexts)
    {
        foreach (var node in projection.Nodes)
        {
            if (contexts.ContainsKey(node.ProjectionIdentifier))
            {
                continue;
            }
            var incoming = projection.Connections
                .Where(connection => connection.TargetNodeIdentifier
                    == node.ProjectionIdentifier)
                .OrderBy(
                    connection => connection.ProjectionIdentifier,
                    StringComparer.Ordinal)
                .ToArray();
            var outgoing = projection.Connections
                .Where(connection => connection.SourceNodeIdentifier
                    == node.ProjectionIdentifier)
                .OrderBy(
                    connection => connection.ProjectionIdentifier,
                    StringComparer.Ordinal)
                .ToArray();
            SkyrimNarrativeNodePathContext? owner = null;
            string? localLabel = null;
            string? appliesTo = null;
            switch (node.Kind)
            {
                case SkyrimNarrativeNodeKind.ConditionGate:
                    owner = outgoing
                        .Select(connection => FindContext(
                            contexts,
                            connection.TargetNodeIdentifier))
                        .FirstOrDefault(context => context is not null);
                    appliesTo = owner?.PathLabel;
                    localLabel = node.Conditions.Count == 1
                        ? "1 condition"
                        : $"{node.Conditions.Count} conditions in source order";
                    break;
                case SkyrimNarrativeNodeKind.PlayerChoice:
                    owner = incoming
                        .Select(connection => FindContext(
                            contexts,
                            connection.SourceNodeIdentifier))
                        .FirstOrDefault(context => context is not null);
                    localLabel = "Explicit topic link";
                    break;
                case SkyrimNarrativeNodeKind.Terminal:
                    owner = incoming
                        .Select(connection => FindContext(
                            contexts,
                            connection.SourceNodeIdentifier))
                        .FirstOrDefault(context => context is not null);
                    localLabel = "Path end";
                    break;
                case SkyrimNarrativeNodeKind.SceneTransition:
                    localLabel = "Scene topic transition";
                    break;
                case SkyrimNarrativeNodeKind.Unresolved:
                    owner = incoming
                        .Select(connection => FindContext(
                            contexts,
                            connection.SourceNodeIdentifier))
                        .FirstOrDefault(context => context is not null);
                    localLabel = "Unresolved continuation";
                    break;
            }
            var sourceElement = node.SourceIdentities
                .Select(identity => topology.FindElement(identity.Identifier))
                .FirstOrDefault(element => element is not null);
            var suffix = node.Kind switch
            {
                SkyrimNarrativeNodeKind.ConditionGate => ".C",
                SkyrimNarrativeNodeKind.PlayerChoice =>
                    $".L{StableToken(sourceElement?.SourceIdentifier
                        ?? node.ProjectionIdentifier)}",
                SkyrimNarrativeNodeKind.Terminal => ".End",
                SkyrimNarrativeNodeKind.SceneTransition =>
                    $"S{StableToken(sourceElement?.SourceIdentifier
                        ?? node.ProjectionIdentifier)}",
                SkyrimNarrativeNodeKind.Unresolved => ".Unresolved",
                _ => string.Empty,
            };
            var path = owner?.PathLabel is { } ownerPath
                ? ownerPath + suffix
                : suffix.TrimStart('.');
            contexts[node.ProjectionIdentifier] =
                new SkyrimNarrativeNodePathContext(
                    node.ProjectionIdentifier,
                    path,
                    owner?.Hierarchy
                        ?? (sourceElement is null
                            ? []
                            : [$"Source: {sourceElement.DisplayLabel}"]),
                    localLabel,
                    appliesTo,
                    orderingEvidence: node.Kind
                        == SkyrimNarrativeNodeKind.ConditionGate
                            ? "The gate is owned by and flows directly to "
                                + "the mapped INFO response."
                            : null);
        }
    }

    private static string PathFor(
        SkyrimTopologyElement? branch,
        SkyrimTopologyElement topic)
    {
        var topicToken = $"T{StableToken(topic.SourceIdentifier)}";
        return branch is null
            ? $"Path {topicToken}"
            : $"Path B{StableToken(branch.SourceIdentifier)}.{topicToken}";
    }

    private static SkyrimNarrativeNodePathContext? FindContext(
        IDictionary<string, SkyrimNarrativeNodePathContext> contexts,
        string nodeIdentifier) =>
        contexts.TryGetValue(nodeIdentifier, out var context)
            ? context
            : null;

    private static string StableToken(string identity)
    {
        var formPart = identity.Split(':', 2)[0];
        var cleaned = new string(formPart
            .Where(char.IsLetterOrDigit)
            .ToArray());
        if (cleaned.Length == 0)
        {
            cleaned = "Unknown";
        }
        return cleaned.Length <= 6 ? cleaned : cleaned[^6..];
    }
}
