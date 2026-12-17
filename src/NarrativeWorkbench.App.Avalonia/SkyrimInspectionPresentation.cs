using NarrativeWorkbench.App.Avalonia;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Core;

namespace NarrativeWorkbench.App.Avalonia;

internal static class SkyrimInspectionPresentation
{
    public static QuestListItem Quest(
        Quest quest,
        SkyrimQuestDetails? details) =>
        new(
            quest,
            quest.EditorId ?? "[No Editor ID]",
            quest.DisplayName ?? "[No display name]",
            quest.Stages.Count,
            "Source",
            quest.SourceIdentifier,
            details?.SourcePlugin ?? SourcePlugin(quest.SourceIdentifier),
            details?.Priority.ToString() ?? "Unavailable",
            details?.QuestFlags ?? "Unavailable",
            details?.EventType ?? "Unavailable",
            details?.AliasCount ?? 0,
            details?.DialogueBranchCount ?? 0,
            details?.DialogueTopicCount ?? 0,
            details?.ReferencedSceneCount ?? 0,
            details?.HasVirtualMachineAdapter == true ? "Present" : "Absent",
            details?.DisplayNameLocalizationState.ToString() ?? "Unavailable");

    public static IReadOnlyList<StageInspectionItem> Stages(
        Quest quest,
        SkyrimQuestTopology? topology)
    {
        return quest.Stages
            .OrderBy(stage => stage.Number)
            .Select(stage =>
            {
                var element = topology?.Elements.FirstOrDefault(candidate =>
                    candidate.Kind == SkyrimTopologyElementKind.Stage
                    && candidate.Metadata.GetValueOrDefault("StageNumber")
                        == stage.Number.ToString());
                var links = element is null || topology is null
                    ? 0
                    : topology.GetIncoming(element.SourceIdentifier).Count
                      + topology.GetOutgoing(element.SourceIdentifier).Count;
                return new StageInspectionItem(
                    stage.Number,
                    stage.LogText ?? $"Stage {stage.Number}",
                    stage.LogText is null ? "No log text" : "Log text resolved",
                    links,
                    element?.SourceIdentifier ?? $"{quest.SourceIdentifier}:stage:{stage.Number}");
            })
            .ToArray();
    }

    public static IReadOnlyList<TopologyElementInspectionItem> TopologyElements(
        SkyrimQuestTopology? topology) => topology?.Elements
            .OrderBy(element => element.Kind)
            .ThenBy(element => element.DisplayLabel, StringComparer.OrdinalIgnoreCase)
            .Select(element => new TopologyElementInspectionItem(
                element.Kind.ToString(),
                element.DisplayLabel,
                element.SourceIdentifier,
                element.SourceIdentity.Scope.ToString(),
                string.Join(" | ", element.Metadata.Select(pair => $"{pair.Key}: {pair.Value}"))))
            .ToArray() ?? [];

    public static IReadOnlyList<TopologyRelationshipInspectionItem> Relationships(
        SkyrimQuestTopology? topology) => topology?.Relationships
            .Select(relationship => new TopologyRelationshipInspectionItem(
                topology.FindElement(relationship.SourceIdentifier)?.Kind.ToString() ?? "Unresolved",
                topology.FindElement(relationship.SourceIdentifier)?.DisplayLabel ?? relationship.SourceIdentifier,
                relationship.Kind.ToString(),
                topology.FindElement(relationship.TargetIdentifier)?.DisplayLabel ?? relationship.TargetIdentifier,
                relationship.SourceIdentifier,
                relationship.TargetIdentifier))
            .ToArray() ?? [];

    public static IReadOnlyList<DialogueAuditInspectionItem> DialogueAudit(
        SkyrimPluginDialogueAudit audit,
        Quest quest,
        SkyrimQuestTopology? topology)
    {
        var ownedIdentities = topology?.Elements
            .Select(element => element.SourceIdentifier)
            .ToHashSet(StringComparer.Ordinal) ?? [];
        return audit.Infos
            .Where(info => string.Equals(
                    info.QuestIdentity,
                    quest.SourceIdentifier,
                    StringComparison.Ordinal)
                || ownedIdentities.Contains(info.SourceIdentity))
            .OrderBy(info => info.TopicIdentity, StringComparer.Ordinal)
            .ThenBy(info => info.DialLocalOrder)
            .Select(info => new DialogueAuditInspectionItem(
                info.SourceIdentity,
                info.TopicEditorId ?? info.TopicIdentity,
                info.DialLocalOrder,
                info.CompletenessStatus.ToString(),
                info.GraphInclusionReason,
                string.Join(", ", info.Ownership),
                $"{info.PredecessorStatus}; previous: {info.PreviousInfoIdentity ?? "none"}",
                info.SpeakerDisplay ?? info.SpeakerIdentity ?? "No speaker evidence",
                $"{info.SpeakerEvidence} / {info.SpeakerStatus}",
                $"{info.ConditionCount} conditions; {info.ConditionGroupState} ({info.ConditionStatus})",
                string.Join(Environment.NewLine, info.ResponseLines.Select(line =>
                    $"{line.ResponseNumber}: {line.Text ?? $"[{line.LocalizationState}]"}")),
                string.Join(", ", info.OutgoingTopicIdentities.DefaultIfEmpty("None mapped")),
                info.TerminalStatus,
                info.HasVirtualMachineAdapter
                    ? $"VMAD present; {info.AttachedScriptCount} attached scripts"
                    : "No VMAD attachment"))
            .ToArray();
    }

