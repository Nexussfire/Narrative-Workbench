using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

/// <summary>
/// Builds transient conversation presentation evidence for a draft graph.
/// The adapter context types are used only as a shared presentation surface;
/// no values produced here are persisted or treated as Skyrim identities.
/// </summary>
internal static class AuthoringConversationContextPresentation
{
    public static SkyrimNarrativeConversationContext Build(
        AuthoringNarrativeProjection projection,
        NarrativeAuthoringDocument document,
        SkyrimNarrativeConversationContext? sourceContext = null)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(document);

        var nodesById = projection.Nodes.ToDictionary(
            value => value.NodeId,
            StringComparer.Ordinal);
        var conversations = document.NarrativeFlow.Conversations
            .Where(value => value.OwningQuestId == document.AuthoringQuestId)
            .OrderBy(value => value.Order)
            .ThenBy(value => value.ConversationId.Value, StringComparer.Ordinal)
            .ToArray();
        var assigned = new HashSet<string>(StringComparer.Ordinal);
        var regions = new List<SkyrimNarrativeRegionDescriptor>();
        var nodeContexts = new List<SkyrimNarrativeTurnNodeContext>();

        foreach (var conversation in conversations)
        {
            var key = RegionKey(conversation.ConversationId);
            var members = conversation.OrderedNodeIds
                .Where(nodesById.ContainsKey)
                .ToArray();
            assigned.UnionWith(members);
            regions.Add(new SkyrimNarrativeRegionDescriptor(
                key,
                conversation.Title,
                SkyrimNarrativeRegionEvidenceKind.Topic,
                SkyrimNarrativeEvidenceStatus.Proven,
                members,
                [conversation.ConversationId.Value]));

            for (var index = 0; index < members.Length; index++)
            {
                var node = nodesById[members[index]];
                nodeContexts.Add(new SkyrimNarrativeTurnNodeContext(
                    node.NodeId,
                    Role(node.Kind),
                    key,
                    OrderLabel(node.Kind, index),
                    SkyrimNarrativeEvidenceStatus.Proven,
                    "Authored Conversation membership"));
            }
        }

        if (sourceContext is not null)
        {
            var authoringBySource = document.Nodes
                .Where(node => !string.IsNullOrWhiteSpace(node.SourceProjectionId))
                .GroupBy(node => node.SourceProjectionId!, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(node => node.AuthoringNodeId).ToArray(),
                    StringComparer.Ordinal);
            foreach (var sourceRegion in sourceContext.Regions)
            {
                var members = sourceRegion.MemberNodeIdentifiers
                    .SelectMany(sourceId => authoringBySource.GetValueOrDefault(
                        sourceId, []))
                    .Where(nodeId => !assigned.Contains(nodeId))
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                if (members.Length == 0)
                {
                    continue;
                }

                assigned.UnionWith(members);
                regions.Add(new SkyrimNarrativeRegionDescriptor(
                    $"source:{sourceRegion.RegionKey}",
                    sourceRegion.DisplayLabel,
                    sourceRegion.EvidenceKind,
                    sourceRegion.EvidenceStatus,
                    members,
                    sourceRegion.EvidenceIdentifiers,
                    diagnostic: "Imported source context; authored membership takes precedence."));
                foreach (var nodeId in members)
                {
                    var sourceId = document.Nodes.First(node =>
                        node.AuthoringNodeId == nodeId).SourceProjectionId;
                    var sourceNode = sourceId is null
                        ? null
                        : sourceContext.NodeContexts.GetValueOrDefault(sourceId);
                    nodeContexts.Add(new SkyrimNarrativeTurnNodeContext(
                        nodeId,
                        sourceNode?.Role ?? Role(nodesById[nodeId].Kind),
                        $"source:{sourceRegion.RegionKey}",
                        sourceNode?.OrderLabel,
                        sourceNode?.EvidenceStatus ?? sourceRegion.EvidenceStatus,
                        sourceNode?.Diagnostic));
                }
            }
        }

        var unplaced = projection.Nodes
            .Where(node => !assigned.Contains(node.NodeId))
            .Select(node => node.NodeId)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (unplaced.Length > 0)
        {
            const string key = "region:unplaced";
            regions.Add(new SkyrimNarrativeRegionDescriptor(
                key,
                "Unplaced conversation content",
                SkyrimNarrativeRegionEvidenceKind.Unresolved,
                SkyrimNarrativeEvidenceStatus.Unresolved,
                unplaced,
                diagnostic: "No authored Conversation membership is available."));
            foreach (var nodeId in unplaced)
            {
                var node = nodesById[nodeId];
                nodeContexts.Add(new SkyrimNarrativeTurnNodeContext(
                    nodeId,
                    Role(node.Kind),
                    key,
                    null,
                    SkyrimNarrativeEvidenceStatus.Unresolved,
                    "No authored Conversation membership is available."));
            }
        }

