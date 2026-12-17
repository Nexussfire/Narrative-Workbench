using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimNarrativeAuthoringDocumentFactory
{
    public const string SourceAdapterId = "bethesda.skyrim.se";

    private readonly IAuthoringPinRegistry _pinRegistry;
    private readonly IAuthoringConnectionPolicy _connectionPolicy;
    private readonly SkyrimNarrativePinPlanBuilder _pinPlanBuilder;

    public SkyrimNarrativeAuthoringDocumentFactory(
        IAuthoringPinRegistry? pinRegistry = null,
        IAuthoringConnectionPolicy? connectionPolicy = null)
    {
        _pinRegistry = pinRegistry ?? AuthoringPinRegistry.Default;
        _connectionPolicy = connectionPolicy ?? AuthoringGraphGrammar.Default;
        _pinPlanBuilder = new SkyrimNarrativePinPlanBuilder(_pinRegistry);
    }

    public NarrativeAuthoringDocument Create(
        SkyrimNarrativeProjection projection,
        string sourcePluginFilename,
        string? sourcePluginPath,
        AuthoringSourceFingerprint? sourcePluginFingerprint,
        IReadOnlyDictionary<string, AuthoringPoint> positions,
        DateTimeOffset? createdUtc = null,
        string? pluginBenchProjectId = null,
        string? pluginBenchManifestPath = null,
        string? pluginBenchBaselineRelativePath = null,
        SkyrimQuestTopology? topology = null)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePluginFilename);
        ArgumentNullException.ThrowIfNull(positions);

        var authoringQuestId = AuthoringQuestId.FromSource(
            SourceAdapterId,
            sourcePluginFilename,
            projection.QuestSourceIdentifier);
        var pinPlan = _pinPlanBuilder.Build(projection);
        var sourceMenuBindings = projection.DialogueMenus.ToDictionary(
            menu => menu.ProjectionIdentifier,
            menu =>
            {
                var conversationId = ConversationId.FromSource(
                    authoringQuestId,
                    $"menu:{menu.ProjectionIdentifier}");
                return (ConversationId: conversationId,
                    MenuId: DialogueMenuId.FromStableIdentity(
                        authoringQuestId,
                        conversationId,
                        menu.ProjectionIdentifier));
            },
            StringComparer.Ordinal);
        var aliasPlans = topology is null
            ? Array.Empty<SkyrimAliasPlan>()
            : SkyrimSourceAliasProjector.CreatePlans(
                topology,
                authoringQuestId);
        var nodes = projection.Nodes
            .Select(node =>
            {
                var nodePinPlan = pinPlan.GetNode(node.ProjectionIdentifier);
                var kind = nodePinPlan.NodeKind;
                var entryRoles = SkyrimNarrativePinPlanBuilder.MapEntryRoles(
                    node.EntryRoles);
                var position = positions.GetValueOrDefault(
                    node.ProjectionIdentifier,
                    new AuthoringPoint(0, 0));
                var conditionGroup = kind == AuthoringNodeKind.Condition
                    ? DecodeConditionGroup(
                        node,
                        topology,
                        authoringQuestId,
                        projection.QuestSourceIdentifier)
                    : null;
                var authoringCondition = conditionGroup?.Members.FirstOrDefault()
                    ?.Condition is { } value
                    ? new AuthoringCondition(AttachAliasReference(
                        value,
                        authoringQuestId,
                        projection.QuestSourceIdentifier))
                    : null;
                return new NarrativeAuthoringNode(
                    sourceMenuBindings.TryGetValue(
                        node.ProjectionIdentifier, out var menuBinding)
                        ? menuBinding.MenuId.Value
                        : node.ProjectionIdentifier,
                    node.ProjectionIdentifier,
                    kind,
                    node.DisplayLabel,
                    position,
                    true,
                    AuthoringChangeState.Unchanged,
                    node.SourceIdentities
                        .OrderBy(
                            identity => identity.Identifier,
                            StringComparer.Ordinal)
                        .Select(identity => new AuthoringSourceLink(
                            identity.Identifier,
                            identity.SourcePlugin)),
                    nodePinPlan.Pins,
                    dialogueText: kind is AuthoringNodeKind.NpcResponse
                        or AuthoringNodeKind.PlayerChoice
                            ? node.DisplayLabel
                            : null,
                    originalDialogueText:
                        kind is AuthoringNodeKind.NpcResponse
                            or AuthoringNodeKind.PlayerChoice
                                ? node.DisplayLabel
                                : null,
                    condition: authoringCondition,
                    originalCondition: authoringCondition,
                    speakerAliasReference: ResolveSpeakerAlias(
                        node,
                        topology,
                        aliasPlans),
                    entryRoles: entryRoles,
                    importedConditionGroup: conditionGroup,
                    speakerOwnership: MapSpeakerOwnership(
                        node,
                        aliasPlans),
                    endsConversation: node.EndsConversationFlag,
                    hasContinuation: node.HasContinuation,
                    sourcePattern: MapSourcePattern(node.SourcePattern));
            })
            .ToArray();
        var nodesById = nodes.ToDictionary(
            node => node.AuthoringNodeId,
            StringComparer.Ordinal);
        var nodesByProjectionId = nodes.ToDictionary(
            node => node.SourceProjectionId!,
            StringComparer.Ordinal);
        var sourceConversations = new List<AuthoringConversation>();
        var sourceMenus = new List<AuthoringDialogueMenu>();
        foreach (var projectedMenu in projection.DialogueMenus)
        {
            if (!nodesByProjectionId.ContainsKey(projectedMenu.ProjectionIdentifier)
                || !nodesByProjectionId.ContainsKey(projectedMenu.PresenterNodeIdentifier))
            {
                continue;
            }
            var binding = sourceMenuBindings[projectedMenu.ProjectionIdentifier];
            var conversationId = binding.ConversationId;
            var memberIds = new[]
                {
                    nodesByProjectionId[projectedMenu.PresenterNodeIdentifier]
                        .AuthoringNodeId,
                    binding.MenuId.Value,
                }
                .Concat(projectedMenu.Choices.Select(value =>
                    nodesByProjectionId.GetValueOrDefault(
                        value.ChoiceNodeIdentifier)?.AuthoringNodeId))
                .Where(value => value is not null)
                .Cast<string>()
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            sourceConversations.Add(new AuthoringConversation(
                conversationId,
                authoringQuestId,
                nodesByProjectionId[projectedMenu.ProjectionIdentifier]
                    .DisplayTitle,
                new DialoguePlacement(
                    DialoguePlacementKind.CustomOrUndecided),
                orderedNodeIds: memberIds,
                order: sourceConversations.Count * 10));
            sourceMenus.Add(new AuthoringDialogueMenu(
                binding.MenuId,
                authoringQuestId,
                conversationId,
                projectedMenu.Choices
                    .Where(value => nodesByProjectionId.ContainsKey(
                        value.ChoiceNodeIdentifier))
                    .Select(value => new AuthoringDialogueMenuChoice(
                        nodesByProjectionId[value.ChoiceNodeIdentifier]
                            .AuthoringNodeId)),
                projectedMenu.OrderStatus
                    == SkyrimDialogueMenuOrderStatus.Proven
                        ? DialogueMenuOrderBasis.ImportedProven
                        : DialogueMenuOrderBasis.ImportedUnproven,
                projectedMenu.CompletenessMessage));
        }
        var narrativeFlow = new NarrativeFlowState(
            conversations: sourceConversations,
            dialogueMenus: sourceMenus);
        var timestamp = (createdUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var importedConnections = new List<NarrativeAuthoringConnection>();
        var importDiagnostics = new List<AuthoringImportDiagnostic>();
        var validMappings = 0;
        var unresolvedMappings = 0;
        var grammarRejections = 0;
        var validationDocument = new NarrativeAuthoringDocument(
            $"import-audit:{projection.QuestSourceIdentifier}",
            SourceAdapterId,
            sourcePluginFilename,
            sourcePluginPath,
            sourcePluginFingerprint,
            projection.QuestSourceIdentifier,
            timestamp,
            timestamp,
            nodes,
            [],
            authoringQuestId: authoringQuestId,
            origin: AuthoringQuestOrigin.SourceBacked,
            narrativeFlow: narrativeFlow);
        foreach (var sourceConnection in projection.Connections)
        {
            var source = nodesByProjectionId[sourceConnection.SourceNodeIdentifier];
            var target = nodesByProjectionId[sourceConnection.TargetNodeIdentifier];
            var kind = MapConnectionKind(sourceConnection.Kind);
            var binding = pinPlan.GetConnection(
                sourceConnection.ProjectionIdentifier);
            if (binding.Status != SkyrimNarrativePinBindingStatus.Resolved)
            {
                unresolvedMappings++;
                importDiagnostics.Add(new AuthoringImportDiagnostic(
                    "IMPORT_SEMANTIC_PIN_MISSING",
                    binding.Diagnostic
                        ?? $"No semantic pin mapping exists for {kind} from "
                            + $"{source.Kind} to {target.Kind}.",
                    sourceConnection.ProjectionIdentifier));
                continue;
            }

            var sourceLinks = source.SourceLinks
                .Concat(target.SourceLinks)
                .DistinctBy(link => link.Identity, StringComparer.Ordinal);
            var mapped = new NarrativeAuthoringConnection(
                sourceConnection.ProjectionIdentifier,
                sourceConnection.ProjectionIdentifier,
                source.AuthoringNodeId,
                binding.SourcePinId!,
                target.AuthoringNodeId,
                binding.TargetPinId!,
                sourceConnection.DisplayLabel,
                true,
                AuthoringChangeState.Unchanged,
                sourceLinks,
                kind);
            var validation = _connectionPolicy.Validate(
                validationDocument,
                mapped.SourceNodeId,
                mapped.SourcePinId,
                mapped.TargetNodeId,
                mapped.TargetPinId,
                mapped.Kind);
            if (validation.IsValid)
            {
                validMappings++;
                validationDocument.AddConnection(mapped);
            }
            else
            {
                grammarRejections++;
                importDiagnostics.Add(new AuthoringImportDiagnostic(
                    $"IMPORT_{validation.Code}",
                    validation.Message,
                    sourceConnection.ProjectionIdentifier));
            }
            importedConnections.Add(mapped);
        }
        var importAudit = new AuthoringImportAudit(
            projection.Connections.Count,
            validMappings,
            unresolvedMappings,
            grammarRejections,
            importDiagnostics);
        return new NarrativeAuthoringDocument(
            $"skyrim:{sourcePluginFilename}:{projection.QuestSourceIdentifier}",
            SourceAdapterId,
            sourcePluginFilename,
            sourcePluginPath,
            sourcePluginFingerprint,
            projection.QuestSourceIdentifier,
            timestamp,
            timestamp,
            nodes,
            importedConnections,
            workbenchVersion:
                typeof(SkyrimNarrativeAuthoringDocumentFactory)
                    .Assembly.GetName().Version?.ToString(),
            pluginBenchProjectId: pluginBenchProjectId,
            pluginBenchManifestPath: pluginBenchManifestPath,
            pluginBenchBaselineRelativePath:
                pluginBenchBaselineRelativePath,
            authoringQuestId: authoringQuestId,
            origin: AuthoringQuestOrigin.SourceBacked,
            bindingSlots: aliasPlans.Select(plan => plan.BindingSlot),
            importAudit: importAudit,
            narrativeFlow: narrativeFlow);
    }

    private static ConditionInstance AttachAliasReference(
        ConditionInstance condition,
        AuthoringQuestId authoringQuestId,
        string sourceQuestIdentity)
    {
        var parameter = condition.ParameterValues.Values.FirstOrDefault(value =>
            value.Kind == ConditionParameterKind.QuestAlias
            && value.AliasReference is null
            && int.TryParse(
                value.Value,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out _));
        if (parameter is null
            || !int.TryParse(
                parameter.Value,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out var aliasId))
        {
            return condition;
        }

        var replacement = new ConditionParameterValue(
            parameter.ParameterId,
            parameter.Kind,
            parameter.Value,
            parameter.DisplayValue,
            parameter.IsResolved,
            parameter.SourcePlugin,
            parameter.ExpectedRecordType,
            new SourceAliasReference(
                authoringQuestId,
                sourceQuestIdentity,
                aliasId,
                parameter.Value));
        return new ConditionInstance(
            condition.DefinitionId,
            condition.ParameterValues.Values
                .Where(value => value.ParameterId != parameter.ParameterId)
                .Append(replacement),
            condition.RunOnTarget,
            condition.ComparisonOperator,
            condition.ComparisonValue,
            condition.LogicGroupId,
            condition.SupportLevel,
            condition.RawSource,
            condition.SourceIdentity,
            condition.ChangeState,
            condition.AuthorNote);
    }

    private static AuthoringAliasReference? ResolveSpeakerAlias(
        SkyrimNarrativeNode node,
        SkyrimQuestTopology? topology,
        IReadOnlyList<SkyrimAliasPlan> aliasPlans)
    {
        if (topology is null
            || node.Kind != SkyrimNarrativeNodeKind.NpcResponse)
        {
            return null;
        }

        var aliasIds = node.SourceIdentities
            .SelectMany(identity =>
                topology.GetOutgoing(identity.Identifier))
            .Where(relationship =>
                relationship.Kind
                    == SkyrimTopologyRelationshipKind.UsesAlias)
            .Select(relationship => relationship.TargetIdentifier)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (aliasIds.Length != 1)
        {
            return null;
        }

        return aliasPlans
            .Select(plan => plan.SourceProjection)
            .FirstOrDefault(source =>
                source?.SourceIdentifier == aliasIds[0])
            ?.Reference;
    }

    private static AuthoringImportedConditionGroup? DecodeConditionGroup(
        SkyrimNarrativeNode node,
        SkyrimQuestTopology? topology,
        AuthoringQuestId authoringQuestId,
        string sourceQuestIdentity)
    {
        if (topology is null)
        {
            return null;
        }

        var elements = node.SourceIdentities
            .Select(identity => topology.FindElement(identity.Identifier))
            .Where(candidate =>
                candidate?.Kind == SkyrimTopologyElementKind.Condition)
            .Cast<SkyrimTopologyElement>()
            .OrderBy(element => int.TryParse(
                    element.Metadata.GetValueOrDefault("SourceOrder"),
                    out var sourceOrder)
                ? sourceOrder
                : int.MaxValue)
            .ToArray();
        if (elements.Length == 0)
        {
            return null;
        }

        var decoder = new SkyrimConditionDecoder();
        var members = elements.Select((element, index) =>
        {
            var decoded = decoder.Decode(element);
            var condition = decoded.Instance is null
                ? null
                : AttachAliasReference(
                    decoded.Instance,
                    authoringQuestId,
                    sourceQuestIdentity);
            return new AuthoringConditionGroupMember(
                int.TryParse(
                    element.Metadata.GetValueOrDefault("SourceOrder"),
                    out var order)
                    ? order
                    : index,
                element.SourceIdentifier,
                decoded.Outcome,
                element.Metadata.GetValueOrDefault("IsOrCondition")
                    == bool.TrueString,
                condition,
                element.Metadata.GetValueOrDefault("EngineExpression")
                    ?? element.DisplayLabel,
                decoded.Capability);
        }).ToArray();
        var hasOr = members.Any(member => member.IsOrMember);
        var hasAnd = members.Any(member => !member.IsOrMember);
        var ambiguousGrouping = hasOr && hasAnd;
        var support = members.Any(member => member.SupportLevel
                == ConditionSupportLevel.InvalidSourceData)
            ? ConditionSupportLevel.InvalidSourceData
            : members.Any(member => member.SupportLevel
                == ConditionSupportLevel.Unsupported)
                ? ConditionSupportLevel.Unsupported
                : members.Any(member => member.SupportLevel
                        == ConditionSupportLevel.PartiallyRecognized)
                    || ambiguousGrouping
                    ? ConditionSupportLevel.PartiallyRecognized
                    : ConditionSupportLevel.FullyRecognized;
        var editable = !ambiguousGrouping
            && members.All(member => member.Capability.IsEditable);
        var decodeSupport = LowestCapability(
            members.Select(member => member.Capability.DecodeSupport));
        var explanationSupport = LowestCapability(
            members.Select(member => member.Capability.ExplanationSupport));
        var authoringSupport = editable
            ? ConditionCapabilitySupport.Full
            : ConditionCapabilitySupport.None;
        var primaryReason = ambiguousGrouping
            ? ConditionSupportReasonCode.BooleanGrouping
            : members.Select(member =>
                    member.Capability.PrimaryBlockingReasonCode)
                .FirstOrDefault(code => code != ConditionSupportReasonCode.None);
        var lockReason = editable
            ? null
            : ambiguousGrouping
                ? "The ordered source flags are preserved, but the current "
                    + "All Of / Any Of editor cannot reproduce mixed boolean boundaries."
                : members.SelectMany(member =>
                        member.Capability.BlockingReasons)
                    .Select(reason => $"{reason.Code}: {reason.Message}")
                    .Distinct(StringComparer.Ordinal)
                    .DefaultIfEmpty(
                        "The imported condition group is not authorable.")
                    .Aggregate((left, right) => left + "; " + right);
        return new AuthoringImportedConditionGroup(
            members,
            hasOr && !hasAnd
                ? ConditionLogicOperator.AnyOf
                : ConditionLogicOperator.AllOf,
            support,
            editable,
            lockReason,
            decodeSupport,
            explanationSupport,
            authoringSupport,
            primaryReason);
    }

    private static ConditionCapabilitySupport LowestCapability(
        IEnumerable<ConditionCapabilitySupport> values) =>
        values.OrderByDescending(value => value).First();

    private static AuthoringSourcePatternKind MapSourcePattern(
        SkyrimDialogueSourcePattern pattern) =>
        pattern switch
        {
            SkyrimDialogueSourcePattern.Ordinary =>
                AuthoringSourcePatternKind.Ordinary,
            SkyrimDialogueSourcePattern.Shared =>
                AuthoringSourcePatternKind.Shared,
            SkyrimDialogueSourcePattern.ExternalOrUnresolved =>
                AuthoringSourcePatternKind.ExternalOrUnresolved,
            SkyrimDialogueSourcePattern.SceneOwned =>
                AuthoringSourcePatternKind.SceneOwned,
            _ => AuthoringSourcePatternKind.Unknown,
        };

    private static ConditionConnectionKind MapConnectionKind(
        SkyrimNarrativeConnectionKind kind) =>
        kind switch
        {
            SkyrimNarrativeConnectionKind.Flow =>
                ConditionConnectionKind.Flow,
            SkyrimNarrativeConnectionKind.EntryCandidate =>
                ConditionConnectionKind.Flow,
            SkyrimNarrativeConnectionKind.Gate =>
                ConditionConnectionKind.Gate,
            SkyrimNarrativeConnectionKind.ReturnOrLink =>
                ConditionConnectionKind.ReturnOrLink,
            SkyrimNarrativeConnectionKind.MenuReturn =>
                ConditionConnectionKind.MenuReturn,
            SkyrimNarrativeConnectionKind.MenuTransition =>
                ConditionConnectionKind.MenuTransition,
            SkyrimNarrativeConnectionKind.Scene =>
                ConditionConnectionKind.Scene,
            SkyrimNarrativeConnectionKind.Unresolved =>
                ConditionConnectionKind.Unresolved,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    private static AuthoringSpeakerOwnership? MapSpeakerOwnership(
        SkyrimNarrativeNode node,
        IReadOnlyList<SkyrimAliasPlan> aliasPlans)
    {
        if (node.SpeakerResolution is not { } resolution)
        {
            return null;
        }

        var candidates = resolution.Candidates.Select(candidate =>
        {
            var aliasReference = candidate.SourceAliasIdentifier is null
                ? null
                : aliasPlans
                    .Select(plan => plan.SourceProjection)
                    .FirstOrDefault(source => source?.SourceIdentifier
                        == candidate.SourceAliasIdentifier)
                    ?.Reference;
            return new AuthoringSpeakerCandidate(
                candidate.SourceIdentity,
                candidate.DisplayLabel,
                aliasReference,
                candidate.Evidence);
        });
        var status = resolution.Status
            == SkyrimSpeakerResolutionStatus.Pending
            ? AuthoringSpeakerResolutionStatus.Unresolved
            : (AuthoringSpeakerResolutionStatus)(int)resolution.Status;
        return new AuthoringSpeakerOwnership(
            status,
            candidates,
            resolution.Diagnostic);
    }
}
