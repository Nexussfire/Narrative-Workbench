using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;
using System.Globalization;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimQuestTopologyMapper
{
    private const string SelectedPluginScope =
        "Records originating in the explicitly selected plugin; linked master records are identified but not traversed.";

    public static SkyrimQuestTopology Map(
        ISkyrimModGetter sourceMod,
        IQuestGetter sourceQuest,
        string sourcePlugin,
        IIdentityResolver? identityResolver = null,
        SkyrimPluginDialogueAudit? dialogueAudit = null)
    {
        ArgumentNullException.ThrowIfNull(sourceMod);
        ArgumentNullException.ThrowIfNull(sourceQuest);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePlugin);

        var builder = new Builder(
            sourceQuest.FormKey.ToString(),
            sourcePlugin,
            SkyrimCanonicalIdentityResolver.Wrap(identityResolver));
        var questDisplayLabel = Label(
            sourceQuest.EditorID,
            "Quest",
            sourceQuest.FormKey);
        var questId = builder.AddRecord(
            sourceQuest.FormKey,
            SkyrimTopologyElementKind.Quest,
            questDisplayLabel,
            isSelectedPluginRecord: true);

        var aliasesById = MapAliases(
            builder,
            sourceQuest,
            questId,
            questDisplayLabel);
        MapStages(builder, sourceQuest, questId, aliasesById);
        MapObjectives(builder, sourceQuest, questId, aliasesById);
        var questAdapter = sourceQuest.VirtualMachineAdapter;
        MapVirtualMachineAdapter(
            builder,
            questId,
            questAdapter,
            questAdapter is null
                ? null
                : questAdapter.Fragments
                .Select(
                    fragment =>
                        $"{fragment.ScriptName}.{fragment.FragmentName}")
                .Concat(
                    questAdapter.Aliases.SelectMany(
                        alias => alias.Scripts.Select(
                            script => $"Alias script {script.Name}"))));

        var branches = sourceMod.DialogBranches
            .Where(branch => branch.Quest.FormKey == sourceQuest.FormKey)
            .ToArray();
        var branchKeys = branches.Select(branch => branch.FormKey).ToHashSet();
        var topics = sourceMod.DialogTopics
            .Where(topic =>
                topic.Quest.FormKey == sourceQuest.FormKey
                || SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                    topic.Branch.FormKeyNullable,
                    out var branchKey)
                    && branchKeys.Contains(branchKey))
            .ToArray();

        MapDialogue(
            builder,
            questId,
            branches,
            topics,
            aliasesById,
            dialogueAudit);
        MapDialogueViews(
            builder,
            questId,
            sourceMod.DialogViews
                .Where(view => view.Quest.FormKey == sourceQuest.FormKey));
        MapScenes(
            builder,
            questId,
            sourceMod.Scenes.Where(
                scene => scene.Quest.FormKey == sourceQuest.FormKey),
            aliasesById,
            dialogueAudit);

        return builder.Build();
    }

    internal static SkyrimTopologyElement MapConditionEvidence(
        IConditionGetter condition,
        int sourceOrder,
        string ownerIdentity,
        string sourcePlugin,
        IIdentityResolver identityResolver)
    {
        var builder = new Builder(
            ownerIdentity,
            sourcePlugin,
            SkyrimCanonicalIdentityResolver.Wrap(identityResolver));
        var conditionId = $"{ownerIdentity}/condition/{sourceOrder}";
        var presentation = MapCondition(builder, condition, conditionId);
        var metadata = new Dictionary<string, string>(
            presentation.Metadata,
            StringComparer.Ordinal)
        {
            ["SourceOrder"] = sourceOrder.ToString(
                CultureInfo.InvariantCulture),
        };
        return new SkyrimTopologyElement(
            new SkyrimTopologySourceIdentity(
                conditionId,
                sourcePlugin,
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            SkyrimTopologyElementKind.Condition,
            presentation.DisplayLabel,
            metadata);
    }

    private static void MapStages(
        Builder builder,
        IQuestGetter quest,
        string questId,
        IReadOnlyDictionary<int, string> aliasesById)
    {
        for (var index = 0; index < quest.Stages.Count; index++)
        {
            var stage = quest.Stages[index];
            var stageId = SkyrimQuestProgressMapper.StageIdentity(
                questId,
                stage.Index,
                index);
            builder.AddSynthetic(
                stageId,
                SkyrimTopologyElementKind.Stage,
                $"Stage {stage.Index}",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["StageNumber"] = stage.Index.ToString(
                        CultureInfo.InvariantCulture),
                    ["StageFlags"] = stage.Flags == 0
                        ? "None"
                        : stage.Flags.ToString(),
                    ["LogEntryCount"] = stage.LogEntries.Count.ToString(
                        CultureInfo.InvariantCulture),
                });
            builder.AddRelationship(
                questId,
                SkyrimTopologyRelationshipKind.Owns,
                stageId);

            for (var logIndex = 0;
                 logIndex < stage.LogEntries.Count;
                 logIndex++)
            {
                var entry = stage.LogEntries[logIndex];
                var entryId = $"{stageId}/log-entry/{logIndex}";
                var localized = SkyrimLocalizationMapper.Map(entry.Entry);
                var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["SourceOrder"] = logIndex.ToString(CultureInfo.InvariantCulture),
                    ["LocalizationState"] = localized.State.ToString(),
                    ["LogEntryFlags"] = entry.Flags is null || entry.Flags == 0
                        ? "None"
                        : entry.Flags.ToString()!,
                };
                if (!string.IsNullOrWhiteSpace(localized.Text))
                {
                    metadata["LogText"] = localized.Text.Trim();
                }
                else if (localized.State == SkyrimLocalizationState.Unresolved)
                {
                    builder.AddDiagnostic(
                        QuestReadDiagnosticSeverity.Warning,
                        $"Stage {stage.Index} log entry {logIndex + 1} has unresolved localized text.",
                        entryId);
                }

                var fragmentFields = new List<string>();
                if (entry.SCHR is not null) fragmentFields.Add("SCHR");
                if (entry.SCTX is not null) fragmentFields.Add("SCTX");
                if (entry.QNAM is not null) fragmentFields.Add("QNAM");
                metadata["HasScriptOrFragment"] = (fragmentFields.Count > 0).ToString();
                if (fragmentFields.Count > 0)
                {
                    metadata["FragmentFields"] = string.Join(", ", fragmentFields);
                }

                builder.AddSynthetic(
                    entryId,
                    SkyrimTopologyElementKind.StageLogEntry,
                    string.IsNullOrWhiteSpace(localized.Text)
                        ? $"Stage {stage.Index} journal entry {logIndex + 1}"
                        : localized.Text.Trim(),
                    metadata);
                builder.AddRelationship(
                    stageId,
                    SkyrimTopologyRelationshipKind.Contains,
                    entryId);
                MapConditions(builder, entryId, entry.Conditions, aliasesById);

                if (SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                        entry.NextQuest.FormKeyNullable,
                        out var nextQuest))
                {
                    var nextQuestId = builder.AddReferencedRecord(
                        nextQuest,
                        SkyrimTopologyElementKind.Quest,
                        "Next quest");
                    builder.AddRelationship(
                        entryId,
                        SkyrimTopologyRelationshipKind.References,
                        nextQuestId);
                }

                if (fragmentFields.Count > 0)
                {
                    AddScriptOrFragment(
                        builder,
                        entryId,
                        "Quest stage fragment present",
                        0);
                }
            }
        }
    }

    private static void MapObjectives(
        Builder builder,
        IQuestGetter quest,
        string questId,
        IReadOnlyDictionary<int, string> aliasesById)
    {
        for (var objectiveOrder = 0;
             objectiveOrder < quest.Objectives.Count;
             objectiveOrder++)
        {
            var objective = quest.Objectives[objectiveOrder];
            var objectiveId = SkyrimQuestProgressMapper.ObjectiveIdentity(
                questId,
                objective.Index,
                objectiveOrder);
            var localized = SkyrimLocalizationMapper.Map(objective.DisplayText);
            var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ObjectiveIndex"] = objective.Index.ToString(CultureInfo.InvariantCulture),
                ["SourceOrder"] = objectiveOrder.ToString(CultureInfo.InvariantCulture),
                ["OrWithPrevious"] = (objective.Flags?.HasFlag(
                    QuestObjective.Flag.OrWithPrevious) == true).ToString(),
                ["LocalizationState"] = localized.State.ToString(),
                ["TargetCount"] = objective.Targets.Count.ToString(CultureInfo.InvariantCulture),
            };
            if (!string.IsNullOrWhiteSpace(localized.Text))
            {
                metadata["DisplayText"] = localized.Text.Trim();
            }
            else if (localized.State == SkyrimLocalizationState.Unresolved)
            {
                builder.AddDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    $"Objective {objective.Index} has unresolved localized display text.",
                    objectiveId);
            }

            builder.AddSynthetic(
                objectiveId,
                SkyrimTopologyElementKind.QuestObjective,
                string.IsNullOrWhiteSpace(localized.Text)
                    ? $"Objective {objective.Index}"
                    : $"Objective {objective.Index}: {localized.Text.Trim()}",
                metadata);
            builder.AddRelationship(
                questId,
                SkyrimTopologyRelationshipKind.Owns,
                objectiveId);

            for (var targetOrder = 0;
                 targetOrder < objective.Targets.Count;
                 targetOrder++)
            {
                var target = objective.Targets[targetOrder];
                var targetId = $"{objectiveId}/target/{targetOrder}";
                var targetMetadata = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["SourceOrder"] = targetOrder.ToString(CultureInfo.InvariantCulture),
                    ["AliasId"] = target.AliasID.ToString(CultureInfo.InvariantCulture),
                    ["TargetFlags"] = target.Flags == 0 ? "None" : target.Flags.ToString(),
                    ["AliasResolutionState"] = aliasesById.ContainsKey(target.AliasID)
                        ? "Resolved"
                        : "Unresolved",
                };
                builder.AddSynthetic(
                    targetId,
                    SkyrimTopologyElementKind.ObjectiveTarget,
                    aliasesById.TryGetValue(target.AliasID, out var aliasElementId)
                        ? $"Objective target: Alias {target.AliasID}"
                        : $"Objective target: unresolved Alias {target.AliasID}",
                    targetMetadata);
                builder.AddRelationship(
                    objectiveId,
                    SkyrimTopologyRelationshipKind.Contains,
                    targetId);
                if (aliasElementId is not null)
                {
                    builder.AddRelationship(
                        targetId,
                        SkyrimTopologyRelationshipKind.UsesAlias,
                        aliasElementId);
                }
                else
                {
                    builder.AddDiagnostic(
                        QuestReadDiagnosticSeverity.Warning,
                        $"Objective {objective.Index} target {targetOrder + 1} references missing quest alias {target.AliasID}.",
                        targetId);
                }
                MapConditions(builder, targetId, target.Conditions, aliasesById);
            }
        }
    }

    private static IReadOnlyDictionary<int, string> MapAliases(
        Builder builder,
        IQuestGetter quest,
        string questId,
        string questDisplayLabel)
    {
        var aliases = new Dictionary<int, string>();
        foreach (var alias in quest.Aliases)
        {
            var aliasId = $"{questId}/alias/{alias.ID}";
            var aliasDisplayLabel = string.IsNullOrWhiteSpace(alias.Name)
                ? $"Alias {alias.ID}"
                : $"Alias {alias.ID}: {alias.Name}";
            var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["AliasId"] = alias.ID.ToString(CultureInfo.InvariantCulture),
                ["AliasRoleType"] = alias.Type.ToString(),
                ["OwningQuest"] = questDisplayLabel,
                ["OwningQuestIdentity"] = questId,
            };
            if (!string.IsNullOrWhiteSpace(alias.Name))
            {
                metadata["AliasName"] = alias.Name;
            }

            AddAliasReferenceMetadata(
                builder,
                metadata,
                "FixedReference",
                alias.UniqueActor.FormKeyNullable);
            AddAliasReferenceMetadata(
                builder,
                metadata,
                "ForcedReference",
                alias.ForcedReference.FormKeyNullable);
            builder.AddSynthetic(
                aliasId,
                SkyrimTopologyElementKind.Alias,
                aliasDisplayLabel,
                metadata);
            builder.AddRelationship(
                questId,
                SkyrimTopologyRelationshipKind.Owns,
                aliasId);
            aliases[checked((int)alias.ID)] = aliasId;

            MapConditions(builder, aliasId, alias.Conditions);
        }

        return aliases;
    }

    private static void AddAliasReferenceMetadata(
        Builder builder,
        IDictionary<string, string> metadata,
        string prefix,
        FormKey? formKey)
    {
        if (!SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                formKey,
                out var key))
        {
            return;
        }

        var raw = key.ToString();
        metadata[$"{prefix}Identity"] = raw;
        var resolution = builder.ResolveIdentity(raw);
        AddResolutionMetadata(metadata, prefix, resolution);
        if (resolution.Identity is { } resolved)
        {
            metadata[$"{prefix}Display"] = resolved.HumanReadableLabel;
            metadata[$"{prefix}Technical"] = resolved.TechnicalLabel;
        }
        else
        {
            metadata[$"{prefix}Display"] = $"[Unresolved {raw}]";
        }
    }

    private static void MapDialogue(
        Builder builder,
        string questId,
        IEnumerable<IDialogBranchGetter> branches,
        IEnumerable<IDialogTopicGetter> topics,
        IReadOnlyDictionary<int, string> aliasesById,
        SkyrimPluginDialogueAudit? dialogueAudit)
    {
        foreach (var branch in branches)
        {
            var branchMetadata = new Dictionary<string, string>(
                StringComparer.Ordinal);
            if (branch.Category is { } branchCategory)
            {
                branchMetadata["BranchCategory"] = branchCategory.ToString();
            }
            if (branch.Flags is { } branchFlags)
            {
                branchMetadata["BranchFlags"] = branchFlags.ToString();
            }
            var branchId = builder.AddRecord(
                branch.FormKey,
                SkyrimTopologyElementKind.DialogueBranch,
                Label(branch.EditorID, "Dialogue branch", branch.FormKey),
                isSelectedPluginRecord: true,
                metadata: branchMetadata);
            builder.AddRelationship(
                questId,
                SkyrimTopologyRelationshipKind.Contains,
                branchId);

            if (SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                    branch.StartingTopic.FormKeyNullable,
                    out var startingTopic))
            {
                var topicId = builder.AddReferencedRecord(
                    startingTopic,
                    SkyrimTopologyElementKind.DialogueTopic,
                    "Starting dialogue topic");
                builder.AddRelationship(
                    branchId,
                    SkyrimTopologyRelationshipKind.LinksTo,
                    topicId);
            }
        }

        foreach (var topic in topics)
        {
            var topicMetadata = new Dictionary<string, string>(
                StringComparer.Ordinal)
            {
                ["TopicEditorId"] = topic.EditorID ?? string.Empty,
                ["TopicCategory"] = topic.Category.ToString(),
                ["TopicSubtype"] = topic.Subtype.ToString(),
                ["TopicFlags"] = topic.TopicFlags.ToString(),
                ["TopicPriority"] = topic.Priority.ToString(
                    CultureInfo.InvariantCulture),
                ["SourcePattern"] = topic.Subtype
                    == DialogTopic.SubtypeEnum.SharedInfo
                        ? "Shared"
                        : topic.Category == DialogTopic.CategoryEnum.Scene
                            ? "SceneOwned"
                            : "Ordinary",
            };
            var topicText = SkyrimLocalizationMapper.Map(topic.Name);
            if (topicText.State == SkyrimLocalizationState.Resolved
                && !string.IsNullOrWhiteSpace(topicText.Text))
            {
                topicMetadata["TopicText"] = topicText.Text.Trim();
            }

            var topicId = builder.AddRecord(
                topic.FormKey,
                SkyrimTopologyElementKind.DialogueTopic,
                Label(topic.EditorID, "Dialogue topic", topic.FormKey),
                isSelectedPluginRecord: true,
                metadata: topicMetadata);
            builder.AddRelationship(
                questId,
                SkyrimTopologyRelationshipKind.Contains,
                topicId);

            if (SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                    topic.Branch.FormKeyNullable,
                    out var branchKey))
            {
                var branchId = builder.AddReferencedRecord(
                    branchKey,
                    SkyrimTopologyElementKind.DialogueBranch,
                    "Dialogue branch");
                builder.AddRelationship(
                    branchId,
                    SkyrimTopologyRelationshipKind.Contains,
                    topicId);
            }

            for (var infoIndex = 0;
                 infoIndex < topic.Responses.Count;
                 infoIndex++)
            {
                MapInfo(
                    builder,
                    topicId,
                    topic.Responses[infoIndex],
                    infoIndex,
                    aliasesById,
                    topic.Subtype == DialogTopic.SubtypeEnum.SharedInfo,
                    dialogueAudit is not null
                    && dialogueAudit.TryGetInfo(
                        topic.Responses[infoIndex].FormKey.ToString(),
                        out var interpretation)
                        ? interpretation
                        : null);
            }
        }
    }

    private static void MapDialogueViews(
        Builder builder,
        string questId,
        IEnumerable<IDialogViewGetter> views)
    {
        foreach (var view in views)
        {
            var metadata = new Dictionary<string, string>(
                StringComparer.Ordinal)
            {
                ["SourceRecord"] = "DLVW",
                ["BranchCount"] = view.Branches.Count.ToString(
                    CultureInfo.InvariantCulture),
                ["TopicReferenceCount"] = view.TNAMs.Count.ToString(
                    CultureInfo.InvariantCulture),
            };
            if (view.ENAM is { } viewType)
            {
                metadata["ViewTypeRaw"] = Convert.ToHexString(
                    viewType.ToArray());
            }
            if (view.DNAM is { } showAllText)
            {
                metadata["ShowAllTextRaw"] = Convert.ToHexString(
                    showAllText.ToArray());
            }

            var viewId = builder.AddRecord(
                view.FormKey,
                SkyrimTopologyElementKind.DialogueView,
                Label(view.EditorID, "Dialogue view", view.FormKey),
                isSelectedPluginRecord: true,
                metadata: metadata);
            builder.AddRelationship(
                questId,
                SkyrimTopologyRelationshipKind.Contains,
                viewId);

            foreach (var branch in view.Branches)
            {
                var branchId = builder.AddReferencedRecord(
                    branch.FormKey,
                    SkyrimTopologyElementKind.DialogueBranch,
                    "Dialogue view branch");
                builder.AddRelationship(
                    viewId,
                    SkyrimTopologyRelationshipKind.Contains,
                    branchId);
            }
        }
    }

    private static void MapInfo(
        Builder builder,
        string topicId,
        IDialogResponsesGetter info,
        int sourceOrder,
        IReadOnlyDictionary<int, string> aliasesById,
        bool isShared,
        SkyrimInfoInterpretation? interpretation)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["SourceOrder"] = sourceOrder.ToString(
                CultureInfo.InvariantCulture),
            ["SourcePattern"] = isShared ? "Shared" : "Ordinary",
        };
        if (interpretation is not null)
        {
            metadata["Ownership"] = string.Join(
                ", ",
                interpretation.Ownership);
            metadata["GraphInclusion"] =
                interpretation.GraphInclusion.ToString();
            metadata["GraphInclusionReason"] =
                interpretation.GraphInclusionReason;
            metadata["PredecessorStatus"] =
                interpretation.PredecessorStatus.ToString();
            metadata["SpeakerEvidence"] =
                interpretation.SpeakerEvidence.ToString();
            metadata["SpeakerStatus"] =
                interpretation.SpeakerStatus.ToString();
            metadata["ConditionGroupState"] =
                interpretation.ConditionGroupState;
            metadata["ConditionStatus"] =
                interpretation.ConditionStatus.ToString();
            metadata["LocalizationStatus"] =
                interpretation.LocalizationStatus.ToString();
            metadata["CompletenessStatus"] =
                interpretation.CompletenessStatus.ToString();
            metadata["ResponseLineCount"] =
                interpretation.ResponseLines.Count.ToString(
                    CultureInfo.InvariantCulture);
            metadata["OutgoingTopicCount"] =
                interpretation.OutgoingTopicIdentities.Count.ToString(
                    CultureInfo.InvariantCulture);
            metadata["OutgoingTopicOrder"] =
                "Unordered continuation set";
            metadata["TerminalStatus"] = interpretation.TerminalStatus;
            metadata["TopicText"] = interpretation.TopicText ?? string.Empty;
            metadata["TopicTextLocalization"] =
                interpretation.TopicTextLocalizationState.ToString();
            metadata["InfoPrompt"] = interpretation.Prompt ?? string.Empty;
            metadata["PromptLocalization"] =
                interpretation.PromptLocalizationState.ToString();
            metadata["BehaviorFlags"] =
                interpretation.BehaviorFlagsDisplay;
            metadata["ResetHours"] = interpretation.ResetHours?.ToString(
                    CultureInfo.InvariantCulture)
                ?? string.Empty;
            metadata["FavorLevel"] = interpretation.FavorLevel ?? string.Empty;
            metadata["MajorFlags"] = interpretation.MajorFlags;
            metadata["IsDeleted"] = interpretation.IsDeleted.ToString();
            metadata["AudioOutputOverrideIdentity"] =
                interpretation.AudioOutputOverride?.RawIdentity ?? string.Empty;
            metadata["AudioOutputOverrideDisplay"] =
                interpretation.AudioOutputOverride?.DisplayLabel ?? string.Empty;
            metadata["HasRawData"] = interpretation.HasRawData.ToString();
            metadata["UninterpretedDataCount"] =
                interpretation.UninterpretedDataCount.ToString(
                    CultureInfo.InvariantCulture);
            metadata["VmadSummary"] = interpretation.VmadEvidence.Summary;
            metadata["OwnershipCompleteness"] =
                interpretation.Completeness.Ownership.ToString();
            metadata["OrderingCompleteness"] =
                interpretation.Completeness.Ordering.ToString();
            metadata["PromptCompleteness"] =
                interpretation.Completeness.Prompt.ToString();
            metadata["ResponseCompleteness"] =
                interpretation.Completeness.Responses.ToString();
            metadata["ReferenceCompleteness"] =
                interpretation.Completeness.ReferencedIdentities.ToString();
            metadata["VmadCompleteness"] =
                interpretation.Completeness.Vmad.ToString();
        }
        AddIdentityMetadata(
            builder,
            metadata,
            "Speaker",
            info.Speaker.FormKeyNullable);
        if (info.Flags?.Flags.HasFlag(DialogResponses.Flag.Goodbye) == true)
        {
            metadata["Goodbye"] = bool.TrueString;
        }

        metadata["ResponseLineCount"] = info.Responses.Count.ToString(
            CultureInfo.InvariantCulture);
        var responseText = new List<string>();
        for (var responseIndex = 0;
             responseIndex < info.Responses.Count;
             responseIndex++)
        {
            var response = info.Responses[responseIndex];
            var localized = SkyrimLocalizationMapper.Map(response.Text);
            var prefix = $"ResponseLine{responseIndex}";
            metadata[$"{prefix}SourceOrder"] = responseIndex.ToString(
                CultureInfo.InvariantCulture);
            metadata[$"{prefix}ResponseNumber"] = response.ResponseNumber
                .ToString(CultureInfo.InvariantCulture);
            metadata[$"{prefix}LocalizationState"] = localized.State.ToString();
            if (!string.IsNullOrWhiteSpace(localized.Text))
            {
                var text = localized.Text.Trim();
                metadata[$"{prefix}Text"] = text;
                if (localized.State == SkyrimLocalizationState.Resolved)
                {
                    responseText.Add(text);
                }
            }
        }
        if (responseText.Count > 0)
        {
            metadata["ResponseText"] = string.Join(
                Environment.NewLine,
                responseText);
        }
        if (SkyrimPreviousDialogReference.TryGetRecorded(
                info.PreviousDialog.FormKeyNullable,
                out var previousIdentity))
        {
            metadata["PreviousDialogIdentity"] = previousIdentity.ToString();
        }

        var infoId = builder.AddRecord(
            info.FormKey,
            SkyrimTopologyElementKind.DialogueInfo,
            Label(info.EditorID, "INFO", info.FormKey),
            isSelectedPluginRecord: true,
            metadata: metadata);
        builder.AddRelationship(
            topicId,
            SkyrimTopologyRelationshipKind.Contains,
            infoId);

        if (SkyrimPreviousDialogReference.TryGetRecorded(
                info.PreviousDialog.FormKeyNullable,
                out var previousInfo))
        {
            var previousId = builder.AddReferencedRecord(
                previousInfo,
                SkyrimTopologyElementKind.DialogueInfo,
                "Previous INFO");
            builder.AddRelationship(
                previousId,
                SkyrimTopologyRelationshipKind.LinksTo,
                infoId);
        }

        foreach (var linkedTopic in info.LinkTo)
        {
            var linkedTopicId = builder.AddReferencedRecord(
                linkedTopic.FormKey,
                SkyrimTopologyElementKind.DialogueTopic,
                "Linked dialogue topic");
            builder.AddRelationship(
                infoId,
                SkyrimTopologyRelationshipKind.LinksTo,
                linkedTopicId);
            builder.AddRelationship(
                topicId,
                SkyrimTopologyRelationshipKind.LinksTo,
                linkedTopicId);
        }

        if (SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                info.WalkAwayTopic.FormKeyNullable,
                out var walkAwayTopic))
        {
            var walkAwayId = builder.AddReferencedRecord(
                walkAwayTopic,
                SkyrimTopologyElementKind.DialogueTopic,
                "Walk-away dialogue topic");
            builder.AddRelationship(
                infoId,
                SkyrimTopologyRelationshipKind.References,
                walkAwayId);
        }

        if (SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                info.ResponseData.FormKeyNullable,
                out var sharedInfo))
        {
            var sharedInfoId = builder.AddReferencedRecord(
                sharedInfo,
                SkyrimTopologyElementKind.DialogueInfo,
                "Shared response INFO");
            builder.AddRelationship(
                infoId,
                SkyrimTopologyRelationshipKind.References,
                sharedInfoId);
        }

        MapConditions(builder, infoId, info.Conditions, aliasesById);
        MapVirtualMachineAdapter(
            builder,
            infoId,
            info.VirtualMachineAdapter,
            info.VirtualMachineAdapter?.ScriptFragments is { } fragments
                ? FragmentNames(fragments)
                : null);
    }

    private static void AddIdentityMetadata(
        Builder builder,
        IDictionary<string, string> metadata,
        string prefix,
        FormKey? formKey)
    {
        if (!SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                formKey,
                out var key))
        {
            return;
        }

        var raw = key.ToString();
        metadata[$"{prefix}Identity"] = raw;
        var resolution = builder.ResolveIdentity(raw);
        AddResolutionMetadata(metadata, prefix, resolution);
        if (resolution.Identity is { } resolved)
        {
            metadata[$"{prefix}Display"] = resolved.HumanReadableLabel;
            metadata[$"{prefix}Technical"] = resolved.TechnicalLabel;
        }
        else
        {
            metadata[$"{prefix}Display"] = $"[Unresolved {raw}]";
        }
    }

    private static void MapScenes(
        Builder builder,
        string questId,
        IEnumerable<ISceneGetter> scenes,
        IReadOnlyDictionary<int, string> aliasesById,
        SkyrimPluginDialogueAudit? dialogueAudit)
    {
        foreach (var scene in scenes)
        {
            SkyrimSceneInterpretation? interpretation = null;
            dialogueAudit?.TryGetScene(
                scene.FormKey.ToString(),
                out interpretation);
            var sceneMetadata = new Dictionary<string, string>(
                StringComparer.Ordinal)
            {
                ["ContainerBehavior"] =
                    "Read-only relationship container; not authored by Workbench",
                ["CreationKitGuidance"] =
                    SkyrimSceneInterpretation.CreationKitGuidance,
            };
            if (interpretation is not null)
            {
                sceneMetadata["Flags"] = interpretation.Flags;
                sceneMetadata["PhaseCount"] =
                    interpretation.Phases.Count.ToString(
                        CultureInfo.InvariantCulture);
                sceneMetadata["ActionCount"] =
                    interpretation.Actions.Count.ToString(
                        CultureInfo.InvariantCulture);
                sceneMetadata["ActorAliasIds"] =
                    string.Join(", ", interpretation.ActorAliasIds);
                sceneMetadata["StartConditionCount"] =
                    interpretation.StartConditionCount.ToString(
                        CultureInfo.InvariantCulture);
                sceneMetadata["SpatialSetupState"] =
                    interpretation.SpatialSetupState.ToString();
                sceneMetadata["CompletenessStatus"] =
                    interpretation.CompletenessStatus.ToString();
                sceneMetadata["StageRelationshipEvidence"] =
                    interpretation.StageRelationshipEvidence.Count == 0
                        ? "None observed"
                        : string.Join(", ",
                            interpretation.StageRelationshipEvidence);
            }
            var sceneId = builder.AddRecord(
                scene.FormKey,
                SkyrimTopologyElementKind.Scene,
                Label(scene.EditorID, "Scene", scene.FormKey),
                isSelectedPluginRecord: true,
                metadata: sceneMetadata);
            builder.AddRelationship(
                questId,
                SkyrimTopologyRelationshipKind.Contains,
                sceneId);

            foreach (var actor in scene.Actors)
            {
                AddAliasUse(builder, sceneId, checked((int)actor.ID), aliasesById);
            }

            foreach (var action in scene.Actions)
            {
                if (action.ActorID is { } actorId)
                {
                    AddAliasUse(builder, sceneId, actorId, aliasesById);
                }

                if (action.HeadtrackActorID is { } headtrackActorId)
                {
                    AddAliasUse(
                        builder,
                        sceneId,
                        headtrackActorId,
                        aliasesById);
                }

                if (SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                        action.Topic.FormKeyNullable,
                        out var topicKey))
                {
                    var topicId = builder.AddReferencedRecord(
                        topicKey,
                        SkyrimTopologyElementKind.DialogueTopic,
                        "Scene dialogue topic");
                    builder.AddRelationship(
                        sceneId,
                        SkyrimTopologyRelationshipKind.References,
                        topicId);
                }
            }

            MapConditions(builder, sceneId, scene.Conditions);
            MapVirtualMachineAdapter(
                builder,
                sceneId,
                scene.VirtualMachineAdapter,
                scene.VirtualMachineAdapter?.ScriptFragments is { } fragments
                    ? FragmentNames(fragments)
                        .Concat(fragments.PhaseFragments.Select(
                            fragment =>
                                $"{fragment.ScriptName}.{fragment.FragmentName}"))
                    : null);
        }
    }

    private static void AddAliasUse(
        Builder builder,
        string ownerId,
        int aliasId,
        IReadOnlyDictionary<int, string> aliasesById)
    {
        if (aliasesById.TryGetValue(aliasId, out var targetId))
        {
            builder.AddRelationship(
                ownerId,
                SkyrimTopologyRelationshipKind.UsesAlias,
                targetId);
        }
    }

    private static void MapConditions(
        Builder builder,
        string ownerId,
        IReadOnlyList<IConditionGetter> conditions,
        IReadOnlyDictionary<int, string>? aliasesById = null)
    {
        for (var index = 0; index < conditions.Count; index++)
        {
            var condition = conditions[index];
            var conditionId = $"{ownerId}/condition/{index}";
            var presentation = MapCondition(
                builder,
                condition,
                conditionId);
            var metadata = new Dictionary<string, string>(
                presentation.Metadata,
                StringComparer.Ordinal)
            {
                ["SourceOrder"] = index.ToString(
                    CultureInfo.InvariantCulture),
            };
            builder.AddSynthetic(
                conditionId,
                SkyrimTopologyElementKind.Condition,
                $"Condition {index + 1}: {presentation.DisplayLabel}",
                metadata);
            builder.AddRelationship(
                ownerId,
                SkyrimTopologyRelationshipKind.GatedBy,
                conditionId);
            if (metadata.GetValueOrDefault("Function")
                    == "GetIsAliasRef"
                && int.TryParse(
                    metadata.GetValueOrDefault("Parameter1Raw"),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var aliasId)
                && aliasesById?.TryGetValue(aliasId, out var aliasTarget)
                    == true)
            {
                builder.AddRelationship(
                    ownerId,
                    SkyrimTopologyRelationshipKind.UsesAlias,
                    aliasTarget);
            }
        }
    }

    private static ConditionPresentation MapCondition(
        Builder builder,
        IConditionGetter condition,
        string conditionId)
    {
        var function = condition.Data.Function.ToString();
        var structural = SkyrimConditionStructuralCatalog.Default.FindByData(
            condition.Data);
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Function"] = function,
            ["FunctionRecognition"] = structural is null
                ? "Unknown"
                : "TypedMutagen",
            ["ConditionStructureEvidence"] = structural is null
                ? "Unavailable"
                : SkyrimConditionStructuralCatalog.EvidenceSource,
            ["ConditionDataKind"] = structural?.DataKind ?? "Unknown",
            ["ComparisonOperator"] = condition.CompareOperator.ToString(),
            ["ConditionFlags"] = condition.Flags.ToString(),
            ["IsOrCondition"] = condition.Flags
                .HasFlag(Condition.Flag.OR)
                .ToString(),
            ["RunOnType"] = condition.Data.RunOnType.ToString(),
            ["RunOnTypeIndex"] = condition.Data.RunOnTypeIndex.ToString(
                CultureInfo.InvariantCulture),
        };
        if (structural is not null)
        {
            foreach (var parameter in structural.Parameters)
            {
                var prefix = $"Parameter{parameter.Slot}Structure";
                metadata[$"{prefix}Storage"] =
                    parameter.StorageKind.ToString();
                metadata[$"{prefix}ValueKind"] =
                    parameter.ValueKind ?? "Unused";
            }
        }
        if (SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                condition.Data.Reference.FormKeyNullable,
                out var runOnReference))
        {
            var rawRunOnReference = runOnReference.ToString();
            metadata["RunOnReference"] = rawRunOnReference;
            var resolution = builder.ResolveIdentity(rawRunOnReference);
            AddResolutionMetadata(metadata, "RunOnReference", resolution);
            if (resolution.Identity is { } resolvedRunOnReference)
            {
                metadata["RunOnReferenceDisplay"] =
                    resolvedRunOnReference.HumanReadableLabel;
                metadata["RunOnReferenceTechnical"] =
                    resolvedRunOnReference.TechnicalLabel;
            }
        }
        else
        {
            metadata["RunOnReferenceResolutionState"] =
                IdentityResolutionState.Absent.ToString();
        }

        var parameters = new List<string>();
        if (condition.Data is IConditionParametersGetter conditionParameters)
        {
            AddConditionParameter(
                builder,
                parameters,
                metadata,
                "Parameter1",
                () => conditionParameters.Parameter1,
                () => conditionParameters.StringParameter1,
                conditionId);
            AddConditionParameter(
                builder,
                parameters,
                metadata,
                "Parameter2",
                () => conditionParameters.Parameter2,
                () => conditionParameters.StringParameter2,
                conditionId);
        }

        string comparisonValue;
        if (condition is IConditionFloatGetter floatCondition)
        {
            comparisonValue = floatCondition.ComparisonValue.ToString(
                "G9",
                CultureInfo.InvariantCulture);
            metadata["ComparisonValueRaw"] = comparisonValue;
        }
        else if (condition is IConditionGlobalGetter globalCondition
            && SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                globalCondition.ComparisonValue.FormKeyNullable,
                out var globalKey))
        {
            var rawGlobal = globalKey.ToString();
            metadata["ComparisonValueIdentity"] = rawGlobal;
            metadata["ComparisonValueRaw"] = rawGlobal;
            var resolution = builder.ResolveIdentity(rawGlobal);
            AddResolutionMetadata(
                metadata,
                "ComparisonValue",
                resolution);
            if (resolution.Identity is { } resolvedGlobal)
            {
                comparisonValue = resolvedGlobal.HumanReadableLabel;
                metadata["ComparisonValueTechnical"] =
                    resolvedGlobal.TechnicalLabel;
            }
            else
            {
                comparisonValue = $"[Unresolved {rawGlobal}]";
            }
        }
        else
        {
            comparisonValue = "Unknown";
        }
        metadata["ComparisonValue"] = comparisonValue;
        var comparisonOperator = Operator(condition.CompareOperator);
        metadata["ComparisonOperatorSymbol"] = comparisonOperator;
        var expression = SkyrimConditionDisplayFormatter.Format(
            function,
            parameters,
            comparisonOperator,
            comparisonValue);
        metadata["EngineExpression"] = expression;
        return new ConditionPresentation(
            expression,
            metadata);
    }

    private static void AddParameter(
        Builder builder,
        ICollection<string> labels,
        IDictionary<string, string> metadata,
        string name,
        object? value)
    {
        if (value is null)
        {
            return;
        }

        if (TryGetReferenceParameter(
                value,
                out var formKey,
                out var index))
        {
            if (formKey is { } resolvedFormKey)
            {
                AddReferenceParameter(
                    builder,
                    labels,
                    metadata,
                    name,
                    resolvedFormKey);
            }
            else if (index is { } referenceIndex)
            {
                var rawIndex = referenceIndex.ToString(
                    CultureInfo.InvariantCulture);
                metadata[$"{name}Raw"] = $"Index:{rawIndex}";
                metadata[$"{name}Index"] = rawIndex;
                metadata[$"{name}ResolutionState"] = "Unresolved";
                var unresolved =
                    $"[Unresolved reference index {rawIndex}]";
                metadata[$"{name}Display"] = unresolved;
                labels.Add(unresolved);
            }
            else
            {
                metadata[$"{name}DecodeState"] = "Unavailable";
                metadata[$"{name}DecodeDiagnostic"] =
                    "Reference parameter did not contain a form link or index.";
                const string unresolved = "[Unresolved reference]";
                metadata[$"{name}Display"] = unresolved;
                labels.Add(unresolved);
            }
            return;
        }

        if (TryFormatScalarParameter(value, out var rawValue))
        {
            metadata[$"{name}Raw"] = rawValue;
            metadata[$"{name}Display"] = rawValue;
            labels.Add(rawValue);
            return;
        }

        metadata[$"{name}DecodeState"] = "Unavailable";
        metadata[$"{name}DecodeDiagnostic"] =
            "Condition parameter representation is not a supported scalar or reference.";
        const string unavailable = "[Parameter unavailable]";
        metadata[$"{name}Display"] = unavailable;
        labels.Add(unavailable);
    }

    private static void AddReferenceParameter(
        Builder builder,
        ICollection<string> labels,
        IDictionary<string, string> metadata,
        string name,
        FormKey formKey)
    {
        var raw = formKey.ToString();
        metadata[$"{name}Identity"] = raw;
        metadata[$"{name}Raw"] = raw;
        var resolution = builder.ResolveIdentity(raw);
        AddResolutionMetadata(metadata, name, resolution);
        if (resolution.Identity is { } resolved)
        {
            metadata[$"{name}Technical"] = resolved.TechnicalLabel;
            metadata[$"{name}Display"] = resolved.HumanReadableLabel;
            labels.Add(resolved.HumanReadableLabel);
        }
        else
        {
            var unresolved = $"[Unresolved {raw}]";
            metadata[$"{name}Display"] = unresolved;
            labels.Add(unresolved);
        }
    }

    private static bool TryGetReferenceParameter(
        object value,
        out FormKey? formKey,
        out uint? index)
    {
        formKey = null;
        index = null;

        if (TryGetFormLinkOrIndex(value, out formKey, out index))
        {
            return true;
        }

        if (TryGetGenericFormLink(value, out formKey))
        {
            return true;
        }

        if (value is IFormLinkGetter getterLink)
        {
            formKey = GetFormKey(getterLink.FormKeyNullable);
            return true;
        }

        if (value is IFormLinkNullableGetter<IMajorRecordGetter> getterNullable)
        {
            formKey = GetFormKey(getterNullable.FormKeyNullable);
            return true;
        }

        if (value is IFormLink<IMajorRecordGetter> mutableLink)
        {
            formKey = GetFormKey(mutableLink.FormKeyNullable);
            return true;
        }

        if (value is IFormLinkNullable<IMajorRecordGetter> mutableNullable)
        {
            formKey = GetFormKey(mutableNullable.FormKeyNullable);
            return true;
        }

        if (value is FormKey directFormKey)
        {
            formKey = GetFormKey(directFormKey);
            return true;
        }

        if (value is IFormLinkContainerGetter links)
        {
            foreach (var link in links.EnumerateFormLinks())
            {
                if (GetFormKey(link.FormKeyNullable) is { } linkedFormKey)
                {
                    formKey = linkedFormKey;
                    break;
                }
            }
            return true;
        }

        return false;
    }

    private static bool TryGetFormLinkOrIndex(
        object value,
        out FormKey? formKey,
        out uint? index)
    {
        formKey = null;
        index = null;
        foreach (var interfaceType in value.GetType().GetInterfaces())
        {
            if (!interfaceType.IsGenericType)
            {
                continue;
            }
            var genericDefinition = interfaceType.GetGenericTypeDefinition();
            if (genericDefinition != typeof(IFormLinkOrIndexGetter<>)
                && genericDefinition != typeof(IFormLinkOrIndex<>))
            {
                continue;
            }

            var link = interfaceType.GetProperty("Link")?.GetValue(value);
            formKey = GetFormKey(link);
            var indexValue = interfaceType.GetProperty("Index")?.GetValue(value);
            index = indexValue switch
            {
                uint numericIndex => numericIndex,
                _ => null,
            };
            return true;
        }

        return false;
    }

    private static bool TryGetGenericFormLink(
        object value,
        out FormKey? formKey)
    {
        formKey = null;
        foreach (var interfaceType in value.GetType().GetInterfaces())
        {
            if (!interfaceType.IsGenericType)
            {
                continue;
            }
            var genericDefinition = interfaceType.GetGenericTypeDefinition();
            if (genericDefinition != typeof(IFormLinkGetter<>)
                && genericDefinition != typeof(IFormLinkNullableGetter<>)
                && genericDefinition != typeof(IFormLink<>)
                && genericDefinition != typeof(IFormLinkNullable<>))
            {
                continue;
            }

            formKey = GetFormKey(value);
            return true;
        }

        return false;
    }

    private static FormKey? GetFormKey(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is FormKey directFormKey)
        {
            return GetFormKey(directFormKey);
        }

        if (value is IFormLinkGetter getter)
        {
            return GetFormKey(getter.FormKeyNullable);
        }

        var nullableProperty = value.GetType().GetProperty("FormKeyNullable");
        if (nullableProperty?.GetValue(value) is FormKey nullableFormKey)
        {
            return GetFormKey(nullableFormKey);
        }

        var formKeyProperty = value.GetType().GetProperty("FormKey");
        if (formKeyProperty?.GetValue(value) is FormKey formKey)
        {
            var isNullProperty = value.GetType().GetProperty("IsNull");
            if (isNullProperty?.GetValue(value) is true)
            {
                return null;
            }
            return GetFormKey(formKey);
        }

        return null;
    }

    private static FormKey? GetFormKey(FormKey? candidate) =>
        SkyrimFormKeyNormalization.TryGetNonNullFormKey(
            candidate,
            out var formKey)
            ? formKey
            : null;

    private static bool TryFormatScalarParameter(
        object value,
        out string raw)
    {
        if (value is string text)
        {
            raw = text;
            return !string.IsNullOrWhiteSpace(raw);
        }

        if (value is bool
            or byte
            or sbyte
            or short
            or ushort
            or int
            or uint
            or long
            or ulong
            or float
            or double
            or decimal
            or char
            or Enum)
        {
            raw = ((IFormattable)value).ToString(
                null,
                CultureInfo.InvariantCulture);
            return !string.IsNullOrWhiteSpace(raw);
        }

        raw = string.Empty;
        return false;
    }

    private static void AddConditionParameter(
        Builder builder,
        ICollection<string> labels,
        IDictionary<string, string> metadata,
        string name,
        Func<object?> accessor,
        Func<object?> stringAccessor,
        string conditionId)
    {
        if (SkyrimConditionParameterAccess.TryRead(
                accessor,
                out var value,
                out var diagnostic)
            && value is not null)
        {
            AddParameter(builder, labels, metadata, name, value);
            return;
        }

        if (SkyrimConditionParameterAccess.TryRead(
                stringAccessor,
                out var stringValue,
                out var stringDiagnostic)
            && stringValue is string text
            && !string.IsNullOrWhiteSpace(text))
        {
            AddParameter(builder, labels, metadata, name, text);
            return;
        }

        if (diagnostic is null && stringDiagnostic is null)
        {
            return;
        }

        var parameterDiagnostic = diagnostic
            ?? stringDiagnostic
            ?? "Condition parameter could not be read.";
        metadata[$"{name}DecodeState"] = "Unavailable";
        metadata[$"{name}DecodeDiagnostic"] = parameterDiagnostic;
        labels.Add($"[{name} unavailable]");
        builder.AddDiagnostic(
            QuestReadDiagnosticSeverity.Warning,
            $"{name} could not be decoded for condition '{conditionId}': "
                + parameterDiagnostic,
            conditionId);
    }

    private static void AddResolutionMetadata(
        IDictionary<string, string> metadata,
        string prefix,
        IdentityResolutionResult resolution)
    {
        metadata[$"{prefix}ResolutionState"] = resolution.State.ToString();
        if (resolution.Identity is { } identity)
        {
            metadata[$"{prefix}RecordType"] = identity.Identity.RecordType;
        }
        if (!string.IsNullOrWhiteSpace(resolution.SourcePluginName))
        {
            metadata[$"{prefix}SourcePlugin"] =
                resolution.SourcePluginName;
        }
        if (!string.IsNullOrWhiteSpace(resolution.CachePath))
        {
            metadata[$"{prefix}CachePath"] = resolution.CachePath;
        }
        if (resolution.CacheStatus is { } status)
        {
            metadata[$"{prefix}CacheStatus"] = status.ToString();
        }
        if (!string.IsNullOrWhiteSpace(resolution.Diagnostic))
        {
            metadata[$"{prefix}ResolutionDiagnostic"] =
                resolution.Diagnostic;
        }
    }

    private static string Operator(CompareOperator comparisonOperator) =>
        comparisonOperator switch
        {
            CompareOperator.EqualTo => "==",
            CompareOperator.NotEqualTo => "!=",
            CompareOperator.GreaterThan => ">",
            CompareOperator.GreaterThanOrEqualTo => ">=",
            CompareOperator.LessThan => "<",
            CompareOperator.LessThanOrEqualTo => "<=",
            _ => comparisonOperator.ToString(),
        };

    private static void MapVirtualMachineAdapter(
        Builder builder,
        string ownerId,
        IAVirtualMachineAdapterGetter? adapter,
        IEnumerable<string>? fragments)
    {
        if (adapter is null)
        {
            return;
        }

        var index = 0;
        foreach (var script in adapter.Scripts)
        {
            AddScriptOrFragment(builder, ownerId, script.Name, index++);
        }

        foreach (var fragment in fragments ?? [])
        {
            AddScriptOrFragment(builder, ownerId, fragment, index++);
        }

        if (index == 0)
        {
            AddScriptOrFragment(builder, ownerId, "VMAD present", index);
        }
    }

    private static IEnumerable<string> FragmentNames(
        IScriptFragmentsGetter fragments)
    {
        if (!string.IsNullOrWhiteSpace(fragments.FileName))
        {
            yield return fragments.FileName;
        }

        if (fragments.OnBegin is not null)
        {
            yield return "OnBegin fragment";
        }

        if (fragments.OnEnd is not null)
        {
            yield return "OnEnd fragment";
        }
    }

    private static void AddScriptOrFragment(
        Builder builder,
        string ownerId,
        string? label,
        int index)
    {
        var elementId = $"{ownerId}/script-or-fragment/{index}";
        builder.AddSynthetic(
            elementId,
            SkyrimTopologyElementKind.ScriptOrFragment,
            string.IsNullOrWhiteSpace(label) ? "Script or fragment" : label);
        builder.AddRelationship(
            ownerId,
            SkyrimTopologyRelationshipKind.HasScriptOrFragment,
            elementId);
    }

    private static string Label(
        string? editorId,
        string fallback,
        FormKey formKey)
    {
        return string.IsNullOrWhiteSpace(editorId)
            ? $"{fallback} {formKey}"
            : editorId;
    }

    private sealed class Builder
    {
        private static readonly string[] Limitations =
        [
            "Winning overrides and records inherited only from masters are not traversed.",
            "Links to records outside the selected plugin retain identity but not resolved metadata.",
            "Dialogue alias use is omitted unless represented by a reliable scene alias ID.",
            "Papyrus scripts and fragments are identified only; their code is not interpreted.",
        ];

        private readonly string _questId;
        private readonly string _sourcePlugin;
        private readonly Dictionary<string, SkyrimTopologyElement> _elements =
            new(StringComparer.Ordinal);
        private readonly HashSet<SkyrimTopologyRelationship> _relationships = [];
        private readonly List<QuestReadDiagnostic> _diagnostics = [];

        private readonly IIdentityResolver _identityResolver;

        public Builder(
            string questId,
            string sourcePlugin,
            IIdentityResolver identityResolver)
        {
            _questId = questId;
            _sourcePlugin = sourcePlugin;
            _identityResolver = identityResolver;
        }

        public string AddRecord(
            FormKey formKey,
            SkyrimTopologyElementKind kind,
            string label,
            bool isSelectedPluginRecord,
            IReadOnlyDictionary<string, string>? metadata = null)
        {
            var id = formKey.ToString();
            var scope = isSelectedPluginRecord
                ? SkyrimTopologySourceScope.PresentInSelectedPlugin
                : SkyrimTopologySourceScope.ExternalReferenceUnresolved;
            AddElement(
                new SkyrimTopologyElement(
                    new SkyrimTopologySourceIdentity(
                        id,
                        formKey.ModKey.FileName.String,
                        scope),
                    kind,
                    label,
                    metadata));
            return id;
        }

        public string AddReferencedRecord(
            FormKey formKey,
            SkyrimTopologyElementKind kind,
            string label)
        {
            var id = formKey.ToString();
            if (_elements.ContainsKey(id))
            {
                return id;
            }

            var resolution = ResolveIdentity(formKey.ToString());
            var resolvedLabel = resolution.Identity is { } resolved
                ? $"{resolved.HumanReadableLabel} ({label})"
                : $"{label} {formKey}";
            AddRecord(
                formKey,
                kind,
                resolvedLabel,
                isSelectedPluginRecord: false);

            return id;
        }

        public void AddSynthetic(
            string id,
            SkyrimTopologyElementKind kind,
            string label,
            IReadOnlyDictionary<string, string>? metadata = null)
        {
            AddElement(
                new SkyrimTopologyElement(
                    new SkyrimTopologySourceIdentity(
                        id,
                        _sourcePlugin,
                        SkyrimTopologySourceScope.PresentInSelectedPlugin),
                    kind,
                    label,
                    metadata));
        }

        public void AddRelationship(
            string sourceId,
            SkyrimTopologyRelationshipKind kind,
            string targetId)
        {
            _relationships.Add(
                new SkyrimTopologyRelationship(sourceId, kind, targetId));
        }

        public void AddDiagnostic(
            QuestReadDiagnosticSeverity severity,
            string message,
            string? sourceContext = null)
        {
            _diagnostics.Add(new QuestReadDiagnostic(
                severity,
                message,
                sourceContext ?? _questId));
        }

        public IdentityResolutionResult ResolveIdentity(
            string sourceIdentity) =>
            _identityResolver is IDetailedIdentityResolver detailed
                ? detailed.Resolve(sourceIdentity)
                : _identityResolver.TryResolve(sourceIdentity, out var identity)
                    ? new IdentityResolutionResult(
                        sourceIdentity,
                        identity.Identity.SourcePluginName,
                        IdentityResolutionState.Resolved,
                        identity)
                    : new IdentityResolutionResult(
                        sourceIdentity,
                        SerializedSourceIdentity.TryGetSourcePlugin(
                            sourceIdentity,
                            out var plugin)
                                ? plugin
                                : null,
                        IdentityResolutionState.LegacyUnknown,
                        Diagnostic:
                            "The attached resolver did not provide a detailed resolution result.");

        public SkyrimQuestTopology Build()
        {
            foreach (var element in _elements.Values.Where(
                element => element.SourceIdentity.Scope
                    == SkyrimTopologySourceScope.ExternalReferenceUnresolved))
            {
                _diagnostics.Add(new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Information,
                    $"Topology reference '{element.SourceIdentifier}' was identified but its record was not traversed.",
                    _questId));
            }

            _diagnostics.Insert(
                0,
                new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Information,
                    $"Quest topology is incomplete by design. {SelectedPluginScope}",
                    _questId));

            return new SkyrimQuestTopology(
                _questId,
                _elements.Values,
                _relationships,
                new SkyrimQuestTopologyCompleteness(
                    false,
                    SelectedPluginScope,
                    Limitations),
                _diagnostics);
        }

        private void AddElement(SkyrimTopologyElement element)
        {
            if (_elements.TryGetValue(element.SourceIdentifier, out var existing)
                && existing.SourceIdentity.Scope
                    == SkyrimTopologySourceScope.PresentInSelectedPlugin)
            {
                return;
            }

            _elements[element.SourceIdentifier] = element;
        }
    }

    private sealed record ConditionPresentation(
        string DisplayLabel,
        IReadOnlyDictionary<string, string> Metadata);
}