        var nodeKinds = projection.Nodes.ToDictionary(
            value => value.NodeId,
            value => value.Kind,
            StringComparer.Ordinal);
        var connectionContexts = projection.Connections.Select(connection =>
        {
            var relationship = Relationship(connection, nodeKinds);
            return new SkyrimNarrativeTurnConnectionContext(
                connection.ConnectionId,
                relationship.Kind,
                relationship.Status,
                relationship.Order,
                relationship.Diagnostic);
        });

        return new SkyrimNarrativeConversationContext(
            regions,
            nodeContexts,
            connectionContexts,
            projection.Diagnostics.Select(value => value.Message));
    }

    public static string RegionKey(ConversationId conversationId) =>
        $"authoring-conversation:{conversationId.Value}";

    private static SkyrimNarrativeTurnNodeRole Role(AuthoringNodeKind kind) => kind switch
    {
        AuthoringNodeKind.DialogueEntry => SkyrimNarrativeTurnNodeRole.Prompt,
        AuthoringNodeKind.DialogueMenu => SkyrimNarrativeTurnNodeRole.ChoiceSet,
        AuthoringNodeKind.PlayerChoice => SkyrimNarrativeTurnNodeRole.Choice,
        AuthoringNodeKind.NpcResponse => SkyrimNarrativeTurnNodeRole.Response,
        AuthoringNodeKind.Condition => SkyrimNarrativeTurnNodeRole.Condition,
        AuthoringNodeKind.Terminal => SkyrimNarrativeTurnNodeRole.Terminal,
        AuthoringNodeKind.SceneTransition => SkyrimNarrativeTurnNodeRole.Scene,
        AuthoringNodeKind.Unresolved => SkyrimNarrativeTurnNodeRole.Unresolved,
        _ => SkyrimNarrativeTurnNodeRole.Unknown,
    };

    private static string OrderLabel(AuthoringNodeKind kind, int index) => kind switch
    {
        AuthoringNodeKind.PlayerChoice => $"Choice {index + 1}",
        AuthoringNodeKind.NpcResponse => $"Response {index + 1}",
        _ => $"Turn {index + 1}",
    };

    private static (SkyrimNarrativeTurnRelationshipKind Kind,
        SkyrimNarrativeEvidenceStatus Status, int? Order, string? Diagnostic)
        Relationship(
            AuthoringNarrativeProjectionConnection connection,
            IReadOnlyDictionary<string, AuthoringNodeKind> nodeKinds)
    {
        if (connection.Kind == ConditionConnectionKind.Unresolved)
        {
            return (SkyrimNarrativeTurnRelationshipKind.Unresolved,
                SkyrimNarrativeEvidenceStatus.Unresolved, null,
                "Authored connection is unresolved.");
        }

        if (connection.Kind == ConditionConnectionKind.Gate)
        {
            return (SkyrimNarrativeTurnRelationshipKind.ConditionGate,
                SkyrimNarrativeEvidenceStatus.Proven, null, null);
        }

        if (nodeKinds.GetValueOrDefault(connection.SourceNodeId)
            == AuthoringNodeKind.PlayerChoice)
        {
            return (SkyrimNarrativeTurnRelationshipKind.ChoiceRoute,
                SkyrimNarrativeEvidenceStatus.Proven, null, null);
        }

        if (connection.Kind == ConditionConnectionKind.MenuTransition
            && nodeKinds.GetValueOrDefault(connection.SourceNodeId)
                == AuthoringNodeKind.NpcResponse
            && nodeKinds.GetValueOrDefault(connection.TargetNodeId)
                == AuthoringNodeKind.DialogueMenu)
        {
            return (SkyrimNarrativeTurnRelationshipKind.MenuTransition,
                SkyrimNarrativeEvidenceStatus.Proven, null, null);
        }

        if (connection.Kind is ConditionConnectionKind.ReturnOrLink
            or ConditionConnectionKind.MenuReturn
            or ConditionConnectionKind.MenuTransition)
        {
            return (SkyrimNarrativeTurnRelationshipKind.ReturnOrReoffer,
                SkyrimNarrativeEvidenceStatus.Proven, null, null);
        }

        if (nodeKinds.GetValueOrDefault(connection.TargetNodeId)
            == AuthoringNodeKind.Terminal)
        {
            return (SkyrimNarrativeTurnRelationshipKind.Terminal,
                SkyrimNarrativeEvidenceStatus.Proven, null, null);
        }

        if (nodeKinds.GetValueOrDefault(connection.SourceNodeId)
            == AuthoringNodeKind.NpcResponse
            && nodeKinds.GetValueOrDefault(connection.TargetNodeId)
                == AuthoringNodeKind.NpcResponse)
        {
            return (SkyrimNarrativeTurnRelationshipKind.ResponseContinuation,
                SkyrimNarrativeEvidenceStatus.Proven, null, null);
        }

        if (connection.Kind == ConditionConnectionKind.Scene)
        {
            return (SkyrimNarrativeTurnRelationshipKind.Scene,
                SkyrimNarrativeEvidenceStatus.Partial, null,
                "Authored scene relationship has no spatial interpretation here.");
        }

        return (SkyrimNarrativeTurnRelationshipKind.Entry,
            SkyrimNarrativeEvidenceStatus.Proven, null, null);
    }
}
