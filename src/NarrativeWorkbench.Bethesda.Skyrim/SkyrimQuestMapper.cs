using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.Core;
using CoreQuest = NarrativeWorkbench.Core.Quest;
using CoreQuestStage = NarrativeWorkbench.Core.QuestStage;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimQuestMapper
{
    public static SkyrimMappedQuest Map(
        IQuestGetter source,
        string sourcePlugin,
        SkyrimQuestRelationshipCounts? relationships = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePlugin);
        relationships ??= SkyrimQuestRelationshipCounts.Empty;

        var sourceIdentifier = source.FormKey.ToString();
        var diagnostics = new List<QuestReadDiagnostic>();
        var displayName = SkyrimLocalizationMapper.Map(source.Name);
        if (displayName.State == SkyrimLocalizationState.Unresolved)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                "The quest display name is localized but could not be resolved from the selected Data directory.",
                sourceIdentifier));
        }

        var mappedStages = new List<CoreQuestStage>();
        var stageLocalizationStates = new List<SkyrimLocalizationState>();
        foreach (var stage in source.Stages)
        {
            mappedStages.Add(MapStage(
                stage,
                sourceIdentifier,
                diagnostics,
                stageLocalizationStates));
        }

        var editorId = Clean(source.EditorID);
        var quest = new CoreQuest(
            sourceIdentifier,
            editorId,
            Clean(displayName.Text),
            mappedStages);
        var virtualMachineAdapter = source.VirtualMachineAdapter;
        var details = new SkyrimQuestDetails(
            sourceIdentifier,
            sourcePlugin,
            editorId,
            source.Priority,
            source.Flags == 0 ? "None" : source.Flags.ToString(),
            source.Event?.ToString(),
            source.Aliases.Count,
            source.Stages.Count,
            relationships.DialogueBranchCount,
            relationships.DialogueTopicCount,
            relationships.ReferencedSceneCount,
            virtualMachineAdapter is not null,
            virtualMachineAdapter?.Scripts.Count ?? 0,
            displayName.State,
            Aggregate(stageLocalizationStates),
            diagnostics);

        return new SkyrimMappedQuest(quest, details);
    }

    private static CoreQuestStage MapStage(
        IQuestStageGetter source,
        string sourceIdentifier,
        ICollection<QuestReadDiagnostic> diagnostics,
        ICollection<SkyrimLocalizationState> localizationStates)
    {
        var resolvedLogs = new List<string>();
        foreach (var entry in source.LogEntries)
        {
            var localizedEntry = SkyrimLocalizationMapper.Map(entry.Entry);
            localizationStates.Add(localizedEntry.State);

            if (localizedEntry.State == SkyrimLocalizationState.Unresolved)
            {
                diagnostics.Add(new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    $"Stage {source.Index} contains localized log text that could not be resolved.",
                    sourceIdentifier));
            }
            else if (Clean(localizedEntry.Text) is { } text)
            {
                resolvedLogs.Add(text);
            }
        }

        return new CoreQuestStage(
            source.Index,
            resolvedLogs.Count == 0
                ? null
                : string.Join(Environment.NewLine, resolvedLogs));
    }

    private static SkyrimLocalizationState Aggregate(
        IEnumerable<SkyrimLocalizationState> states)
    {
        var stateArray = states.ToArray();
        if (stateArray.Contains(SkyrimLocalizationState.Unresolved))
        {
            return SkyrimLocalizationState.Unresolved;
        }

        return stateArray.Contains(SkyrimLocalizationState.Resolved)
            ? SkyrimLocalizationState.Resolved
            : SkyrimLocalizationState.Absent;
    }

    private static string? Clean(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}

internal sealed record SkyrimMappedQuest(
    CoreQuest Quest,
    SkyrimQuestDetails Details);
