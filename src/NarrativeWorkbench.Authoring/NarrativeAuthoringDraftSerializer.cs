using System.Text.Json;
using System.Text.Json.Serialization;

namespace NarrativeWorkbench.Authoring;

public sealed class NarrativeAuthoringDocumentSerializer
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    public byte[] Serialize(NarrativeAuthoringDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return JsonSerializer.SerializeToUtf8Bytes(ToDto(document), Options);
    }

    public NarrativeAuthoringDocument Deserialize(
        ReadOnlySpan<byte> json,
        string sourceContext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceContext);
        try
        {
            var jsonBytes = json.ToArray();
            using var parsed = JsonDocument.Parse(jsonBytes);
            if (!parsed.RootElement.TryGetProperty(
                    "formatVersion",
                    out var versionElement)
                || !versionElement.TryGetInt32(out var version))
            {
                throw new NarrativeAuthoringDraftException(
                    $"Draft '{sourceContext}' has no valid format version.");
            }

            if (version < NarrativeAuthoringFormatVersion.OldestSupported
                || version > NarrativeAuthoringFormatVersion.Current)
            {
                throw new NarrativeAuthoringDraftException(
                    $"Draft '{sourceContext}' uses unsupported format "
                    + $"version '{version}'. This application supports "
                    + $"version {NarrativeAuthoringFormatVersion.Current}.");
            }

            var dto = JsonSerializer.Deserialize<DraftDto>(jsonBytes, Options)
                ?? throw new NarrativeAuthoringDraftException(
                    $"Draft '{sourceContext}' contains no document.");
            return FromDto(dto, sourceContext);
        }
        catch (NarrativeAuthoringDraftException)
        {
            throw;
        }
        catch (JsonException exception)
        {
            throw new NarrativeAuthoringDraftException(
                $"Draft '{sourceContext}' is corrupt or truncated: "
                + exception.Message,
                exception);
        }
        catch (Exception exception) when (
            exception is ArgumentException
            or InvalidOperationException
            or KeyNotFoundException)
        {
            throw new NarrativeAuthoringDraftException(
                $"Draft '{sourceContext}' is invalid: {exception.Message}",
                exception);
        }
    }

    private static DraftDto ToDto(NarrativeAuthoringDocument document) =>
        new()
        {
            FormatVersion = document.FormatVersion,
            WorkbenchVersion = document.WorkbenchVersion,
            DocumentId = document.DocumentId,
            SourceAdapterId = document.SourceAdapterId,
            SourcePluginFilename = document.SourcePluginFilename,
            SourcePluginPath = document.SourcePluginPath,
            SourcePluginFingerprint = document.SourcePluginFingerprint is null
                ? null
                : new FingerprintDto
                {
                    FileSize = document.SourcePluginFingerprint.FileSize,
                    LastModifiedUtc =
                        document.SourcePluginFingerprint.LastModifiedUtc,
                    Sha256 = document.SourcePluginFingerprint.Sha256,
                },
            SourceQuestIdentity = document.SourceQuestIdentity,
            AuthoringQuestId = document.AuthoringQuestId.Value,
            Origin = document.Origin,
            AuthoringKey = document.AuthoringKey,
            DisplayTitle = document.DisplayTitle,
            NarrativeFlow = NarrativeFlowDraftMapper.ToDto(document.NarrativeFlow),
            PluginBenchProjectId = document.PluginBenchProjectId,
            PluginBenchManifestPath = document.PluginBenchManifestPath,
            PluginBenchBaselineRelativePath =
                document.PluginBenchBaselineRelativePath,
            CreatedUtc = document.CreatedUtc,
            ModifiedUtc = document.ModifiedUtc,
            State = document.State,
            IsDirty = document.IsDirty,
            Nodes = document.Nodes
                .OrderBy(node => node.AuthoringNodeId, StringComparer.Ordinal)
                .Select(node => new NodeDto
                {
                    AuthoringNodeId = node.AuthoringNodeId,
                    SourceProjectionId = node.SourceProjectionId,
                    Kind = node.Kind,
                    Title = node.Title,
                    Position = new PointDto
                    {
                        X = node.Position.X,
                        Y = node.Position.Y,
                    },
                    IsSourceBacked = node.IsSourceBacked,
                    ChangeState = node.ChangeState,
                    SourceLinks = node.SourceLinks
                        .OrderBy(link => link.Identity, StringComparer.Ordinal)
                        .Select(link => new SourceLinkDto
                        {
                            Identity = link.Identity,
                            SourcePlugin = link.SourcePlugin,
                        })
                        .ToList(),
                    Pins = node.Pins
                        .OrderBy(pin => pin.PinId, StringComparer.Ordinal)
                        .Select(pin => new PinDto
                        {
                            PinId = pin.PinId,
                            Label = pin.Label,
                            Direction = pin.Direction,
                            Semantic = pin.Semantic,
                        })
                        .ToList(),
                    DialogueText = node.DialogueText,
                    AuthorNote = node.AuthorNote,
                    TitleOverride = node.TitleOverride,
                    TerminalKind = node.TerminalKind,
                    Condition = ToDto(node.Condition),
                    OriginalCondition = ToDto(node.OriginalCondition),
                    IsEditableInDraft = node.IsEditableInDraft,
                    OriginalDialogueText = node.OriginalDialogueText,
                    OriginalAuthorNote = node.OriginalAuthorNote,
                    OriginalTitleOverride = node.OriginalTitleOverride,
                    IsOrphanedSourceLink = node.IsOrphanedSourceLink,
                    SpeakerAliasReference = ToDto(
                        node.SpeakerAliasReference),
                    EntryRoles = node.EntryRoles,
                    ImportedConditionGroup = ToDto(
                        node.ImportedConditionGroup),
                    SpeakerOwnership = ToDto(node.SpeakerOwnership),
                    EndsConversation = node.EndsConversation,
                    HasContinuation = node.HasContinuation,
                    SourcePattern = node.SourcePattern,
                })
                .ToList(),
            Connections = document.Connections
                .OrderBy(
                    connection => connection.AuthoringConnectionId,
                    StringComparer.Ordinal)
                .Select(connection => new ConnectionDto
                {
                    AuthoringConnectionId =
                        connection.AuthoringConnectionId,
                    SourceProjectionId = connection.SourceProjectionId,
                    SourceNodeId = connection.SourceNodeId,
                    SourcePinId = connection.SourcePinId,
                    TargetNodeId = connection.TargetNodeId,
                    TargetPinId = connection.TargetPinId,
                    Label = connection.Label,
                    IsSourceBacked = connection.IsSourceBacked,
                    ChangeState = connection.ChangeState,
                    Kind = connection.Kind,
                    SourceLinks = connection.SourceLinks
                        .OrderBy(link => link.Identity, StringComparer.Ordinal)
                        .Select(link => new SourceLinkDto
                        {
                            Identity = link.Identity,
                            SourcePlugin = link.SourcePlugin,
                        })
                        .ToList(),
                })
                .ToList(),
            ConditionGroups = document.ConditionGroups
                .OrderBy(group => group.TargetNodeId, StringComparer.Ordinal)
                .Select(group => new ConditionGroupDto
                {
                    TargetNodeId = group.TargetNodeId,
                    Operator = group.Operator,
                    OrderedConditionNodeIds =
                        group.OrderedConditionNodeIds.ToList(),
                })
                .ToList(),
            ScriptEdits = document.ScriptEdits
                .OrderBy(edit => edit.ScriptIdentity, StringComparer.Ordinal)
                .Select(edit => new ScriptEditDto
                {
                    ScriptIdentity = edit.ScriptIdentity,
                    ScriptName = edit.ScriptName,
                    SourcePath = edit.SourcePath,
                    OriginalSha256 = edit.OriginalSha256,
                    EditedText = edit.EditedText,
                    EncodingName = edit.EncodingName,
                    ModifiedUtc = edit.ModifiedUtc,
                })
                .ToList(),
            CastMembers = document.CastMembers
                .OrderBy(
                    member => member.CastMemberId.Value,
                    StringComparer.Ordinal)
                .Select(member => new CastMemberDto
                {
                    CastMemberId = member.CastMemberId.Value,
                    OwningQuestId = member.OwningQuestId.Value,
                    DisplayName = member.DisplayName,
                    ActorIdentity = ToDto(member.ActorIdentity),
                    RoleIds = member.RoleIds
                        .Select(id => id.Value)
                        .OrderBy(value => value, StringComparer.Ordinal)
                        .ToList(),
                    AuthorNote = member.AuthorNote,
                    Alignment = member.Alignment,
                })
                .ToList(),
            Roles = document.Roles
                .OrderBy(role => role.RoleId.Value, StringComparer.Ordinal)
                .Select(role => new RoleDto
                {
                    RoleId = role.RoleId.Value,
                    OwningQuestId = role.OwningQuestId.Value,
                    CastMemberId = role.CastMemberId.Value,
                    Kind = role.Kind,
                    CustomName = role.CustomName,
                    AuthorNote = role.AuthorNote,
                })
                .ToList(),
            BindingSlots = document.BindingSlots
                .OrderBy(slot => slot.AliasId.Value, StringComparer.Ordinal)
                .Select(slot => new BindingSlotDto
                {
                    AliasId = slot.AliasId.Value,
                    OwningQuestId = slot.OwningQuestId.Value,
                    AliasName = slot.AliasName,
                    TargetKind = slot.TargetKind,
                    BindingIntent = slot.BindingIntent,
                    Purposes = slot.Purposes.OrderBy(value => value).ToList(),
                    Ownership = slot.Ownership,
                    LinkedCastMemberId = slot.LinkedCastMemberId?.Value,
                    PrimaryRoleId = slot.PrimaryRoleId?.Value,
                    BoundIdentity = ToDto(slot.BoundIdentity),
                    AuthorNote = slot.AuthorNote,
                    SourceAlias = ToDto(slot.SourceAlias),
                })
                .ToList(),
            QuestIntent = new QuestIntentDto
            {
                Premise = document.QuestIntent.Premise,
                Purpose = document.QuestIntent.Purpose,
                PrimaryGoal = document.QuestIntent.PrimaryGoal,
                Synopsis = document.QuestIntent.Synopsis,
                PlayerMotivation = document.QuestIntent.PlayerMotivation,
                AuthorNotes = document.QuestIntent.AuthorNotes,
            },
            StoryBeats = document.StoryBeats.Select(value => new StoryBeatDto
            {
                StoryBeatId = value.StoryBeatId.Value,
                OwningQuestId = value.OwningQuestId.Value,
                Title = value.Title,
                Purpose = value.Purpose,
                ProgressState = value.ProgressState,
                PresentationOrder = value.PresentationOrder,
                RequiredBindingIds = Ids(value.RequiredBindingIds),
                ObjectiveIds = Ids(value.ObjectiveIds),
                JournalIntentIds = Ids(value.JournalIntentIds),
                EntryRequirementIds = Ids(value.EntryRequirementIds),
                CompletionRequirementIds = Ids(value.CompletionRequirementIds),
                OutcomeIds = Ids(value.OutcomeIds),
            }).ToList(),
            StoryBeatRelationships = document.StoryBeatRelationships.Select(value => new StoryBeatRelationshipDto
            {
                SourceId = value.SourceId.Value,
                Kind = value.Kind,
                TargetId = value.TargetId.Value,
            }).ToList(),
            ObjectiveIntents = document.ObjectiveIntents.Select(value => new ObjectiveIntentDto
            {
                ObjectiveId = value.ObjectiveId.Value,
                OwningQuestId = value.OwningQuestId.Value,
                Title = value.Title,
                Purpose = value.Purpose,
                Importance = value.Importance,
                StoryBeatIds = Ids(value.StoryBeatIds),
                RequiredBindingIds = Ids(value.RequiredBindingIds),
                CompletionRequirementIds = Ids(value.CompletionRequirementIds),
            }).ToList(),
            JournalIntents = document.JournalIntents.Select(value => new JournalIntentDto
            {
                JournalIntentId = value.JournalIntentId.Value,
                OwningQuestId = value.OwningQuestId.Value,
                Text = value.Text,
                Purpose = value.Purpose,
                StoryBeatIds = Ids(value.StoryBeatIds),
                ObjectiveIds = Ids(value.ObjectiveIds),
                OutcomeIds = Ids(value.OutcomeIds),
            }).ToList(),
            NarrativeRequirements = document.NarrativeRequirements.Select(value => new NarrativeRequirementDto
            {
                RequirementId = value.RequirementId.Value,
                OwningQuestId = value.OwningQuestId.Value,
                Title = value.Title,
                Description = value.Description,
            }).ToList(),
            BindingRequirements = document.BindingRequirements.Select(value => new BindingRequirementDto
            {
                BindingRequirementId = value.BindingRequirementId.Value,
                OwningQuestId = value.OwningQuestId.Value,
                Purpose = value.Purpose,
                CastMemberId = value.CastMemberId?.Value,
                RoleId = value.RoleId?.Value,
                AliasId = value.AliasId?.Value,
            }).ToList(),
            OutcomePlaceholders = document.OutcomePlaceholders.Select(value => new OutcomePlaceholderDto
            {
                OutcomeId = value.OutcomeId.Value,
                OwningQuestId = value.OwningQuestId.Value,
                Title = value.Title,
                Direction = value.Direction,
                Description = value.Description,
                StoryBeatIds = Ids(value.StoryBeatIds),
            }).ToList(),
            ValidationIssues = document.ValidationIssues
                .Select(issue => new ValidationIssueDto
                {
                    Severity = issue.Severity,
                    Message = issue.Message,
                    ElementId = issue.ElementId,
                    Code = issue.Code,
                    FixHint = issue.FixHint,
                    ParameterId = issue.ParameterId,
                })
                .ToList(),
            WorkspaceState = new WorkspaceStateDto
            {
                SelectedNodeId = document.WorkspaceState.SelectedNodeId,
                ViewportX = document.WorkspaceState.ViewportLocation.X,
                ViewportY = document.WorkspaceState.ViewportLocation.Y,
                ViewportZoom = document.WorkspaceState.ViewportZoom,
                IsMinimapVisible =
                    document.WorkspaceState.IsMinimapVisible,
                Mode = document.WorkspaceState.Mode,
            },
            ImportAudit = ToDto(document.ImportAudit),
        };

    private static List<string> Ids<T>(IEnumerable<T> values) where T : AuthoringEntityId =>
        values.Select(value => value.Value).OrderBy(value => value, StringComparer.Ordinal).ToList();

    private static ImportedConditionGroupDto? ToDto(
        AuthoringImportedConditionGroup? group) =>
        group is null
            ? null
            : new ImportedConditionGroupDto
            {
                Grouping = group.Grouping,
                SupportLevel = group.SupportLevel,
                IsEditable = group.IsEditable,
                EditLockReason = group.EditLockReason,
                DecodeSupport = group.DecodeSupport,
                ExplanationSupport = group.ExplanationSupport,
                AuthoringSupport = group.AuthoringSupport,
                UnsupportedReasonCode = group.UnsupportedReasonCode,
                Members = group.Members.Select(member =>
                    new ImportedConditionMemberDto
                    {
                        SourceOrder = member.SourceOrder,
                        SourceIdentity = member.SourceIdentity,
                        SupportLevel = member.SupportLevel,
                        IsOrMember = member.IsOrMember,
                        Condition = ToDto(member.Condition),
                        RawExpression = member.RawExpression,
                        Capability = ToDto(member.Capability),
                    }).ToList(),
            };

    private static ConditionCapabilityDto ToDto(
        ConditionMemberCapabilityAssessment capability) => new()
        {
            FunctionName = capability.FunctionName,
            IsFunctionRecognized = capability.IsFunctionRecognized,
            AreParametersDecoded = capability.AreParametersDecoded,
            ParameterTypes = capability.ParameterTypes.ToList(),
            IsRunOnDecoded = capability.IsRunOnDecoded,
            IsComparisonDecoded = capability.IsComparisonDecoded,
            AreIdentitiesResolved = capability.AreIdentitiesResolved,
            IsGroupingPreserved = capability.IsGroupingPreserved,
            IsEditable = capability.IsEditable,
            DecodeSupport = capability.DecodeSupport,
            ExplanationSupport = capability.ExplanationSupport,
            AuthoringSupport = capability.AuthoringSupport,
            BlockingReasons = capability.BlockingReasons.Select(reason =>
                new ConditionSupportReasonDto
                {
                    Code = reason.Code,
                    Message = reason.Message,
                }).ToList(),
        };

    private static SpeakerOwnershipDto? ToDto(
        AuthoringSpeakerOwnership? ownership) =>
        ownership is null
            ? null
            : new SpeakerOwnershipDto
            {
                Status = ownership.Status,
                Diagnostic = ownership.Diagnostic,
                Candidates = ownership.Candidates.Select(candidate =>
                    new SpeakerCandidateDto
                    {
                        SourceIdentity = candidate.SourceIdentity,
                        DisplayLabel = candidate.DisplayLabel,
                        AliasReference = ToDto(candidate.AliasReference),
                        Evidence = candidate.Evidence,
                    }).ToList(),
            };

    private static ImportAuditDto? ToDto(AuthoringImportAudit? audit) =>
        audit is null
            ? null
            : new ImportAuditDto
            {
                ImportedRelationshipCount = audit.ImportedRelationshipCount,
                ValidTypedMappings = audit.ValidTypedMappings,
                UnresolvedMappings = audit.UnresolvedMappings,
                GrammarRejections = audit.GrammarRejections,
                Diagnostics = audit.Diagnostics.Select(diagnostic =>
                    new ImportDiagnosticDto
                    {
                        Code = diagnostic.Code,
                        Message = diagnostic.Message,
                        SourceRelationshipId =
                            diagnostic.SourceRelationshipId,
                    }).ToList(),
            };

    private static ConditionDto? ToDto(ConditionInstance? condition) =>
        condition is null
            ? null
            : ToDto(new AuthoringCondition(condition));

    private static ConditionDto? ToDto(AuthoringCondition? condition) =>
        condition is null
            ? null
            : new ConditionDto
            {
                Preset = condition.Preset,
                Subject = condition.Subject,
                Reference = condition.Reference,
                Comparison = condition.Comparison,
                Value = condition.Value,
                AliasId = condition.AliasId,
                HasFailBranch = condition.HasFailBranch,
                DefinitionId = condition.Instance.DefinitionId.Value,
                RunOnTarget = condition.Instance.RunOnTarget,
                SupportLevel = condition.Instance.SupportLevel,
                ComparisonValue = condition.Instance.ComparisonValue,
                LogicGroupId = condition.Instance.LogicGroupId,
                SourceIdentity = condition.Instance.SourceIdentity,
                ChangeState = condition.Instance.ChangeState,
                AuthorNote = condition.Instance.AuthorNote,
                Parameters = condition.Instance.ParameterValues.Values
                    .OrderBy(
                        parameter => parameter.ParameterId,
                        StringComparer.Ordinal)
                    .Select(parameter => new ConditionParameterDto
                    {
                        ParameterId = parameter.ParameterId,
                        Kind = parameter.Kind,
                        Value = parameter.Value,
                        DisplayValue = parameter.DisplayValue,
                        IsResolved = parameter.IsResolved,
                        SourcePlugin = parameter.SourcePlugin,
                        ExpectedRecordType =
                            parameter.ExpectedRecordType,
                        AliasReference = ToDto(
                            parameter.AliasReference),
                    })
                    .ToList(),
                RawSource = condition.Instance.RawSource is null
                    ? null
                    : new ConditionRawSourceDto
                    {
                        FunctionName =
                            condition.Instance.RawSource.FunctionName,
                        Fields = condition.Instance.RawSource.Fields
                            .OrderBy(
                                field => field.Key,
                                StringComparer.Ordinal)
                            .ToDictionary(
                                field => field.Key,
                                field => field.Value,
                                StringComparer.Ordinal),
                    },
            };

    private static NarrativeAuthoringDocument FromDto(
        DraftDto dto,
        string sourceContext)
    {
        var documentId = Require(dto.DocumentId, "document ID", sourceContext);
        var adapterId = Require(
            dto.SourceAdapterId,
            "source adapter ID",
            sourceContext);
        var origin = dto.FormatVersion < 6
            ? AuthoringQuestOrigin.SourceBacked
            : dto.Origin;
        var authoringQuestId = string.IsNullOrWhiteSpace(dto.AuthoringQuestId)
            ? AuthoringQuestId.FromLegacyDocument(
                documentId,
                dto.SourceQuestIdentity)
            : new AuthoringQuestId(dto.AuthoringQuestId);
        var sourceQuestIdentity = string.IsNullOrWhiteSpace(
            dto.SourceQuestIdentity)
                ? null
                : dto.SourceQuestIdentity;
        var authoringKey = string.IsNullOrWhiteSpace(dto.AuthoringKey)
            ? dto.FormatVersion < 9
                && origin == AuthoringQuestOrigin.NewQuest
                    ? $"DraftQuest_{authoringQuestId.Value[..8]}"
                    : null
            : dto.AuthoringKey.Trim();
        if (origin == AuthoringQuestOrigin.SourceBacked
            && sourceQuestIdentity is null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Draft '{sourceContext}' is missing source quest identity.");
        }

        var nodes = Require(dto.Nodes, "nodes", sourceContext)
            .Select(node =>
            {
                var nodeId = Require(node.AuthoringNodeId, "node ID",
                    sourceContext);
                var position = Require(
                    node.Position,
                    "node position",
                    sourceContext);
                return new NarrativeAuthoringNode(
                    nodeId,
                    node.SourceProjectionId,
                    node.Kind,
                    Require(node.Title, "node title", sourceContext),
                    new AuthoringPoint(position.X, position.Y),
                    node.IsSourceBacked,
                    node.ChangeState,
                    Require(
                            node.SourceLinks,
                            "node source links",
                            sourceContext)
                        .Select(link => new AuthoringSourceLink(
                            Require(
                                link.Identity,
                                "source identity",
                                sourceContext),
                            Require(
                                link.SourcePlugin,
                                "source plugin",
                                sourceContext))),
                    dto.FormatVersion < 7
                        ? AuthoringPinRegistry.Default.GetPins(
                            node.Kind,
                            (dto.Connections ?? []).Any(connection =>
                                connection.TargetNodeId == nodeId),
                            (dto.Connections ?? []).Any(connection =>
                                connection.SourceNodeId == nodeId),
                            entryRoles: node.Kind
                                == AuthoringNodeKind.DialogueEntry
                                    ? DialogueEntryRole.BranchRoot
                                    : DialogueEntryRole.Unknown)
                        : Require(node.Pins, "node pins", sourceContext)
                            .Select(pin => new AuthoringPinDefinition(
                                Require(pin.PinId, "pin ID", sourceContext),
                                Require(pin.Label, "pin label", sourceContext),
                                pin.Direction,
                                pin.Semantic)),
                    node.DialogueText,
                    node.AuthorNote,
                    node.TitleOverride,
                    node.TerminalKind,
                    FromDto(
                        node.Condition,
                        authoringQuestId,
                        sourceQuestIdentity,
                        dto.FormatVersion),
                    node.IsEditableInDraft
                        || !node.IsSourceBacked,
                    node.OriginalDialogueText,
                    node.OriginalAuthorNote,
                    node.OriginalTitleOverride,
                    node.IsOrphanedSourceLink,
                    FromDto(
                        node.OriginalCondition,
                        authoringQuestId,
                        sourceQuestIdentity,
                        dto.FormatVersion),
                    FromDto(node.SpeakerAliasReference),
                    dto.FormatVersion < 7
                        && node.Kind == AuthoringNodeKind.DialogueEntry
                            ? DialogueEntryRole.BranchRoot
                            : node.EntryRoles,
                    FromDto(node.ImportedConditionGroup, sourceContext,
                        dto.FormatVersion),
                    FromDto(node.SpeakerOwnership, sourceContext),
                    node.EndsConversation,
                    node.HasContinuation,
                    node.SourcePattern);
            })
            .ToArray();
        var nodesById = nodes.ToDictionary(
            node => node.AuthoringNodeId,
            StringComparer.Ordinal);
        var connections = Require(
                dto.Connections,
                "connections",
                sourceContext)
            .Select(connection => new NarrativeAuthoringConnection(
                Require(
                    connection.AuthoringConnectionId,
                    "connection ID",
                    sourceContext),
                connection.SourceProjectionId,
                Require(
                    connection.SourceNodeId,
                    "connection source node",
                    sourceContext),
                dto.FormatVersion < 7
                    && connection.Kind == ConditionConnectionKind.Gate
                        ? "applies-to"
                        : Require(
                            connection.SourcePinId,
                            "connection source pin",
                            sourceContext),
                Require(
                    connection.TargetNodeId,
                    "connection target node",
                    sourceContext),
                dto.FormatVersion < 7
                    ? connection.Kind == ConditionConnectionKind.Gate
                        ? "conditions"
                        : nodesById.GetValueOrDefault(
                                connection.TargetNodeId ?? string.Empty)?.Kind
                            == AuthoringNodeKind.Terminal
                                ? "end-flow"
                                : Require(
                                    connection.TargetPinId,
                                    "connection target pin",
                                    sourceContext)
                    : Require(
                        connection.TargetPinId,
                        "connection target pin",
                        sourceContext),
                connection.Label,
                connection.IsSourceBacked,
                connection.ChangeState,
                Require(
                        connection.SourceLinks,
                        "connection source links",
                        sourceContext)
                    .Select(link => new AuthoringSourceLink(
                        Require(
                            link.Identity,
                            "source identity",
                            sourceContext),
                        Require(
                            link.SourcePlugin,
                            "source plugin",
                            sourceContext))),
                connection.Kind))
            .ToArray();
        var fingerprint = dto.SourcePluginFingerprint is null
            ? null
            : new AuthoringSourceFingerprint(
                dto.SourcePluginFingerprint.FileSize,
                dto.SourcePluginFingerprint.LastModifiedUtc,
                Require(
                    dto.SourcePluginFingerprint.Sha256,
                    "source SHA-256",
                    sourceContext));
        var narrativeFlow = NarrativeFlowDraftMapper.FromDto(
            dto.NarrativeFlow,
            dto.FormatVersion,
            authoringQuestId,
            nodes,
            sourceContext);
        IReadOnlyList<AuthoringValidationIssue> migrationDiagnostics = [];
        if (dto.FormatVersion == 12)
        {
            var migration = DialogueMenuDraftMigration.MigrateV12(
                authoringQuestId,
                nodes,
                connections,
                narrativeFlow);
            nodes = migration.Nodes.ToArray();
            connections = migration.Connections.ToArray();
            narrativeFlow = migration.NarrativeFlow;
            migrationDiagnostics = migration.Diagnostics;
        }
        return new NarrativeAuthoringDocument(
            documentId,
            adapterId,
            Require(
                dto.SourcePluginFilename,
                "source plugin filename",
                sourceContext),
            dto.SourcePluginPath,
            fingerprint,
            sourceQuestIdentity,
            dto.CreatedUtc,
            dto.ModifiedUtc,
            nodes,
            connections,
            Require(
                    dto.ValidationIssues,
                    "validation issues",
                    sourceContext)
                .Select(issue => new AuthoringValidationIssue(
                    issue.Severity,
                    Require(
                        issue.Message,
                        "validation message",
                        sourceContext),
                    issue.ElementId,
                    string.IsNullOrWhiteSpace(issue.Code)
                        ? "AUTHORING"
                        : issue.Code,
                    issue.FixHint,
                    issue.ParameterId))
                .Concat(migrationDiagnostics),
            dto.IsDirty,
            NarrativeAuthoringFormatVersion.Current,
            dto.WorkbenchVersion,
            dto.WorkspaceState is null
                ? null
                : new AuthoringWorkspaceState(
                    dto.WorkspaceState.SelectedNodeId,
                    new AuthoringPoint(
                        dto.WorkspaceState.ViewportX,
                        dto.WorkspaceState.ViewportY),
                    dto.WorkspaceState.ViewportZoom <= 0
                        ? 1
                        : dto.WorkspaceState.ViewportZoom,
                    dto.WorkspaceState.IsMinimapVisible,
                    dto.WorkspaceState.Mode),
            dto.PluginBenchProjectId,
            dto.PluginBenchManifestPath,
            dto.PluginBenchBaselineRelativePath,
            (dto.ConditionGroups ?? [])
                .Select(group => new ConditionGroup(
                    Require(
                        group.TargetNodeId,
                        "condition group target",
                        sourceContext),
                    group.Operator,
                    Require(
                        group.OrderedConditionNodeIds,
                        "condition group order",
                        sourceContext))),
            (dto.ScriptEdits ?? [])
                .Select(edit => new AuthoringScriptEdit(
                    Require(
                        edit.ScriptIdentity,
                        "script edit identity",
                        sourceContext),
                    Require(
                        edit.ScriptName,
                        "script edit name",
                        sourceContext),
                    Require(
                        edit.SourcePath,
                        "script edit source path",
                        sourceContext),
                    Require(
                        edit.OriginalSha256,
                        "script edit source SHA-256",
                        sourceContext),
                    edit.EditedText ?? string.Empty,
                    Require(
                        edit.EncodingName,
                        "script edit encoding",
                        sourceContext),
                    edit.ModifiedUtc)),
            authoringQuestId,
            origin,
            (dto.CastMembers ?? []).Select(member =>
                new NarrativeCastMember(
                    new NarrativeCastMemberId(Require(
                        member.CastMemberId,
                        "cast member ID",
                        sourceContext)),
                    new AuthoringQuestId(Require(
                        member.OwningQuestId,
                        "cast member owning quest ID",
                        sourceContext)),
                    Require(
                        member.DisplayName,
                        "cast member display name",
                        sourceContext),
                    FromDto(member.ActorIdentity),
                    (member.RoleIds ?? []).Select(
                        value => new NarrativeRoleId(value)),
                    member.AuthorNote,
                    member.Alignment)),
            (dto.Roles ?? []).Select(role =>
                new NarrativeRole(
                    new NarrativeRoleId(Require(
                        role.RoleId,
                        "role ID",
                        sourceContext)),
                    new AuthoringQuestId(Require(
                        role.OwningQuestId,
                        "role owning quest ID",
                        sourceContext)),
                    new NarrativeCastMemberId(Require(
                        role.CastMemberId,
                        "role cast member ID",
                        sourceContext)),
                    role.Kind,
                    role.CustomName,
                    role.AuthorNote)),
            (dto.BindingSlots ?? []).Select(slot =>
                new NarrativeBindingSlot(
                    new AuthoringAliasId(Require(
                        slot.AliasId,
                        "alias ID",
                        sourceContext)),
                    new AuthoringQuestId(Require(
                        slot.OwningQuestId,
                        "alias owning quest ID",
                        sourceContext)),
                    Require(slot.AliasName, "alias name", sourceContext),
                    slot.TargetKind,
                    slot.BindingIntent,
                    slot.Purposes ?? [],
                    slot.Ownership,
                    string.IsNullOrWhiteSpace(slot.LinkedCastMemberId)
                        ? null
                        : new NarrativeCastMemberId(
                            slot.LinkedCastMemberId),
                    string.IsNullOrWhiteSpace(slot.PrimaryRoleId)
                        ? null
                        : new NarrativeRoleId(slot.PrimaryRoleId),
                    FromDto(slot.BoundIdentity),
                    slot.AuthorNote,
                    FromDto(slot.SourceAlias) as SourceAliasReference)),
            FromDto(dto.ImportAudit, sourceContext),
            authoringKey,
            dto.DisplayTitle,
            dto.QuestIntent is null
                ? QuestIntentMetadata.Empty
                : new QuestIntentMetadata(
                    dto.QuestIntent.Premise,
                    dto.QuestIntent.Purpose,
                    dto.QuestIntent.PrimaryGoal,
                    dto.QuestIntent.Synopsis,
                    dto.QuestIntent.PlayerMotivation,
                    dto.QuestIntent.AuthorNotes),
            IntentValues(dto.StoryBeats, dto.FormatVersion, "story beats", sourceContext)
                .Select(value => new StoryBeat(
                    new StoryBeatId(Require(value.StoryBeatId, "story beat ID", sourceContext)),
                    new AuthoringQuestId(Require(value.OwningQuestId, "story beat owning quest ID", sourceContext)),
                    Require(value.Title, "story beat title", sourceContext),
                    value.Purpose,
                    value.ProgressState,
                    value.PresentationOrder,
                    IntentIds(value.RequiredBindingIds, "story beat binding requirements", sourceContext, id => new NarrativeBindingRequirementId(id)),
                    IntentIds(value.ObjectiveIds, "story beat objectives", sourceContext, id => new ObjectiveIntentId(id)),
                    IntentIds(value.JournalIntentIds, "story beat journal intents", sourceContext, id => new JournalIntentId(id)),
                    IntentIds(value.EntryRequirementIds, "story beat entry requirements", sourceContext, id => new NarrativeRequirementId(id)),
                    IntentIds(value.CompletionRequirementIds, "story beat completion requirements", sourceContext, id => new NarrativeRequirementId(id)),
                    IntentIds(value.OutcomeIds, "story beat outcomes", sourceContext, id => new OutcomePlaceholderId(id)))),
            IntentValues(dto.StoryBeatRelationships, dto.FormatVersion, "story beat relationships", sourceContext)
                .Select(value => new StoryBeatRelationship(
                    new StoryBeatId(Require(value.SourceId, "relationship source beat", sourceContext)),
                    value.Kind,
                    new StoryBeatId(Require(value.TargetId, "relationship target beat", sourceContext)))),
            IntentValues(dto.ObjectiveIntents, dto.FormatVersion, "objective intents", sourceContext)
                .Select(value => new ObjectiveIntent(
                    new ObjectiveIntentId(Require(value.ObjectiveId, "objective intent ID", sourceContext)),
                    new AuthoringQuestId(Require(value.OwningQuestId, "objective owning quest ID", sourceContext)),
                    Require(value.Title, "objective title", sourceContext), value.Purpose, value.Importance,
                    IntentIds(value.StoryBeatIds, "objective story beats", sourceContext, id => new StoryBeatId(id)),
                    IntentIds(value.RequiredBindingIds, "objective binding requirements", sourceContext, id => new NarrativeBindingRequirementId(id)),
                    IntentIds(value.CompletionRequirementIds, "objective completion requirements", sourceContext, id => new NarrativeRequirementId(id)))),
            IntentValues(dto.JournalIntents, dto.FormatVersion, "journal intents", sourceContext)
                .Select(value => new JournalIntent(
                    new JournalIntentId(Require(value.JournalIntentId, "journal intent ID", sourceContext)),
                    new AuthoringQuestId(Require(value.OwningQuestId, "journal owning quest ID", sourceContext)),
                    Require(value.Text, "journal text", sourceContext), value.Purpose,
                    IntentIds(value.StoryBeatIds, "journal story beats", sourceContext, id => new StoryBeatId(id)),
                    IntentIds(value.ObjectiveIds, "journal objectives", sourceContext, id => new ObjectiveIntentId(id)),
                    IntentIds(value.OutcomeIds, "journal outcomes", sourceContext, id => new OutcomePlaceholderId(id)))),
            IntentValues(dto.NarrativeRequirements, dto.FormatVersion, "narrative requirements", sourceContext)
                .Select(value => new NarrativeRequirement(
                    new NarrativeRequirementId(Require(value.RequirementId, "requirement ID", sourceContext)),
                    new AuthoringQuestId(Require(value.OwningQuestId, "requirement owning quest ID", sourceContext)),
                    Require(value.Title, "requirement title", sourceContext), value.Description)),
            IntentValues(dto.BindingRequirements, dto.FormatVersion, "binding requirements", sourceContext)
                .Select(value => new NarrativeBindingRequirement(
                    new NarrativeBindingRequirementId(Require(value.BindingRequirementId, "binding requirement ID", sourceContext)),
                    new AuthoringQuestId(Require(value.OwningQuestId, "binding requirement owning quest ID", sourceContext)),
                    Require(value.Purpose, "binding requirement purpose", sourceContext),
                    Optional(value.CastMemberId, id => new NarrativeCastMemberId(id)),
                    Optional(value.RoleId, id => new NarrativeRoleId(id)),
                    Optional(value.AliasId, id => new AuthoringAliasId(id)))),
            IntentValues(dto.OutcomePlaceholders, dto.FormatVersion, "outcome placeholders", sourceContext)
                .Select(value => new OutcomePlaceholder(
                    new OutcomePlaceholderId(Require(value.OutcomeId, "outcome ID", sourceContext)),
                    new AuthoringQuestId(Require(value.OwningQuestId, "outcome owning quest ID", sourceContext)),
                    Require(value.Title, "outcome title", sourceContext), value.Direction, value.Description,
                    IntentIds(value.StoryBeatIds, "outcome story beats", sourceContext, id => new StoryBeatId(id)))),
            narrativeFlow);
    }

    private static IEnumerable<T> IntentValues<T>(List<T>? values, int version, string field, string context) =>
        version < 10 ? [] : Require(values, field, context);

    private static IEnumerable<TId> IntentIds<TId>(
        List<string>? values, string field, string context, Func<string, TId> factory) =>
        Require(values, field, context).Select(value => factory(Require(value, field, context)));

    private static T? Optional<T>(string? value, Func<string, T> factory) where T : class =>
        string.IsNullOrWhiteSpace(value) ? null : factory(value);

    private static AuthoringImportedConditionGroup? FromDto(
        ImportedConditionGroupDto? group,
        string sourceContext,
        int sourceFormatVersion) =>
        group is null
            ? null
            : new AuthoringImportedConditionGroup(
                Require(group.Members, "imported condition members",
                        sourceContext)
                    .Select(member => new AuthoringConditionGroupMember(
                        member.SourceOrder,
                        Require(member.SourceIdentity,
                            "condition source identity", sourceContext),
                        member.SupportLevel,
                        member.IsOrMember,
                        FromDto(member.Condition)?.Instance,
                        Require(member.RawExpression,
                            "raw condition expression", sourceContext),
                        sourceFormatVersion >= 8
                            ? FromDto(member.Capability, sourceContext)
                            : null)),
                group.Grouping,
                group.SupportLevel,
                group.IsEditable,
                group.EditLockReason,
                sourceFormatVersion >= 8 ? group.DecodeSupport : null,
                sourceFormatVersion >= 8 ? group.ExplanationSupport : null,
                sourceFormatVersion >= 8 ? group.AuthoringSupport : null,
                sourceFormatVersion >= 8
                    ? group.UnsupportedReasonCode
                    : null);

    private static ConditionMemberCapabilityAssessment FromDto(
        ConditionCapabilityDto? capability,
        string sourceContext)
    {
        if (capability is null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Draft '{sourceContext}' is missing condition capability data.");
        }
        return new ConditionMemberCapabilityAssessment(
            Require(capability.FunctionName, "condition function name",
                sourceContext),
            capability.IsFunctionRecognized,
            capability.AreParametersDecoded,
            capability.ParameterTypes ?? [],
            capability.IsRunOnDecoded,
            capability.IsComparisonDecoded,
            capability.AreIdentitiesResolved,
            capability.IsGroupingPreserved,
            capability.IsEditable,
            capability.DecodeSupport,
            capability.ExplanationSupport,
            capability.AuthoringSupport,
            (capability.BlockingReasons ?? []).Select(reason =>
                new ConditionSupportReason(
                    reason.Code,
                    Require(reason.Message, "condition blocking reason",
                        sourceContext))));
    }

    private static AuthoringSpeakerOwnership? FromDto(
        SpeakerOwnershipDto? ownership,
        string sourceContext) =>
        ownership is null
            ? null
            : new AuthoringSpeakerOwnership(
                ownership.Status,
                Require(ownership.Candidates, "speaker candidates",
                        sourceContext)
                    .Select(candidate => new AuthoringSpeakerCandidate(
                        Require(candidate.SourceIdentity,
                            "speaker identity", sourceContext),
                        Require(candidate.DisplayLabel,
                            "speaker label", sourceContext),
                        FromDto(candidate.AliasReference),
                        candidate.Evidence)),
                ownership.Diagnostic);

    private static AuthoringImportAudit? FromDto(
        ImportAuditDto? audit,
        string sourceContext) =>
        audit is null
            ? null
            : new AuthoringImportAudit(
                audit.ImportedRelationshipCount,
                audit.ValidTypedMappings,
                audit.UnresolvedMappings,
                audit.GrammarRejections,
                (audit.Diagnostics ?? []).Select(diagnostic =>
                    new AuthoringImportDiagnostic(
                        Require(diagnostic.Code, "import diagnostic code",
                            sourceContext),
                        Require(diagnostic.Message,
                            "import diagnostic message", sourceContext),
                        diagnostic.SourceRelationshipId)));

    private static AuthoringCondition? FromDto(
        ConditionDto? condition,
        AuthoringQuestId? authoringQuestId = null,
        string? sourceQuestIdentity = null,
        int sourceFormatVersion = NarrativeAuthoringFormatVersion.Current)
    {
        if (condition is null)
        {
            return null;
        }

        var mapped = string.IsNullOrWhiteSpace(condition.DefinitionId)
            ? new AuthoringCondition(
                condition.Preset,
                condition.Subject,
                condition.Reference,
                condition.Comparison,
                condition.Value,
                condition.AliasId,
                condition.HasFailBranch)
            : new AuthoringCondition(
                new ConditionInstance(
                    new ConditionDefinitionId(condition.DefinitionId),
                    (condition.Parameters ?? [])
                        .Select(parameter =>
                            new ConditionParameterValue(
                                Require(
                                    parameter.ParameterId,
                                    "condition parameter ID",
                                    "draft condition"),
                                parameter.Kind,
                                parameter.Value,
                                parameter.DisplayValue,
                                parameter.IsResolved,
                                parameter.SourcePlugin,
                                parameter.ExpectedRecordType,
                                FromDto(parameter.AliasReference))),
                    condition.RunOnTarget,
                    condition.Comparison,
                    condition.ComparisonValue,
                    condition.LogicGroupId,
                    condition.SupportLevel,
                    condition.RawSource is null
                        ? null
                        : new ConditionRawSource(
                            Require(
                                condition.RawSource.FunctionName,
                                "raw condition function",
                                "draft condition"),
                            condition.RawSource.Fields
                                ?? new Dictionary<string, string>()),
                    condition.SourceIdentity,
                    condition.ChangeState,
                    condition.AuthorNote),
                condition.Preset,
                condition.HasFailBranch);
        if (sourceFormatVersion >= 6
            || authoringQuestId is null
            || string.IsNullOrWhiteSpace(sourceQuestIdentity))
        {
            return mapped;
        }

        var aliasParameter = mapped.Instance.ParameterValues.Values
            .FirstOrDefault(parameter =>
                parameter.Kind == ConditionParameterKind.QuestAlias
                && parameter.AliasReference is null
                && int.TryParse(
                    parameter.Value,
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out _));
        if (aliasParameter is null
            || !int.TryParse(
                aliasParameter.Value,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out var numericAliasId))
        {
            return mapped;
        }

        var replacement = new ConditionParameterValue(
                aliasParameter.ParameterId,
                aliasParameter.Kind,
                aliasParameter.Value,
                aliasParameter.DisplayValue,
                aliasParameter.IsResolved,
                aliasParameter.SourcePlugin,
                aliasParameter.ExpectedRecordType,
                new SourceAliasReference(
                    authoringQuestId,
                    sourceQuestIdentity,
                    numericAliasId,
                    aliasParameter.Value));
        var migrated = new ConditionInstance(
            mapped.Instance.DefinitionId,
            mapped.Instance.ParameterValues.Values
                .Where(value =>
                    value.ParameterId != aliasParameter.ParameterId)
                .Append(replacement),
            mapped.Instance.RunOnTarget,
            mapped.Instance.ComparisonOperator,
            mapped.Instance.ComparisonValue,
            mapped.Instance.LogicGroupId,
            mapped.Instance.SupportLevel,
            mapped.Instance.RawSource,
            mapped.Instance.SourceIdentity,
            mapped.Instance.ChangeState,
            mapped.Instance.AuthorNote);
        return new AuthoringCondition(
            migrated,
            mapped.Preset,
            mapped.HasFailBranch);
    }

    private static AliasReferenceDto? ToDto(
        AuthoringAliasReference? reference) =>
        reference switch
        {
            SourceAliasReference source => new AliasReferenceDto
            {
                Kind = "source",
                OwningQuestId = source.OwningQuestId.Value,
                SourceQuestIdentity = source.SourceQuestIdentity,
                NumericAliasId = source.NumericAliasId,
                RawValue = source.RawValue,
            },
            DraftAliasReference draft => new AliasReferenceDto
            {
                Kind = "draft",
                OwningQuestId = draft.OwningQuestId.Value,
                AuthoringAliasId = draft.AliasId.Value,
            },
            null => null,
            _ => throw new InvalidOperationException(
                $"Unsupported alias reference '{reference.GetType().Name}'."),
        };

    private static AuthoringAliasReference? FromDto(
        AliasReferenceDto? reference)
    {
        if (reference is null)
        {
            return null;
        }

        var questId = new AuthoringQuestId(Require(
            reference.OwningQuestId,
            "alias reference owning quest ID",
            "draft alias reference"));
        return reference.Kind switch
        {
            "source" => new SourceAliasReference(
                questId,
                Require(
                    reference.SourceQuestIdentity,
                    "source alias quest identity",
                    "draft alias reference"),
                reference.NumericAliasId
                    ?? throw new NarrativeAuthoringDraftException(
                        "A source alias reference is missing its numeric ID."),
                reference.RawValue),
            "draft" => new DraftAliasReference(
                questId,
                new AuthoringAliasId(Require(
                    reference.AuthoringAliasId,
                    "draft alias ID",
                    "draft alias reference"))),
            _ => throw new NarrativeAuthoringDraftException(
                $"Unknown alias reference kind '{reference.Kind}'."),
        };
    }

    private static IdentityReferenceDto? ToDto(
        NarrativeIdentityReference? identity) =>
        identity is null
            ? null
            : new IdentityReferenceDto
            {
                SourceIdentity = identity.SourceIdentity,
                DisplayLabel = identity.DisplayLabel,
                Kind = identity.Kind,
                IsResolved = identity.IsResolved,
                IsDeleted = identity.IsDeleted,
            };

    private static NarrativeIdentityReference? FromDto(
        IdentityReferenceDto? identity) =>
        identity is null
            ? null
            : new NarrativeIdentityReference(
                Require(
                    identity.SourceIdentity,
                    "bound source identity",
                    "draft identity reference"),
                Require(
                    identity.DisplayLabel,
                    "bound identity display label",
                    "draft identity reference"),
                identity.Kind,
                identity.IsResolved,
                identity.IsDeleted);

    private static T Require<T>(
        T? value,
        string fieldName,
        string sourceContext)
        where T : class =>
        value ?? throw new NarrativeAuthoringDraftException(
            $"Draft '{sourceContext}' is missing {fieldName}.");

    private static string Require(
        string? value,
        string fieldName,
        string sourceContext) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new NarrativeAuthoringDraftException(
                $"Draft '{sourceContext}' is missing {fieldName}.")
            : value;

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private sealed class DraftDto
    {
        public int FormatVersion { get; set; }
        public string? WorkbenchVersion { get; set; }
        public string? DocumentId { get; set; }
        public string? SourceAdapterId { get; set; }
        public string? SourcePluginFilename { get; set; }
        public string? SourcePluginPath { get; set; }
        public FingerprintDto? SourcePluginFingerprint { get; set; }
        public string? SourceQuestIdentity { get; set; }
        public string? AuthoringQuestId { get; set; }
        public AuthoringQuestOrigin Origin { get; set; }
        public string? AuthoringKey { get; set; }
        public string? DisplayTitle { get; set; }
        public string? PluginBenchProjectId { get; set; }
        public string? PluginBenchManifestPath { get; set; }
        public string? PluginBenchBaselineRelativePath { get; set; }
        public DateTimeOffset CreatedUtc { get; set; }
        public DateTimeOffset ModifiedUtc { get; set; }
        public AuthoringDocumentState State { get; set; }
        public bool IsDirty { get; set; }
        public List<NodeDto>? Nodes { get; set; }
        public List<ConnectionDto>? Connections { get; set; }
        public List<ValidationIssueDto>? ValidationIssues { get; set; }
        public List<ConditionGroupDto>? ConditionGroups { get; set; }
        public List<ScriptEditDto>? ScriptEdits { get; set; }
        public List<CastMemberDto>? CastMembers { get; set; }
        public List<RoleDto>? Roles { get; set; }
        public List<BindingSlotDto>? BindingSlots { get; set; }
        public QuestIntentDto? QuestIntent { get; set; }
        public List<StoryBeatDto>? StoryBeats { get; set; }
        public List<StoryBeatRelationshipDto>? StoryBeatRelationships { get; set; }
        public List<ObjectiveIntentDto>? ObjectiveIntents { get; set; }
        public List<JournalIntentDto>? JournalIntents { get; set; }
        public List<NarrativeRequirementDto>? NarrativeRequirements { get; set; }
        public List<BindingRequirementDto>? BindingRequirements { get; set; }
        public List<OutcomePlaceholderDto>? OutcomePlaceholders { get; set; }
        public WorkspaceStateDto? WorkspaceState { get; set; }
        public ImportAuditDto? ImportAudit { get; set; }
        public NarrativeFlowDraftDto? NarrativeFlow { get; set; }
    }

    private sealed class FingerprintDto
    {
        public long FileSize { get; set; }
        public DateTimeOffset LastModifiedUtc { get; set; }
        public string? Sha256 { get; set; }
    }

    private sealed class PointDto
    {
        public double X { get; set; }
        public double Y { get; set; }
    }

    private sealed class SourceLinkDto
    {
        public string? Identity { get; set; }
        public string? SourcePlugin { get; set; }
    }

    private sealed class PinDto
    {
        public string? PinId { get; set; }
        public string? Label { get; set; }
        public AuthoringPinDirection Direction { get; set; }
        public AuthoringPinSemantic Semantic { get; set; }
    }

    private sealed class NodeDto
    {
        public string? AuthoringNodeId { get; set; }
        public string? SourceProjectionId { get; set; }
        public AuthoringNodeKind Kind { get; set; }
        public string? Title { get; set; }
        public PointDto? Position { get; set; }
        public bool IsSourceBacked { get; set; }
        public AuthoringChangeState ChangeState { get; set; }
        public List<SourceLinkDto>? SourceLinks { get; set; }
        public List<PinDto>? Pins { get; set; }
        public string? DialogueText { get; set; }
        public string? AuthorNote { get; set; }
        public string? TitleOverride { get; set; }
        public AuthoringTerminalKind TerminalKind { get; set; }
        public ConditionDto? Condition { get; set; }
        public ConditionDto? OriginalCondition { get; set; }
        public bool IsEditableInDraft { get; set; }
        public string? OriginalDialogueText { get; set; }
        public string? OriginalAuthorNote { get; set; }
        public string? OriginalTitleOverride { get; set; }
        public bool IsOrphanedSourceLink { get; set; }
        public AliasReferenceDto? SpeakerAliasReference { get; set; }
        public DialogueEntryRole EntryRoles { get; set; }
        public ImportedConditionGroupDto? ImportedConditionGroup { get; set; }
        public SpeakerOwnershipDto? SpeakerOwnership { get; set; }
        public bool EndsConversation { get; set; }
        public bool HasContinuation { get; set; }
        public AuthoringSourcePatternKind SourcePattern { get; set; }
    }

    private sealed class ImportedConditionGroupDto
    {
        public List<ImportedConditionMemberDto>? Members { get; set; }
        public ConditionLogicOperator Grouping { get; set; }
        public ConditionSupportLevel SupportLevel { get; set; }
        public bool IsEditable { get; set; }
        public string? EditLockReason { get; set; }
        public ConditionCapabilitySupport DecodeSupport { get; set; }
        public ConditionCapabilitySupport ExplanationSupport { get; set; }
        public ConditionCapabilitySupport AuthoringSupport { get; set; }
        public ConditionSupportReasonCode UnsupportedReasonCode { get; set; }
    }

    private sealed class ImportedConditionMemberDto
    {
        public int SourceOrder { get; set; }
        public string? SourceIdentity { get; set; }
        public ConditionSupportLevel SupportLevel { get; set; }
        public bool IsOrMember { get; set; }
        public ConditionDto? Condition { get; set; }
        public string? RawExpression { get; set; }
        public ConditionCapabilityDto? Capability { get; set; }
    }

    private sealed class ConditionCapabilityDto
    {
        public string? FunctionName { get; set; }
        public bool IsFunctionRecognized { get; set; }
        public bool AreParametersDecoded { get; set; }
        public List<ConditionParameterKind>? ParameterTypes { get; set; }
        public bool IsRunOnDecoded { get; set; }
        public bool IsComparisonDecoded { get; set; }
        public bool AreIdentitiesResolved { get; set; }
        public bool IsGroupingPreserved { get; set; }
        public bool IsEditable { get; set; }
        public ConditionCapabilitySupport DecodeSupport { get; set; }
        public ConditionCapabilitySupport ExplanationSupport { get; set; }
        public ConditionCapabilitySupport AuthoringSupport { get; set; }
        public List<ConditionSupportReasonDto>? BlockingReasons { get; set; }
    }

    private sealed class ConditionSupportReasonDto
    {
        public ConditionSupportReasonCode Code { get; set; }
        public string? Message { get; set; }
    }

    private sealed class SpeakerOwnershipDto
    {
        public AuthoringSpeakerResolutionStatus Status { get; set; }
        public List<SpeakerCandidateDto>? Candidates { get; set; }
        public string? Diagnostic { get; set; }
    }

    private sealed class SpeakerCandidateDto
    {
        public string? SourceIdentity { get; set; }
        public string? DisplayLabel { get; set; }
        public AliasReferenceDto? AliasReference { get; set; }
        public string? Evidence { get; set; }
    }

    private sealed class ImportAuditDto
    {
        public int ImportedRelationshipCount { get; set; }
        public int ValidTypedMappings { get; set; }
        public int UnresolvedMappings { get; set; }
        public int GrammarRejections { get; set; }
        public List<ImportDiagnosticDto>? Diagnostics { get; set; }
    }

    private sealed class ImportDiagnosticDto
    {
        public string? Code { get; set; }
        public string? Message { get; set; }
        public string? SourceRelationshipId { get; set; }
    }

    private sealed class ConnectionDto
    {
        public string? AuthoringConnectionId { get; set; }
        public string? SourceProjectionId { get; set; }
        public string? SourceNodeId { get; set; }
        public string? SourcePinId { get; set; }
        public string? TargetNodeId { get; set; }
        public string? TargetPinId { get; set; }
        public string? Label { get; set; }
        public bool IsSourceBacked { get; set; }
        public AuthoringChangeState ChangeState { get; set; }
        public ConditionConnectionKind Kind { get; set; }
        public List<SourceLinkDto>? SourceLinks { get; set; }
    }

    private sealed class ValidationIssueDto
    {
        public AuthoringDiagnosticSeverity Severity { get; set; }
        public string? Message { get; set; }
        public string? ElementId { get; set; }
        public string? Code { get; set; }
        public string? FixHint { get; set; }
        public string? ParameterId { get; set; }
    }

    private sealed class ConditionDto
    {
        public AuthoringConditionPreset Preset { get; set; }
        public string? Subject { get; set; }
        public string? Reference { get; set; }
        public AuthoringComparisonOperator Comparison { get; set; }
        public string? Value { get; set; }
        public int? AliasId { get; set; }
        public bool HasFailBranch { get; set; }
        public string? DefinitionId { get; set; }
        public ConditionRunOnTargetKind RunOnTarget { get; set; }
        public ConditionSupportLevel SupportLevel { get; set; }
        public string? ComparisonValue { get; set; }
        public string? LogicGroupId { get; set; }
        public string? SourceIdentity { get; set; }
        public AuthoringChangeState ChangeState { get; set; }
        public string? AuthorNote { get; set; }
        public List<ConditionParameterDto>? Parameters { get; set; }
        public ConditionRawSourceDto? RawSource { get; set; }
    }

    private sealed class ConditionParameterDto
    {
        public string? ParameterId { get; set; }
        public ConditionParameterKind Kind { get; set; }
        public string? Value { get; set; }
        public string? DisplayValue { get; set; }
        public bool IsResolved { get; set; }
        public string? SourcePlugin { get; set; }
        public string? ExpectedRecordType { get; set; }
        public AliasReferenceDto? AliasReference { get; set; }
    }

    private sealed class AliasReferenceDto
    {
        public string? Kind { get; set; }
        public string? OwningQuestId { get; set; }
        public string? SourceQuestIdentity { get; set; }
        public int? NumericAliasId { get; set; }
        public string? RawValue { get; set; }
        public string? AuthoringAliasId { get; set; }
    }

    private sealed class IdentityReferenceDto
    {
        public string? SourceIdentity { get; set; }
        public string? DisplayLabel { get; set; }
        public NarrativeIdentityKind Kind { get; set; }
        public bool IsResolved { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class CastMemberDto
    {
        public string? CastMemberId { get; set; }
        public string? OwningQuestId { get; set; }
        public string? DisplayName { get; set; }
        public IdentityReferenceDto? ActorIdentity { get; set; }
        public List<string>? RoleIds { get; set; }
        public string? AuthorNote { get; set; }
        public NarrativeAlignment Alignment { get; set; }
    }

    private sealed class QuestIntentDto
    {
        public string? Premise { get; set; }
        public string? Purpose { get; set; }
        public string? PrimaryGoal { get; set; }
        public string? Synopsis { get; set; }
        public string? PlayerMotivation { get; set; }
        public string? AuthorNotes { get; set; }
    }

    private sealed class StoryBeatDto
    {
        public string? StoryBeatId { get; set; }
        public string? OwningQuestId { get; set; }
        public string? Title { get; set; }
        public string? Purpose { get; set; }
        public NarrativeProgressState ProgressState { get; set; }
        public int PresentationOrder { get; set; }
        public List<string>? RequiredBindingIds { get; set; }
        public List<string>? ObjectiveIds { get; set; }
        public List<string>? JournalIntentIds { get; set; }
        public List<string>? EntryRequirementIds { get; set; }
        public List<string>? CompletionRequirementIds { get; set; }
        public List<string>? OutcomeIds { get; set; }
    }

    private sealed class StoryBeatRelationshipDto
    {
        public string? SourceId { get; set; }
        public StoryBeatRelationshipKind Kind { get; set; }
        public string? TargetId { get; set; }
    }

    private sealed class ObjectiveIntentDto
    {
        public string? ObjectiveId { get; set; }
        public string? OwningQuestId { get; set; }
        public string? Title { get; set; }
        public string? Purpose { get; set; }
        public ObjectiveImportance Importance { get; set; }
        public List<string>? StoryBeatIds { get; set; }
        public List<string>? RequiredBindingIds { get; set; }
        public List<string>? CompletionRequirementIds { get; set; }
    }

    private sealed class JournalIntentDto
    {
        public string? JournalIntentId { get; set; }
        public string? OwningQuestId { get; set; }
        public string? Text { get; set; }
        public string? Purpose { get; set; }
        public List<string>? StoryBeatIds { get; set; }
        public List<string>? ObjectiveIds { get; set; }
        public List<string>? OutcomeIds { get; set; }
    }

    private sealed class NarrativeRequirementDto
    {
        public string? RequirementId { get; set; }
        public string? OwningQuestId { get; set; }
        public string? Title { get; set; }
        public string? Description { get; set; }
    }

    private sealed class BindingRequirementDto
    {
        public string? BindingRequirementId { get; set; }
        public string? OwningQuestId { get; set; }
        public string? Purpose { get; set; }
        public string? CastMemberId { get; set; }
        public string? RoleId { get; set; }
        public string? AliasId { get; set; }
    }

    private sealed class OutcomePlaceholderDto
    {
        public string? OutcomeId { get; set; }
        public string? OwningQuestId { get; set; }
        public string? Title { get; set; }
        public OutcomeDirection Direction { get; set; }
        public string? Description { get; set; }
        public List<string>? StoryBeatIds { get; set; }
    }

    private sealed class RoleDto
    {
        public string? RoleId { get; set; }
        public string? OwningQuestId { get; set; }
        public string? CastMemberId { get; set; }
        public NarrativeRoleKind Kind { get; set; }
        public string? CustomName { get; set; }
        public string? AuthorNote { get; set; }
    }

    private sealed class BindingSlotDto
    {
        public string? AliasId { get; set; }
        public string? OwningQuestId { get; set; }
        public string? AliasName { get; set; }
        public NarrativeBindingTargetKind TargetKind { get; set; }
        public NarrativeBindingIntent BindingIntent { get; set; }
        public List<NarrativeAliasPurpose>? Purposes { get; set; }
        public NarrativeBindingOwnership Ownership { get; set; }
        public string? LinkedCastMemberId { get; set; }
        public string? PrimaryRoleId { get; set; }
        public IdentityReferenceDto? BoundIdentity { get; set; }
        public string? AuthorNote { get; set; }
        public AliasReferenceDto? SourceAlias { get; set; }
    }

    private sealed class ConditionRawSourceDto
    {
        public string? FunctionName { get; set; }
        public Dictionary<string, string>? Fields { get; set; }
    }

    private sealed class ConditionGroupDto
    {
        public string? TargetNodeId { get; set; }
        public ConditionLogicOperator Operator { get; set; }
        public List<string>? OrderedConditionNodeIds { get; set; }
    }

    private sealed class ScriptEditDto
    {
        public string? ScriptIdentity { get; set; }
        public string? ScriptName { get; set; }
        public string? SourcePath { get; set; }
        public string? OriginalSha256 { get; set; }
        public string? EditedText { get; set; }
        public string? EncodingName { get; set; }
        public DateTimeOffset ModifiedUtc { get; set; }
    }

    private sealed class WorkspaceStateDto
    {
        public string? SelectedNodeId { get; set; }
        public double ViewportX { get; set; }
        public double ViewportY { get; set; }
        public double ViewportZoom { get; set; } = 1;
        public bool IsMinimapVisible { get; set; }
        public GraphInteractionMode Mode { get; set; }
    }
}
