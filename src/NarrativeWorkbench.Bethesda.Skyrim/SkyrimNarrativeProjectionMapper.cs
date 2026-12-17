using System.Globalization;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimNarrativeProjectionMapper
{
    public static SkyrimNarrativeProjection Map(
        SkyrimQuestTopology topology,
        IEnumerable<SkyrimNpcQuestAssociation>? npcConnections = null,
        IIdentityResolver? referenceResolver = null,
        bool npcConnectionsComplete = true)
    {
        ArgumentNullException.ThrowIfNull(topology);

        var builder = new Builder(topology);
        var topics = topology.Elements
            .Where(element =>
                element.Kind == SkyrimTopologyElementKind.DialogueTopic
                && element.SourceIdentity.Scope
                    == SkyrimTopologySourceScope.PresentInSelectedPlugin)
            .OrderBy(element => element.SourceIdentifier, StringComparer.Ordinal)
            .ToArray();
        var branches = topology.Elements
            .Where(element =>
                element.Kind == SkyrimTopologyElementKind.DialogueBranch)
            .OrderBy(element => element.SourceIdentifier, StringComparer.Ordinal)
            .ToArray();
        var branchRootTopicIds = branches
            .SelectMany(branch => topology.GetOutgoing(branch.SourceIdentifier))
            .Where(relationship => relationship.Kind
                == SkyrimTopologyRelationshipKind.LinksTo)
            .Select(relationship => relationship.TargetIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var continuationTopicIds = topology.Relationships
            .Where(relationship => relationship.Kind
                == SkyrimTopologyRelationshipKind.LinksTo
                && topology.FindElement(relationship.TargetIdentifier)?.Kind
                    == SkyrimTopologyElementKind.DialogueTopic
                && topology.FindElement(relationship.SourceIdentifier)?.Kind
                    is SkyrimTopologyElementKind.DialogueInfo
                        or SkyrimTopologyElementKind.DialogueTopic)
            .Select(relationship => relationship.TargetIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var sceneTopicIds = topology.Relationships
            .Where(relationship => relationship.Kind
                == SkyrimTopologyRelationshipKind.References
                && topology.FindElement(relationship.SourceIdentifier)?.Kind
                    == SkyrimTopologyElementKind.Scene
                && topology.FindElement(relationship.TargetIdentifier)?.Kind
                    == SkyrimTopologyElementKind.DialogueTopic)
            .Select(relationship => relationship.TargetIdentifier)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var topic in topics)
        {
            var startingBranches = branches
                .Where(branch => topology.GetOutgoing(branch.SourceIdentifier)
                    .Any(relationship =>
                        relationship.Kind
                            == SkyrimTopologyRelationshipKind.LinksTo
                        && relationship.TargetIdentifier
                            == topic.SourceIdentifier))
                .ToArray();
            var sources = new[] { topic.SourceIdentity }
                .Concat(startingBranches.Select(branch => branch.SourceIdentity));
            var roles = SkyrimDialogueEntryRole.Unknown;
            if (branchRootTopicIds.Contains(topic.SourceIdentifier))
            {
                roles |= SkyrimDialogueEntryRole.BranchRoot;
            }
            if (continuationTopicIds.Contains(topic.SourceIdentifier))
            {
                roles |= SkyrimDialogueEntryRole.ContinuationEntry;
            }
            if (sceneTopicIds.Contains(topic.SourceIdentifier))
            {
                roles |= SkyrimDialogueEntryRole.SceneEntry;
            }
            if (topic.Metadata.GetValueOrDefault("TopicSubtype")
                == "SharedInfo")
            {
                roles |= SkyrimDialogueEntryRole.SharedEntry;
            }
            builder.AddNode(
                EntryId(topic.SourceIdentifier),
                SkyrimNarrativeNodeKind.DialogueEntry,
                topic.DisplayLabel,
                sources,
                entryRoles: roles,
                sourcePattern: SourcePattern(topic),
                metadata: SelectMetadata(
                    topic,
                    "TopicText",
                    "TopicEditorId",
                    "TopicCategory",
                    "TopicSubtype",
                    "TopicFlags",
                    "TopicPriority"));

            if (startingBranches.Length > 1)
            {
                builder.AddDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    $"Dialogue topic '{topic.DisplayLabel}' is a starting topic for multiple branches.",
                    EntryId(topic.SourceIdentifier));
            }
        }

        foreach (var branch in branches)
        {
            var startingTopics = topology.GetOutgoing(branch.SourceIdentifier)
                .Where(relationship =>
                    relationship.Kind == SkyrimTopologyRelationshipKind.LinksTo)
                .Select(relationship =>
                    topology.FindElement(relationship.TargetIdentifier))
                .Where(element =>
                    element?.Kind == SkyrimTopologyElementKind.DialogueTopic)
                .Cast<SkyrimTopologyElement>()
                .ToArray();
            if (startingTopics.Length == 0)
            {
                var unresolvedId = $"unresolved-entry:{branch.SourceIdentifier}";
                builder.AddNode(
                    unresolvedId,
                    SkyrimNarrativeNodeKind.Unresolved,
                    $"No starting topic: {branch.DisplayLabel}",
                    [branch.SourceIdentity]);
                builder.AddDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    $"Dialogue branch '{branch.DisplayLabel}' has no mapped starting topic.",
                    unresolvedId);
            }
            else
            {
                foreach (var unresolvedTopic in startingTopics.Where(topic =>
                    topic.SourceIdentity.Scope
                        == SkyrimTopologySourceScope.ExternalReferenceUnresolved))
                {
                    var unresolvedId =
                        $"unresolved-entry:{branch.SourceIdentifier}:{unresolvedTopic.SourceIdentifier}";
                    builder.AddNode(
                        unresolvedId,
                        SkyrimNarrativeNodeKind.Unresolved,
                        $"Unresolved start: {unresolvedTopic.DisplayLabel}",
                        [branch.SourceIdentity, unresolvedTopic.SourceIdentity]);
                    builder.AddDiagnostic(
                        QuestReadDiagnosticSeverity.Warning,
                        $"Starting topic '{unresolvedTopic.DisplayLabel}' for branch '{branch.DisplayLabel}' is unresolved.",
                        unresolvedId);
                }

                if (startingTopics.Length > 1)
                {
                    builder.AddDiagnostic(
                        QuestReadDiagnosticSeverity.Warning,
                        $"Dialogue branch '{branch.DisplayLabel}' has multiple mapped starting topics.",
                        startingTopics
                            .Select(topic => EntryId(topic.SourceIdentifier))
                            .FirstOrDefault(id => builder.ContainsNode(id)));
                }
            }
        }

        MapTopicResponses(
            builder,
            topics,
            npcConnections,
            referenceResolver,
            npcConnectionsComplete);
        MapTopicLinksWithoutInfoSource(builder, topics);
        MapSceneTransitions(builder);

        if (!topology.Completeness.IsComplete)
        {
            builder.AddDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                "The narrative projection is incomplete because its source topology does not traverse winning overrides or master-only records.");
        }

        return builder.Build();
    }

    private static void MapTopicResponses(
        Builder builder,
        IEnumerable<SkyrimTopologyElement> topics,
        IEnumerable<SkyrimNpcQuestAssociation>? npcConnections,
        IIdentityResolver? referenceResolver,
        bool npcConnectionsComplete)
    {
        foreach (var topic in topics)
        {
            var infos = builder.Topology
                .GetOutgoing(topic.SourceIdentifier)
                .Where(relationship =>
                    relationship.Kind
                        == SkyrimTopologyRelationshipKind.Contains)
                .Select(relationship =>
                    builder.Topology.FindElement(
                        relationship.TargetIdentifier))
                .Where(element =>
                    element?.Kind == SkyrimTopologyElementKind.DialogueInfo)
                .Cast<SkyrimTopologyElement>()
                .DistinctBy(
                    element => element.SourceIdentifier,
                    StringComparer.Ordinal)
                .OrderBy(element => SourceOrder(element))
                .ThenBy(
                    element => element.SourceIdentifier,
                    StringComparer.Ordinal)
                .ToArray();

            var candidateOrders = BuildCandidateOrders(
                builder,
                topic,
                infos);

            foreach (var info in infos)
            {
                var hasContinuation = HasTopicLink(
                    builder.Topology,
                    info.SourceIdentifier);
                var isGoodbye = info.Metadata.TryGetValue(
                    "Goodbye",
                    out var goodbye)
                    && bool.TryParse(goodbye, out var goodbyeValue)
                    && goodbyeValue;
                var speakerResolution = ResolveSpeaker(
                    builder.Topology,
                    info,
                    npcConnections,
                    referenceResolver,
                    npcConnectionsComplete);
                var speakerDisplay =
                    speakerResolution.ResolvedCandidate?.DisplayLabel;
                if (speakerDisplay is null
                    && info.Metadata.GetValueOrDefault("SpeakerDisplay")
                        is { } explicitDisplay
                    && IsResolvedDisplay(explicitDisplay))
                {
                    speakerDisplay = explicitDisplay;
                }
                var metadata = SelectMetadata(
                    info,
                    "InfoPrompt",
                    "PromptLocalization",
                    "BehaviorFlags",
                    "ResetHours",
                    "FavorLevel",
                    "MajorFlags",
                    "IsDeleted",
                    "AudioOutputOverrideIdentity",
                    "AudioOutputOverrideDisplay",
                    "HasRawData",
                    "UninterpretedDataCount",
                    "VmadSummary",
                    "CompletenessStatus",
                    "ResponseLineCount").ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value,
                        StringComparer.Ordinal);
                var candidateOrder = candidateOrders[info.SourceIdentifier];
                metadata["CandidateOrder"] = candidateOrder.Order.ToString(
                    CultureInfo.InvariantCulture);
                metadata["CandidateOrderStatus"] = candidateOrder.IsProven
                    ? "Proven"
                    : "Unproven";
                metadata["ContinuationStatus"] = isGoodbye
                    ? "ProvenTerminal"
                    : hasContinuation
                        ? "ProvenOutgoing"
                        : "Unknown";
                builder.AddNode(
                    ResponseId(info.SourceIdentifier),
                    SkyrimNarrativeNodeKind.NpcResponse,
                    info.Metadata.GetValueOrDefault("ResponseText")
                        ?? info.DisplayLabel,
                    [info.SourceIdentity],
                    GetConditionLabels(builder.Topology, info),
                    speakerDisplay,
                    speakerResolution: speakerResolution,
                    endsConversationFlag: isGoodbye,
                    hasContinuation: hasContinuation,
                    sourcePattern: SourcePattern(info),
                    metadata: metadata,
                    responseLines: ResponseLines(info));
                EnsureConditionGate(builder, info);
            }

            foreach (var info in infos.OrderBy(value =>
                         candidateOrders[value.SourceIdentifier].Order))
            {
                builder.AddConnection(
                    EntryId(topic.SourceIdentifier),
                    FlowTarget(builder, info.SourceIdentifier),
                    "Candidate INFO",
                    SkyrimNarrativeConnectionKind.EntryCandidate);
            }

            foreach (var info in infos)
            {
                MapInfoTopicLinks(builder, info);

                var hasContinuation = HasTopicLink(
                    builder.Topology,
                    info.SourceIdentifier);
                var isGoodbye = info.Metadata.TryGetValue(
                    "Goodbye",
                    out var goodbye)
                    && bool.TryParse(goodbye, out var goodbyeValue)
                    && goodbyeValue;
                if (isGoodbye)
                {
                    var terminalId = $"terminal:{info.SourceIdentifier}";
                    builder.AddNode(
                        terminalId,
                        SkyrimNarrativeNodeKind.Terminal,
                        "Goodbye",
                        [info.SourceIdentity]);
                    builder.AddConnection(
                        ResponseId(info.SourceIdentifier),
                        terminalId,
                        "Goodbye");
                    if (hasContinuation)
                    {
                        builder.AddDiagnostic(
                            QuestReadDiagnosticSeverity.Warning,
                            $"INFO '{info.DisplayLabel}' is marked Goodbye but also has a mapped continuation.",
                        terminalId);
                    }
                }
                else if (!hasContinuation)
                {
                    builder.AddDiagnostic(
                        QuestReadDiagnosticSeverity.Information,
                        $"INFO '{info.DisplayLabel}' has no proven continuation or terminal; its outgoing state remains unknown.",
                        ResponseId(info.SourceIdentifier));
                }
            }

            if (infos.Length == 0)
            {
                builder.AddDiagnostic(
                    QuestReadDiagnosticSeverity.Information,
                    $"Dialogue topic '{topic.DisplayLabel}' has no mapped INFO records; no terminal is inferred.",
                    EntryId(topic.SourceIdentifier));
            }
        }
    }

    private static IReadOnlyDictionary<string, InfoCandidateOrder>
        BuildCandidateOrders(
            Builder builder,
            SkyrimTopologyElement topic,
            IReadOnlyList<SkyrimTopologyElement> infos)
    {
        var siblingIds = infos.Select(value => value.SourceIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var siblingLinks = infos.SelectMany(info => builder.Topology
                .GetOutgoing(info.SourceIdentifier)
                .Where(relationship => relationship.Kind
                    == SkyrimTopologyRelationshipKind.LinksTo
                    && siblingIds.Contains(relationship.TargetIdentifier)))
            .Distinct()
            .ToArray();
        var incoming = infos.ToDictionary(
            value => value.SourceIdentifier,
            value => siblingLinks.Count(link => link.TargetIdentifier
                == value.SourceIdentifier),
            StringComparer.Ordinal);
        var outgoing = infos.ToDictionary(
            value => value.SourceIdentifier,
            value => siblingLinks.Where(link => link.SourceIdentifier
                    == value.SourceIdentifier)
                .Select(link => link.TargetIdentifier)
                .Distinct(StringComparer.Ordinal)
                .ToArray(),
            StringComparer.Ordinal);
        var roots = infos.Where(value => incoming[value.SourceIdentifier] == 0)
            .ToArray();
        var isLinear = infos.Count == 1
            || siblingLinks.Length == infos.Count - 1
                && roots.Length == 1
                && incoming.Values.All(value => value <= 1)
                && outgoing.Values.All(value => value.Length <= 1);
        var ordered = new List<string>();
        if (isLinear && infos.Count > 0)
        {
            var current = roots.Length == 1
                ? roots[0].SourceIdentifier
                : infos[0].SourceIdentifier;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (visited.Add(current))
            {
                ordered.Add(current);
                if (outgoing[current].Length != 1)
                {
                    break;
                }
                current = outgoing[current][0];
            }
            isLinear = ordered.Count == infos.Count;
        }

        if (!isLinear)
        {
            ordered = infos.OrderBy(SourceOrder)
                .ThenBy(value => value.SourceIdentifier, StringComparer.Ordinal)
                .Select(value => value.SourceIdentifier)
                .ToList();
            if (infos.Count > 1)
            {
                builder.AddDiagnostic(
                    QuestReadDiagnosticSeverity.Information,
                    $"Dialogue topic '{topic.DisplayLabel}' has incomplete or ambiguous sibling INFO ordering; deterministic source order is used for placement only.",
                    EntryId(topic.SourceIdentifier));
            }
        }

        foreach (var info in infos)
        {
            var previous = info.Metadata.GetValueOrDefault(
                "PreviousDialogIdentity");
            if (!string.IsNullOrWhiteSpace(previous)
                && !siblingIds.Contains(previous))
            {
                builder.AddDiagnostic(
                    QuestReadDiagnosticSeverity.Information,
                    $"INFO '{info.DisplayLabel}' references a PreviousDialog outside its sibling DIAL set; the reference is preserved but does not order this topic.",
                    ResponseId(info.SourceIdentifier));
            }
        }

        return ordered.Select((identifier, index) => new
            {
                identifier,
                value = new InfoCandidateOrder(index, isLinear),
            })
            .ToDictionary(value => value.identifier, value => value.value,
                StringComparer.Ordinal);
    }

    private static SkyrimSpeakerResolution ResolveSpeaker(
        SkyrimQuestTopology topology,
        SkyrimTopologyElement info,
        IEnumerable<SkyrimNpcQuestAssociation>? npcConnections,
        IIdentityResolver? referenceResolver,
        bool npcConnectionsComplete)
    {
        var candidates = new List<SkyrimSpeakerCandidate>();
        var unresolvedEvidence = new List<string>();
        if (info.Metadata.GetValueOrDefault("SpeakerIdentity") is { } identity)
        {
            candidates.Add(new SkyrimSpeakerCandidate(
                identity,
                info.Metadata.GetValueOrDefault("SpeakerDisplay")
                    ?? $"[Unresolved {identity}]",
                "Explicit INFO speaker"));
        }

        foreach (var condition in GetConditions(topology, info).Where(
                     condition => condition.Metadata.GetValueOrDefault(
                         "Function") == "GetIsID"
                         && condition.Metadata.GetValueOrDefault(
                             "Parameter1Identity") is not null
                         && IsPositiveSpeakerCondition(condition)))
        {
            var conditionIdentity = condition.Metadata["Parameter1Identity"];
            var runOnAlias = TryGetRunOnAlias(topology, condition);
            var runOn = condition.Metadata.GetValueOrDefault("RunOnType");
            if (!IsSpeakerRunOn(runOn, runOnAlias))
            {
                continue;
            }

            candidates.Add(new SkyrimSpeakerCandidate(
                conditionIdentity,
                condition.Metadata.GetValueOrDefault("Parameter1Display")
                    ?? $"[Unresolved {conditionIdentity}]",
                runOnAlias is null
                    ? "GetIsID speaker condition"
                    : $"GetIsID speaker condition on quest alias '{runOnAlias.DisplayLabel}'",
                runOnAlias?.SourceIdentifier));
        }

        foreach (var alias in topology.GetOutgoing(info.SourceIdentifier)
                     .Where(relationship => relationship.Kind
                         == SkyrimTopologyRelationshipKind.UsesAlias)
                     .Select(relationship => topology.FindElement(
                         relationship.TargetIdentifier))
                     .Where(element => element?.Kind
                         == SkyrimTopologyElementKind.Alias)
                     .Cast<SkyrimTopologyElement>())
        {
            var aliasConditions = GetConditions(topology, info)
                .Where(condition => IsPositiveAliasSpeakerCondition(
                    condition,
                    alias));
            if (!aliasConditions.Any())
            {
                unresolvedEvidence.Add(
                    $"Quest alias '{alias.Metadata.GetValueOrDefault("AliasName")
                        ?? alias.DisplayLabel}' is referenced by the INFO, "
                    + "but its CTDA does not prove a positive speaker match.");
                continue;
            }

            var aliasReferences = new[]
            {
                (
                    Identity: alias.Metadata.GetValueOrDefault(
                        "FixedReferenceIdentity"),
                    Display: alias.Metadata.GetValueOrDefault(
                        "FixedReferenceDisplay"),
                    Kind: "fixed"),
                (
                    Identity: alias.Metadata.GetValueOrDefault(
                        "ForcedReferenceIdentity"),
                    Display: alias.Metadata.GetValueOrDefault(
                        "ForcedReferenceDisplay"),
                    Kind: "forced"),
            }
            .Where(reference => !string.IsNullOrWhiteSpace(reference.Identity))
            .ToArray();
            if (aliasReferences.Length == 0)
            {
                unresolvedEvidence.Add(
                    $"Quest alias '{alias.Metadata.GetValueOrDefault("AliasName")
                        ?? alias.DisplayLabel}' has no proven actor/reference fill.");
                continue;
            }

            foreach (var reference in aliasReferences)
            {
                candidates.Add(new SkyrimSpeakerCandidate(
                    reference.Identity!,
                    reference.Display
                        ?? $"[Unresolved {reference.Identity}]",
                    "Quest alias speaker condition ("
                        + reference.Kind + "): "
                        + string.Join(
                            ", ",
                            aliasConditions.Select(condition =>
                                condition.DisplayLabel)),
                    alias.SourceIdentifier));
            }
        }

        var directDistinct = NormalizeCandidates(
            candidates,
            referenceResolver);
        var resolvedDirect = directDistinct
            .Where(IsResolvedCandidate)
            .ToArray();

        if (resolvedDirect.Length > 1)
        {
            return new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Ambiguous,
                directDistinct,
                "Multiple distinct direct canonical actor identities can own this response.");
        }

        if (resolvedDirect.Length == 1)
        {
            return new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Resolved,
                directDistinct);
        }

        if (!npcConnectionsComplete
            && unresolvedEvidence.Count == 0
            && directDistinct.Count == 0)
        {
            return new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Pending,
                diagnostic:
                    "Speaker resolution is awaiting NPC Connections and reference-context completion.");
        }

        var contextual = string.Equals(
                info.Metadata.GetValueOrDefault("SourcePattern"),
                "Shared",
                StringComparison.OrdinalIgnoreCase)
            ? []
            : BuildNpcConnectionCandidates(
                topology,
                npcConnections,
                referenceResolver);
        // NPC Connections is contextual fallback only.  Once the source INFO
        // has supplied a direct (even unresolved) identity or an alias fill
        // diagnostic, broad quest membership must not invent a speaker.
        if (contextual.Count > 0
            && directDistinct.Count == 0
            && unresolvedEvidence.Count == 0)
        {
            return BuildSpeakerResolution(
                contextual,
                "NPC Connections identified multiple plausible actors for this quest/dialogue context.");
        }

        if (!npcConnectionsComplete
            && unresolvedEvidence.Count == 0
            && directDistinct.Count > 0
            && directDistinct.All(candidate => !IsResolvedCandidate(candidate)))
        {
            return new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Pending,
                directDistinct,
                "Speaker resolution is awaiting reference-context completion.");
        }

        if (directDistinct.Count > 1)
        {
            return new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Unresolved,
                directDistinct,
                "Multiple source evidence paths remain, but no distinct canonical actor identity has been resolved.");
        }

        if (directDistinct.Count == 1)
        {
            return new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Unresolved,
                directDistinct,
                "Speaker evidence exists, but NWREF could not resolve the actor identity.");
        }

        if (unresolvedEvidence.Count > 0)
        {
            return new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Unresolved,
                diagnostic: string.Join(" ", unresolvedEvidence));
        }

        return new SkyrimSpeakerResolution(
            SkyrimSpeakerResolutionStatus.Unresolved,
            diagnostic: "No unique speaker evidence was mapped.");
    }

    private static IReadOnlyList<SkyrimSpeakerCandidate> NormalizeCandidates(
        IEnumerable<SkyrimSpeakerCandidate> candidates,
        IIdentityResolver? referenceResolver) =>
        SkyrimSpeakerCandidateMerger.Collapse(
            ResolveReferenceCandidates(candidates, referenceResolver));

    private static IReadOnlyList<SkyrimSpeakerCandidate>
        BuildNpcConnectionCandidates(
            SkyrimQuestTopology topology,
            IEnumerable<SkyrimNpcQuestAssociation>? npcConnections,
            IIdentityResolver? referenceResolver)
    {
        if (npcConnections is null)
        {
            return [];
        }

        var candidates = npcConnections
            .SelectMany(association => association.Quests
                .Where(quest => string.Equals(
                    quest.QuestSourceIdentifier,
                    topology.QuestSourceIdentifier,
                    StringComparison.Ordinal))
                .Select(quest => new SkyrimSpeakerCandidate(
                    association.SourceIdentity,
                    association.DisplayName,
                    $"NPC Connections -> {quest.DisplayLabel}: "
                        + string.Join(", ", quest.Evidence))))
            .ToArray();
        return NormalizeCandidates(candidates, referenceResolver);
    }

    private static SkyrimSpeakerResolution BuildSpeakerResolution(
        IReadOnlyList<SkyrimSpeakerCandidate> candidates,
        string ambiguousDiagnostic)
    {
        var normalized = SkyrimSpeakerCandidateMerger.Collapse(candidates);
        var resolved = normalized
            .Where(IsResolvedCandidate)
            .ToArray();
        if (resolved.Length > 1)
        {
            return new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Ambiguous,
                normalized,
                ambiguousDiagnostic);
        }

        if (resolved.Length == 1)
        {
            return new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Resolved,
                normalized);
        }

        return normalized.Count == 0
            ? new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Unresolved,
                diagnostic:
                    "NPC Connections supplied no usable speaker evidence.")
            : new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Unresolved,
                normalized,
                "NPC Connections supplied evidence, but the actor identity remains unresolved.");
    }

    private static bool IsPositiveSpeakerCondition(
        SkyrimTopologyElement condition)
    {
        if (!IsPositiveCondition(condition))
        {
            return false;
        }

        var runOn = condition.Metadata.GetValueOrDefault("RunOnType");
        return string.IsNullOrWhiteSpace(runOn)
            || runOn.Equals("Subject", StringComparison.OrdinalIgnoreCase)
            || runOn.Equals("QuestAlias", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPositiveAliasSpeakerCondition(
        SkyrimTopologyElement condition,
        SkyrimTopologyElement alias)
    {
        if (!string.Equals(
                condition.Metadata.GetValueOrDefault("Function"),
                "GetIsAliasRef",
                StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(
                alias.Metadata.GetValueOrDefault("AliasId"),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var aliasId)
            || !int.TryParse(
                condition.Metadata.GetValueOrDefault("Parameter1Raw"),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var conditionAliasId)
            || aliasId != conditionAliasId
            || !IsPositiveCondition(condition))
        {
            return false;
        }

        var runOnAlias = TryGetRunOnAliasFromMetadata(
            condition.Metadata,
            aliasId,
            alias);
        var runOn = condition.Metadata.GetValueOrDefault("RunOnType");
        return IsSpeakerRunOn(runOn, runOnAlias);
    }

    private static bool IsPositiveCondition(
        SkyrimTopologyElement condition)
    {
        var isOr = condition.Metadata.GetValueOrDefault("IsOrCondition");
        if (bool.TryParse(isOr, out var orCondition) && orCondition)
        {
            return false;
        }

        var comparison = condition.Metadata.GetValueOrDefault(
                "ComparisonOperatorSymbol")
            ?? condition.Metadata.GetValueOrDefault("ComparisonOperator");
        if (!string.IsNullOrWhiteSpace(comparison)
            && comparison is not "=="
            && comparison is not "="
            && !comparison.Equals("Equal", StringComparison.OrdinalIgnoreCase)
            && !comparison.Equals("Equals", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var value = condition.Metadata.GetValueOrDefault("ComparisonValueRaw")
            ?? condition.Metadata.GetValueOrDefault("ComparisonValue");
        if (string.IsNullOrWhiteSpace(comparison)
            && string.IsNullOrWhiteSpace(value))
        {
            // Older topology fixtures may not carry CTDA comparison metadata.
            // Source-mapped conditions always carry it, so this compatibility
            // path cannot turn a known negative condition into evidence.
            return true;
        }
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }
        if (bool.TryParse(value, out var boolean))
        {
            return boolean;
        }
        return double.TryParse(
                value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var numeric)
            && numeric != 0;
    }

    private static bool IsSpeakerRunOn(
        string? runOn,
        SkyrimTopologyElement? runOnAlias)
    {
        if (string.IsNullOrWhiteSpace(runOn)
            || runOn.Equals("Subject", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return runOn.Equals("QuestAlias", StringComparison.OrdinalIgnoreCase)
            && runOnAlias is not null;
    }

    private static SkyrimTopologyElement? TryGetRunOnAlias(
        SkyrimQuestTopology topology,
        SkyrimTopologyElement condition)
    {
        var runOn = condition.Metadata.GetValueOrDefault("RunOnType");
        if (!string.Equals(
                runOn,
                "QuestAlias",
                StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(
                condition.Metadata.GetValueOrDefault("RunOnTypeIndex"),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var aliasId))
        {
            return null;
        }

        return topology.Elements.FirstOrDefault(element =>
            element.Kind == SkyrimTopologyElementKind.Alias
            && int.TryParse(
                element.Metadata.GetValueOrDefault("AliasId"),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var candidateId)
            && candidateId == aliasId);
    }

    private static SkyrimTopologyElement? TryGetRunOnAliasFromMetadata(
        IReadOnlyDictionary<string, string> metadata,
        int aliasId,
        SkyrimTopologyElement alias)
    {
        var runOn = metadata.GetValueOrDefault("RunOnType");
        if (string.IsNullOrWhiteSpace(runOn)
            || runOn.Equals("Subject", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return runOn.Equals("QuestAlias", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(
                metadata.GetValueOrDefault("RunOnTypeIndex"),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var runOnAliasId)
            && runOnAliasId == aliasId
                ? alias
                : null;
    }

    private static IReadOnlyList<SkyrimSpeakerCandidate>
        ResolveReferenceCandidates(
            IEnumerable<SkyrimSpeakerCandidate> candidates,
            IIdentityResolver? referenceResolver)
    {
        return candidates.Select(candidate =>
        {
            if (referenceResolver is null
                || !referenceResolver.TryResolve(
                    candidate.SourceIdentity,
                    out var resolved))
            {
                return candidate;
            }

            return new SkyrimSpeakerCandidate(
                candidate.SourceIdentity,
                resolved.HumanReadableLabel,
                candidate.Evidence.Contains(
                    "NWREF reference context",
                    StringComparison.Ordinal)
                    ? candidate.Evidence
                    : candidate.Evidence + "; NWREF reference context",
                candidate.SourceAliasIdentifier,
                resolved.ActorBaseIdentity?.SourceIdentity
                    ?? resolved.Identity.SourceIdentity);
        }).ToArray();
    }

    private static bool IsResolvedDisplay(string? display)
    {
        return !string.IsNullOrWhiteSpace(display)
            && !display.StartsWith("[Unresolved ", StringComparison.Ordinal);
    }

    private static bool IsResolvedCandidate(SkyrimSpeakerCandidate candidate) =>
        IsResolvedDisplay(candidate.DisplayLabel)
        && !string.Equals(
            candidate.DisplayLabel,
            candidate.SourceIdentity,
            StringComparison.OrdinalIgnoreCase);

    private static void MapInfoTopicLinks(
        Builder builder,
        SkyrimTopologyElement info)
    {
        var targets = builder.Topology.GetOutgoing(info.SourceIdentifier)
            .Where(relationship =>
                relationship.Kind == SkyrimTopologyRelationshipKind.LinksTo)
            .Select(relationship =>
                builder.Topology.FindElement(relationship.TargetIdentifier))
            .Where(element =>
                element?.Kind == SkyrimTopologyElementKind.DialogueTopic)
            .Cast<SkyrimTopologyElement>()
            .DistinctBy(
                element => element.SourceIdentifier,
                StringComparer.Ordinal)
            .ToArray();

        if (targets.Length == 0)
        {
            return;
        }

        var menuId = $"dialogue-menu:{info.SourceIdentifier}";
        builder.AddNode(
            menuId,
            SkyrimNarrativeNodeKind.DialogueMenu,
            $"Choices after {info.DisplayLabel}",
            new[] { info.SourceIdentity }
                .Concat(targets.Select(target => target.SourceIdentity)),
            metadata: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["OrderStatus"] = "Unproven",
                ["Completeness"] =
                    "Choice membership comes from explicit INFO LinkTo records; player-facing order is not proven.",
                ["BehaviorFlags"] =
                    info.Metadata.GetValueOrDefault("BehaviorFlags")
                    ?? string.Empty,
            });
        builder.AddConnection(
            ResponseId(info.SourceIdentifier),
            menuId,
            "Present choices",
            SkyrimNarrativeConnectionKind.MenuTransition);

        var menuChoices = new List<SkyrimDialogueMenuChoiceProjection>();

        for (var index = 0; index < targets.Length; index++)
        {
            var target = targets[index];
            var choiceId =
                $"player-choice:{info.SourceIdentifier}:{target.SourceIdentifier}";
            var prompt = NonEmpty(info.Metadata.GetValueOrDefault(
                "InfoPrompt"));
            var topicText = NonEmpty(target.Metadata.GetValueOrDefault(
                "TopicText"));
            builder.AddNode(
                choiceId,
                SkyrimNarrativeNodeKind.PlayerChoice,
                prompt ?? topicText ?? $"Continue to {target.DisplayLabel}",
                [info.SourceIdentity, target.SourceIdentity],
                metadata: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["InfoPrompt"] = prompt ?? string.Empty,
                    ["TargetTopicText"] = topicText ?? string.Empty,
                    ["ChoiceLabelSource"] = prompt is not null
                        ? "INFO Prompt"
                        : topicText is not null
                            ? "DIAL Topic Text"
                            : "Fallback",
                });
            builder.AddConnection(
                choiceId,
                builder.GetOrAddTopicTarget(target),
                "Continue",
                SkyrimNarrativeConnectionKind.ReturnOrLink);
            menuChoices.Add(new SkyrimDialogueMenuChoiceProjection(
                choiceId,
                index,
                prompt ?? topicText ?? $"Continue to {target.DisplayLabel}",
                prompt is not null
                    ? "INFO Prompt"
                    : topicText is not null
                        ? "DIAL Topic Text"
                        : "Fallback",
                SplitFlags(info.Metadata.GetValueOrDefault("BehaviorFlags"))));
        }

        builder.AddMenu(new SkyrimDialogueMenuProjection(
            menuId,
            ResponseId(info.SourceIdentifier),
            menuChoices,
            SkyrimDialogueMenuOrderStatus.Unproven,
            "Choice membership is explicit; source link ordinal is retained only for deterministic display."));

        if (targets.Length > 1)
        {
            builder.NoteMultipleTopicContinuations();
        }
    }

    private static void MapTopicLinksWithoutInfoSource(
        Builder builder,
        IEnumerable<SkyrimTopologyElement> topics)
    {
        foreach (var topic in topics)
        {
            var containedInfoIds = builder.Topology
                .GetOutgoing(topic.SourceIdentifier)
                .Where(relationship =>
                    relationship.Kind
                        == SkyrimTopologyRelationshipKind.Contains
                    && builder.Topology.FindElement(
                        relationship.TargetIdentifier)?.Kind
                        == SkyrimTopologyElementKind.DialogueInfo)
                .Select(relationship => relationship.TargetIdentifier)
                .ToArray();
            var infoTargetIds = containedInfoIds
                .SelectMany(infoId => builder.Topology.GetOutgoing(infoId))
                .Where(relationship =>
                    relationship.Kind
                        == SkyrimTopologyRelationshipKind.LinksTo)
                .Select(relationship => relationship.TargetIdentifier)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var relationship in builder.Topology
                .GetOutgoing(topic.SourceIdentifier)
                .Where(relationship =>
                    relationship.Kind
                        == SkyrimTopologyRelationshipKind.LinksTo
                    && !infoTargetIds.Contains(
                        relationship.TargetIdentifier)))
            {
                var target = builder.Topology.FindElement(
                    relationship.TargetIdentifier);
                if (target?.Kind != SkyrimTopologyElementKind.DialogueTopic)
                {
                    continue;
                }

                var choiceId =
                    $"player-choice:{topic.SourceIdentifier}:{target.SourceIdentifier}";
                builder.AddNode(
                    choiceId,
                    SkyrimNarrativeNodeKind.PlayerChoice,
                    target.Metadata.GetValueOrDefault("TopicText")
                        ?? $"Continue to {target.DisplayLabel}",
                    [topic.SourceIdentity, target.SourceIdentity]);
                builder.AddConnection(
                    EntryId(topic.SourceIdentifier),
                    choiceId,
                    "Topic link",
                    SkyrimNarrativeConnectionKind.Flow);
                builder.AddConnection(
                    choiceId,
                    builder.GetOrAddTopicTarget(target),
                    "Continue",
                    SkyrimNarrativeConnectionKind.ReturnOrLink);
                builder.AddDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    $"Topic link from '{topic.DisplayLabel}' has no mapped originating INFO.",
                    choiceId);
            }
        }
    }

    private static void MapSceneTransitions(Builder builder)
    {
        foreach (var scene in builder.Topology.Elements.Where(
            element => element.Kind == SkyrimTopologyElementKind.Scene))
        {
            foreach (var relationship in builder.Topology
                .GetOutgoing(scene.SourceIdentifier)
                .Where(relationship =>
                    relationship.Kind
                        == SkyrimTopologyRelationshipKind.References))
            {
                var topic = builder.Topology.FindElement(
                    relationship.TargetIdentifier);
                if (topic?.Kind != SkyrimTopologyElementKind.DialogueTopic)
                {
                    continue;
                }

                var transitionId =
                    $"scene-transition:{scene.SourceIdentifier}:{topic.SourceIdentifier}";
                builder.AddNode(
                    transitionId,
                    SkyrimNarrativeNodeKind.SceneTransition,
                    $"{scene.DisplayLabel} to {topic.DisplayLabel}",
                    [scene.SourceIdentity, topic.SourceIdentity],
                    GetConditionLabels(builder.Topology, scene));
                builder.AddConnection(
                    transitionId,
                    builder.GetOrAddTopicTarget(topic),
                    "Scene topic",
                    SkyrimNarrativeConnectionKind.Scene);
            }
        }
    }

    private static void EnsureConditionGate(
        Builder builder,
        SkyrimTopologyElement info)
    {
        var conditions = GetConditions(builder.Topology, info).ToArray();
        if (conditions.Length == 0)
        {
            return;
        }

        builder.AddNode(
            GateId(info.SourceIdentifier),
            SkyrimNarrativeNodeKind.ConditionGate,
            $"Conditions for {info.DisplayLabel}",
            new[] { info.SourceIdentity }
                .Concat(conditions.Select(condition => condition.SourceIdentity)),
            conditions.Select(condition => condition.DisplayLabel));
        builder.AddConnection(
            GateId(info.SourceIdentifier),
            ResponseId(info.SourceIdentifier),
            "Pass",
            SkyrimNarrativeConnectionKind.Gate);
    }

    private static string FlowTarget(
        Builder builder,
        string infoSourceIdentifier) =>
        ResponseId(infoSourceIdentifier);

    private static IEnumerable<SkyrimTopologyElement> GetConditions(
        SkyrimQuestTopology topology,
        SkyrimTopologyElement owner)
    {
        return topology.GetOutgoing(owner.SourceIdentifier)
            .Where(relationship =>
                relationship.Kind == SkyrimTopologyRelationshipKind.GatedBy)
            .Select(relationship =>
                topology.FindElement(relationship.TargetIdentifier))
            .Where(element =>
                element?.Kind == SkyrimTopologyElementKind.Condition)
            .Cast<SkyrimTopologyElement>();
    }

    private static IEnumerable<string> GetConditionLabels(
        SkyrimQuestTopology topology,
        SkyrimTopologyElement owner)
    {
        return GetConditions(topology, owner)
            .Select(condition => condition.DisplayLabel);
    }

    private static bool HasTopicLink(
        SkyrimQuestTopology topology,
        string sourceIdentifier)
    {
        return topology.GetOutgoing(sourceIdentifier).Any(relationship =>
            relationship.Kind == SkyrimTopologyRelationshipKind.LinksTo
            && topology.FindElement(relationship.TargetIdentifier)?.Kind
                == SkyrimTopologyElementKind.DialogueTopic);
    }

    private static int SourceOrder(SkyrimTopologyElement element) =>
        int.TryParse(
            element.Metadata.GetValueOrDefault("SourceOrder"),
            out var order)
            ? order
            : int.MaxValue;

    private static IReadOnlyList<SkyrimNarrativeResponseLine> ResponseLines(
        SkyrimTopologyElement info)
    {
        if (!int.TryParse(info.Metadata.GetValueOrDefault(
                "ResponseLineCount"), out var count)
            || count <= 0)
        {
            return [];
        }

        var result = new List<SkyrimNarrativeResponseLine>(count);
        for (var index = 0; index < count; index++)
        {
            var prefix = $"ResponseLine{index}";
            _ = int.TryParse(info.Metadata.GetValueOrDefault(
                $"{prefix}SourceOrder"), out var sourceOrder);
            _ = byte.TryParse(info.Metadata.GetValueOrDefault(
                $"{prefix}ResponseNumber"), out var responseNumber);
            _ = Enum.TryParse<SkyrimLocalizationState>(
                info.Metadata.GetValueOrDefault(
                    $"{prefix}LocalizationState"),
                out var localizationState);
            result.Add(new SkyrimNarrativeResponseLine(
                sourceOrder,
                responseNumber,
                info.Metadata.GetValueOrDefault($"{prefix}Text"),
                localizationState));
        }
        return result;
    }

    private static SkyrimDialogueSourcePattern SourcePattern(
        SkyrimTopologyElement element) =>
        element.Metadata.GetValueOrDefault("SourcePattern") switch
        {
            "Shared" => SkyrimDialogueSourcePattern.Shared,
            "SceneOwned" => SkyrimDialogueSourcePattern.SceneOwned,
            "Ordinary" => SkyrimDialogueSourcePattern.Ordinary,
            _ when element.SourceIdentity.Scope
                == SkyrimTopologySourceScope.ExternalReferenceUnresolved =>
                    SkyrimDialogueSourcePattern.ExternalOrUnresolved,
            _ => SkyrimDialogueSourcePattern.Unknown,
        };

    private static string EntryId(string topicId) => $"dialogue-entry:{topicId}";

    private static string ResponseId(string infoId) => $"npc-response:{infoId}";

    private static string GateId(string infoId) => $"condition-gate:{infoId}";

    private static IReadOnlyList<string> SplitFlags(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(',', StringSplitOptions.TrimEntries
                | StringSplitOptions.RemoveEmptyEntries);

    private static string? NonEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private readonly record struct InfoCandidateOrder(int Order, bool IsProven);

    private static IReadOnlyDictionary<string, string> SelectMetadata(
        SkyrimTopologyElement element,
        params string[] keys) => keys
        .Where(element.Metadata.ContainsKey)
        .ToDictionary(
            key => key,
            key => element.Metadata[key],
            StringComparer.Ordinal);

    private sealed class Builder
    {
        private readonly Dictionary<string, SkyrimNarrativeNode> _nodes =
            new(StringComparer.Ordinal);
        private readonly HashSet<SkyrimNarrativeConnection> _connections = [];
        private readonly List<SkyrimNarrativeProjectionDiagnostic> _diagnostics = [];
        private readonly List<SkyrimDialogueMenuProjection> _menus = [];
        private int _multipleTopicContinuationCount;

        public Builder(SkyrimQuestTopology topology)
        {
            Topology = topology;
        }

        public SkyrimQuestTopology Topology { get; }

        public bool ContainsNode(string id) => _nodes.ContainsKey(id);

        public void AddNode(
            string id,
            SkyrimNarrativeNodeKind kind,
            string label,
            IEnumerable<SkyrimTopologySourceIdentity> identities,
            IEnumerable<string>? conditions = null,
            string? speakerDisplayName = null,
            SkyrimDialogueEntryRole entryRoles =
                SkyrimDialogueEntryRole.Unknown,
            SkyrimSpeakerResolution? speakerResolution = null,
            bool endsConversationFlag = false,
            bool hasContinuation = false,
            SkyrimDialogueSourcePattern sourcePattern =
                SkyrimDialogueSourcePattern.Ordinary,
            IReadOnlyDictionary<string, string>? metadata = null,
            IEnumerable<SkyrimNarrativeResponseLine>? responseLines = null)
        {
            if (_nodes.ContainsKey(id))
            {
                return;
            }

            var identityArray = identities.ToArray();
            _nodes.Add(
                id,
                new SkyrimNarrativeNode(
                    id,
                    kind,
                    label,
                    identityArray,
                    GetSourceState(identityArray),
                    conditions,
                    speakerDisplayName,
                    entryRoles,
                    speakerResolution,
                    endsConversationFlag,
                    hasContinuation,
                    sourcePattern,
                    metadata,
                    responseLines));
        }

        public void AddConnection(
            string sourceId,
            string targetId,
            string? label,
            SkyrimNarrativeConnectionKind kind =
                SkyrimNarrativeConnectionKind.Flow)
        {
            var id = $"connection:{sourceId}->{targetId}";
            if ((_nodes.TryGetValue(sourceId, out var source)
                    && source.Kind == SkyrimNarrativeNodeKind.Unresolved)
                || (_nodes.TryGetValue(targetId, out var target)
                    && target.Kind == SkyrimNarrativeNodeKind.Unresolved))
            {
                kind = SkyrimNarrativeConnectionKind.Unresolved;
            }
            _connections.Add(
                new SkyrimNarrativeConnection(
                    id,
                    sourceId,
                    targetId,
                    label,
                    kind));
        }

        public void AddDiagnostic(
            QuestReadDiagnosticSeverity severity,
            string message,
            string? nodeId = null)
        {
            _diagnostics.Add(
                new SkyrimNarrativeProjectionDiagnostic(
                    severity,
                    message,
                    nodeId));
        }

        public void AddMenu(SkyrimDialogueMenuProjection menu)
        {
            ArgumentNullException.ThrowIfNull(menu);
            if (_menus.All(value => value.ProjectionIdentifier
                != menu.ProjectionIdentifier))
            {
                _menus.Add(menu);
            }
        }

        public void NoteMultipleTopicContinuations()
        {
            _multipleTopicContinuationCount++;
        }

        public string GetOrAddTopicTarget(SkyrimTopologyElement topic)
        {
            var entryId = EntryId(topic.SourceIdentifier);
            if (_nodes.ContainsKey(entryId))
            {
                return entryId;
            }

            var unresolvedId = $"unresolved:{topic.SourceIdentifier}";
            AddNode(
                unresolvedId,
                SkyrimNarrativeNodeKind.Unresolved,
                topic.DisplayLabel,
                [topic.SourceIdentity]);
            AddDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                $"Dialogue topic '{topic.DisplayLabel}' is referenced but was not resolved in the selected-plugin topology.",
                unresolvedId);
            return unresolvedId;
        }

        public SkyrimNarrativeProjection Build()
        {
            if (_multipleTopicContinuationCount > 0)
            {
                _diagnostics.Add(
                    new SkyrimNarrativeProjectionDiagnostic(
                        QuestReadDiagnosticSeverity.Information,
                        $"The projection contains {_multipleTopicContinuationCount} INFO record(s) with multiple explicit topic continuations. All continuations are shown as parallel choices; their source presentation order and narrative meaning are not inferred."));
            }

            var projection = new SkyrimNarrativeProjection(
                Topology.QuestSourceIdentifier,
                _nodes.Values.OrderBy(
                    node => node.ProjectionIdentifier,
                    StringComparer.Ordinal),
                _connections.OrderBy(
                    connection => connection.ProjectionIdentifier,
                    StringComparer.Ordinal),
                _diagnostics,
                Topology.Completeness.IsComplete
                    && _nodes.Values.All(node =>
                        node.SourceState == SkyrimNarrativeSourceState.Resolved),
                _menus.OrderBy(value => value.ProjectionIdentifier,
                    StringComparer.Ordinal));
            return new SkyrimNarrativeProjection(
                projection.QuestSourceIdentifier,
                projection.Nodes,
                projection.Connections,
                projection.Diagnostics,
                projection.IsComplete,
                projection.DialogueMenus,
                SkyrimNarrativeConversationContextMapper.Map(
                    projection,
                    Topology));
        }

        private static SkyrimNarrativeSourceState GetSourceState(
            IReadOnlyList<SkyrimTopologySourceIdentity> identities)
        {
            var resolved = identities.Count(identity =>
                identity.Scope
                    == SkyrimTopologySourceScope.PresentInSelectedPlugin);
            return resolved == identities.Count
                ? SkyrimNarrativeSourceState.Resolved
                : resolved == 0
                    ? SkyrimNarrativeSourceState.Unresolved
                    : SkyrimNarrativeSourceState.PartiallyResolved;
        }
    }
}