    public static IReadOnlyList<ScriptInspectionItem> Scripts(
        SkyrimScriptMap? map) => map?.Nodes
            .OrderBy(node => node.Kind)
            .ThenBy(node => node.DisplayLabel, StringComparer.OrdinalIgnoreCase)
            .Select(node => new ScriptInspectionItem(
                node.DisplayLabel,
                node.Kind.ToString(),
                node.ScriptName ?? node.FragmentName ?? "Identity only",
                node.SourceState.ToString(),
                node.Identifier,
                string.Join(", ", node.SourceIdentities.Select(identity => identity.Identifier))))
            .ToArray() ?? [];

    public static NarrativeGraphDefinition Graph(
        Quest quest,
        SkyrimNarrativeProjection projection,
        SkyrimQuestTopology? topology)
    {
        const int columns = 8;
        var paths = topology is null
            ? null
            : SkyrimNarrativePathContextMapper.Map(projection, topology);
        var ordered = projection.Nodes
            .OrderBy(node => node.ProjectionIdentifier, StringComparer.Ordinal)
            .ToArray();
        var nodes = ordered.Select((node, index) =>
        {
            var conditions = node.Conditions.Count == 0
                ? "No mapped conditions"
                : string.Join(Environment.NewLine, node.Conditions);
            var sources = string.Join(", ", node.SourceIdentities.Select(identity => identity.Identifier));
            var path = paths?.Find(node.ProjectionIdentifier);
            return new NarrativeGraphNodeDefinition(
                node.ProjectionIdentifier,
                node.DisplayLabel,
                $"{conditions}{Environment.NewLine}Source state: {node.SourceState}"
                + (path?.OrderingEvidence is null
                    ? string.Empty
                    : $"{Environment.NewLine}Order: {path.OrderingEvidence}"),
                NodeKind(node.Kind),
                index % columns * 290d,
                 index / columns * 174d,
                 path?.CompactLabel ?? node.EntryRoles.ToString(),
                 LayoutOrderKey(path, node.ProjectionIdentifier),
                 sources,
                node.SourceState.ToString(),
                IsEntry: node.EntryRoles != SkyrimDialogueEntryRole.Unknown,
                IsTerminal: node.Kind == SkyrimNarrativeNodeKind.Terminal,
                QuestStageNumber: QuestStageNumber(node, topology));
        }).ToArray();
        var connections = projection.Connections.Select(connection =>
            new NarrativeGraphConnectionDefinition(
                connection.ProjectionIdentifier,
                connection.SourceNodeIdentifier,
                connection.TargetNodeIdentifier,
                ConnectionKind(connection.Kind))).ToArray();
        return new NarrativeGraphDefinition(
            $"{quest.EditorId ?? quest.SourceIdentifier} read-only narrative projection",
            nodes,
            connections);
    }

    public static DiagnosticInspectionItem Diagnostic(QuestReadDiagnostic diagnostic) =>
        new(
            diagnostic.Severity.ToString(),
            diagnostic.Message,
            diagnostic.SourceContext ?? string.Empty,
            diagnostic.Severity switch
            {
                QuestReadDiagnosticSeverity.Error => "#E26D76",
                QuestReadDiagnosticSeverity.Warning => "#D6A84C",
                _ => "#4FA3FF",
            });

    private static NarrativeGraphNodeKind NodeKind(SkyrimNarrativeNodeKind kind) => kind switch
    {
        SkyrimNarrativeNodeKind.DialogueEntry => NarrativeGraphNodeKind.DialogueEntry,
        SkyrimNarrativeNodeKind.NpcResponse => NarrativeGraphNodeKind.NpcResponse,
        SkyrimNarrativeNodeKind.PlayerChoice => NarrativeGraphNodeKind.PlayerChoice,
        SkyrimNarrativeNodeKind.ConditionGate => NarrativeGraphNodeKind.Condition,
        SkyrimNarrativeNodeKind.QuestStageReference => NarrativeGraphNodeKind.QuestStage,
        SkyrimNarrativeNodeKind.SceneTransition => NarrativeGraphNodeKind.Scene,
        SkyrimNarrativeNodeKind.Terminal => NarrativeGraphNodeKind.Terminal,
        _ => NarrativeGraphNodeKind.Unresolved,
    };

