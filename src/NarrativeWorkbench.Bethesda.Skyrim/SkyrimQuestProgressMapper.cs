using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimQuestProgressMapper
{
    public static SkyrimQuestProgress Map(
        IQuestGetter quest,
        string sourcePlugin,
        IIdentityResolver identityResolver)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePlugin);
        ArgumentNullException.ThrowIfNull(identityResolver);

        var diagnostics = new List<QuestReadDiagnostic>();
        var questId = quest.FormKey.ToString();
        var aliases = quest.Aliases.ToDictionary(
            alias => checked((int)alias.ID),
            alias => string.IsNullOrWhiteSpace(alias.Name)
                ? $"Alias {alias.ID}"
                : alias.Name,
            EqualityComparer<int>.Default);
        var stages = quest.Stages.Select((stage, stageOrder) =>
            MapStage(
                stage,
                stageOrder,
                questId,
                sourcePlugin,
                identityResolver,
                diagnostics)).ToArray();
        var objectives = quest.Objectives.Select((objective, objectiveOrder) =>
            MapObjective(
                objective,
                objectiveOrder,
                questId,
                sourcePlugin,
                identityResolver,
                aliases,
                diagnostics)).ToArray();

        return new SkyrimQuestProgress(
            questId,
            stages,
            objectives,
            diagnostics);
    }

    private static SkyrimSourceQuestStage MapStage(
        IQuestStageGetter stage,
        int stageOrder,
        string questId,
        string sourcePlugin,
        IIdentityResolver identityResolver,
        ICollection<QuestReadDiagnostic> diagnostics)
    {
        var stageId = StageIdentity(questId, stage.Index, stageOrder);
        var entries = stage.LogEntries.Select((entry, entryOrder) =>
            MapLogEntry(
                entry,
                entryOrder,
                stageId,
                sourcePlugin,
                identityResolver,
                diagnostics)).ToArray();
        return new SkyrimSourceQuestStage(
            stageId,
            stage.Index,
            DisplayFlags(stage.Flags),
            entries);
    }

    private static SkyrimSourceQuestLogEntry MapLogEntry(
        IQuestLogEntryGetter entry,
        int sourceOrder,
        string stageId,
        string sourcePlugin,
        IIdentityResolver identityResolver,
        ICollection<QuestReadDiagnostic> diagnostics)
    {
        var entryId = $"{stageId}/log-entry/{sourceOrder}";
        var localized = SkyrimLocalizationMapper.Map(entry.Entry);
        if (localized.State == SkyrimLocalizationState.Unresolved)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                "A localized quest journal entry could not be resolved from the selected Data directory.",
                entryId));
        }

        var nextQuestIdentity = SkyrimFormKeyNormalization.TryGetNonNullFormKey(
            entry.NextQuest.FormKeyNullable,
            out var nextQuestKey)
            ? nextQuestKey.ToString()
            : null;
        var resolution = Resolve(identityResolver, nextQuestIdentity);
        if (nextQuestIdentity is not null && resolution.Identity is null)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"Next quest reference '{nextQuestIdentity}' is present but its identity could not be resolved.",
                entryId));
        }

        var fragmentFields = new List<string>();
        if (entry.SCHR is not null) fragmentFields.Add("SCHR");
        if (entry.SCTX is not null) fragmentFields.Add("SCTX");
        if (entry.QNAM is not null) fragmentFields.Add("QNAM");

        return new SkyrimSourceQuestLogEntry(
            entryId,
            sourceOrder,
            Clean(localized.Text),
            localized.State,
            DisplayFlags(entry.Flags),
            nextQuestIdentity,
            resolution.Identity?.HumanReadableLabel
                ?? (nextQuestIdentity is null ? null : $"[Unresolved {nextQuestIdentity}]"),
            resolution.State.ToString(),
            fragmentFields.Count > 0,
            fragmentFields,
            MapConditions(entry.Conditions, entryId, sourcePlugin, identityResolver));
    }

    private static SkyrimSourceQuestObjective MapObjective(
        IQuestObjectiveGetter objective,
        int objectiveOrder,
        string questId,
        string sourcePlugin,
        IIdentityResolver identityResolver,
        IReadOnlyDictionary<int, string> aliases,
        ICollection<QuestReadDiagnostic> diagnostics)
    {
        var objectiveId = ObjectiveIdentity(
            questId,
            objective.Index,
            objectiveOrder);
        var localized = SkyrimLocalizationMapper.Map(objective.DisplayText);
        if (localized.State == SkyrimLocalizationState.Unresolved)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                "Localized quest objective text could not be resolved from the selected Data directory.",
                objectiveId));
        }

        var targets = objective.Targets.Select((target, targetOrder) =>
        {
            var targetId = $"{objectiveId}/target/{targetOrder}";
            var aliasId = target.AliasID;
            var resolved = aliases.TryGetValue(aliasId, out var aliasName);
            if (!resolved)
            {
                diagnostics.Add(new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    $"Objective {objective.Index} target {targetOrder + 1} references missing quest alias {aliasId}.",
                    targetId));
            }

            return new SkyrimSourceQuestObjectiveTarget(
                targetId,
                targetOrder,
                aliasId,
                resolved ? $"{aliasName} (Alias {aliasId})" : $"Alias {aliasId} (unresolved)",
                resolved,
                DisplayFlags(target.Flags),
                MapConditions(target.Conditions, targetId, sourcePlugin, identityResolver));
        }).ToArray();

        return new SkyrimSourceQuestObjective(
            objectiveId,
            objective.Index,
            objective.Flags?.HasFlag(QuestObjective.Flag.OrWithPrevious) == true,
            Clean(localized.Text),
            localized.State,
            targets);
    }

    private static IReadOnlyList<SkyrimSourceProgressCondition> MapConditions(
        IReadOnlyList<IConditionGetter> conditions,
        string ownerId,
        string sourcePlugin,
        IIdentityResolver identityResolver) => conditions
        .Select((condition, index) =>
        {
            var element = SkyrimQuestTopologyMapper.MapConditionEvidence(
                condition,
                index,
                ownerId,
                sourcePlugin,
                identityResolver);
            return new SkyrimSourceProgressCondition(
                element.SourceIdentifier,
                index,
                element.DisplayLabel,
                element.Metadata);
        })
        .ToArray();

    internal static string StageIdentity(string questId, int number, int order) =>
        $"{questId}/stage/{number}/{order}";

    internal static string ObjectiveIdentity(string questId, int index, int order) =>
        $"{questId}/objective/{index}/{order}";

    private static IdentityResolutionResult Resolve(
        IIdentityResolver resolver,
        string? sourceIdentity)
    {
        if (sourceIdentity is null)
        {
            return new IdentityResolutionResult(
                null,
                null,
                IdentityResolutionState.Absent);
        }

        return resolver is IDetailedIdentityResolver detailed
            ? detailed.Resolve(sourceIdentity)
            : resolver.TryResolve(sourceIdentity, out var identity)
                ? new IdentityResolutionResult(
                    sourceIdentity,
                    identity.Identity.SourcePluginName,
                    IdentityResolutionState.Resolved,
                    identity)
                : new IdentityResolutionResult(
                    sourceIdentity,
                    null,
                    IdentityResolutionState.LegacyUnknown);
    }

    private static string DisplayFlags<T>(T flags) where T : struct, Enum =>
        Convert.ToUInt64(flags) == 0 ? "None" : flags.ToString();

    private static string DisplayFlags<T>(T? flags) where T : struct, Enum =>
        flags is null || Convert.ToUInt64(flags.Value) == 0
            ? "None"
            : flags.Value.ToString();

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