    private static int? QuestStageNumber(
        SkyrimNarrativeNode node,
        SkyrimQuestTopology? topology)
    {
        if (node.Kind != SkyrimNarrativeNodeKind.QuestStageReference
            || topology is null)
        {
            return null;
        }

        foreach (var identity in node.SourceIdentities)
        {
            if (topology.FindElement(identity.Identifier)?.Metadata
                    .TryGetValue("StageNumber", out var raw) == true
                && int.TryParse(raw, out var stageNumber))
            {
                return stageNumber;
            }
        }

        return null;
    }

    private static NarrativeGraphConnectionKind ConnectionKind(
        SkyrimNarrativeConnectionKind kind) => kind switch
    {
        SkyrimNarrativeConnectionKind.Flow => NarrativeGraphConnectionKind.Flow,
        SkyrimNarrativeConnectionKind.Gate => NarrativeGraphConnectionKind.Gate,
        SkyrimNarrativeConnectionKind.ReturnOrLink => NarrativeGraphConnectionKind.TopicLink,
        SkyrimNarrativeConnectionKind.Scene => NarrativeGraphConnectionKind.Scene,
        _ => NarrativeGraphConnectionKind.Unresolved,
    };

    private static string LayoutOrderKey(
        SkyrimNarrativeNodePathContext? path,
        string nodeIdentifier) =>
        path is null
            ? nodeIdentifier
            : string.Join(
                "\u001f",
                path.Hierarchy.Append(path.PathLabel)
                    .Append(path.LocalOrderLabel)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Append(nodeIdentifier));

    private static string SourcePlugin(string identity)
    {
        var separator = identity.LastIndexOf(':');
        return separator >= 0 ? identity[(separator + 1)..] : "Unavailable";
    }
}

public sealed partial class QuestListItem : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(HighlightBackground))]
    private bool _isNpcHighlighted;

    public QuestListItem(
        Quest quest,
        string editorId,
        string displayName,
        int stageCount,
        string ownershipLabel,
        string sourceIdentity,
        string sourcePlugin,
        string priority,
        string flags,
        string eventType,
        int aliasCount,
        int branchCount,
        int topicCount,
        int sceneCount,
        string scriptState,
        string localizationState)
    {
        Quest = quest;
        EditorId = editorId;
        DisplayName = displayName;
        StageCount = stageCount;
        OwnershipLabel = ownershipLabel;
        SourceIdentity = sourceIdentity;
        SourcePlugin = sourcePlugin;
        Priority = priority;
        Flags = flags;
        EventType = eventType;
        AliasCount = aliasCount;
        BranchCount = branchCount;
        TopicCount = topicCount;
        SceneCount = sceneCount;
        ScriptState = scriptState;
        LocalizationState = localizationState;
    }

    public Quest Quest { get; }
    public string EditorId { get; }
    public string DisplayName { get; }
    public int StageCount { get; }
    public string OwnershipLabel { get; }
    public string SourceIdentity { get; }
    public string SourcePlugin { get; }
    public string Priority { get; }
    public string Flags { get; }
    public string EventType { get; }
    public int AliasCount { get; }
    public int BranchCount { get; }
    public int TopicCount { get; }
    public int SceneCount { get; }
    public string ScriptState { get; }
    public string LocalizationState { get; }
    public string HighlightBackground => IsNpcHighlighted ? "#4A3E18" : "Transparent";
}

public sealed record DiagnosticInspectionItem(
    string Severity,
    string Message,
    string SourceContext,
    string Accent);

public sealed record TopologyElementInspectionItem(
    string Kind,
    string DisplayLabel,
    string SourceIdentity,
    string SourceScope,
    string Metadata);

public sealed record TopologyRelationshipInspectionItem(
    string SourceKind,
    string Source,
    string Relationship,
    string Target,
    string SourceIdentity,
    string TargetIdentity);

public sealed record DialogueAuditInspectionItem(
    string SourceIdentity,
    string Topic,
    int LocalOrder,
    string Completeness,
    string Explanation,
    string Ownership,
    string Ordering,
    string Speaker,
    string SpeakerEvidence,
    string Conditions,
    string Responses,
    string Continuations,
    string TerminalState,
    string ScriptState);

public sealed record ScriptInspectionItem(
    string Owner,
    string Kind,
    string Attachment,
    string SourceState,
    string SourceIdentity,
    string RelatedIdentities);

public sealed record StageInspectionItem(
    int Number,
    string Label,
    string LogState,
    int RelationshipCount,
    string SourceIdentity);
