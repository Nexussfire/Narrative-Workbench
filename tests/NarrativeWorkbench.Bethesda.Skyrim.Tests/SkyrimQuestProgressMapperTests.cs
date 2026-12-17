using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;
using Noggog;
using System.Diagnostics.CodeAnalysis;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimQuestProgressMapperTests
{
    [Fact]
    public void PreservesOrderedStageLogEntriesAndIndependentEvidence()
    {
        var mod = new SkyrimMod(
            ModKey.FromNameAndExtension("Progress.esp"),
            SkyrimRelease.SkyrimSE);
        var quest = mod.Quests.AddNew();
        var nextQuest = mod.Quests.AddNew();
        nextQuest.EditorID = "NextQuest";
        var stage = new Mutagen.Bethesda.Skyrim.QuestStage
        {
            Index = 20,
            Flags = Mutagen.Bethesda.Skyrim.QuestStage.Flag.StartUpStage,
        };
        var first = new QuestLogEntry
        {
            Entry = "First journal entry",
            Flags = QuestLogEntry.Flag.CompleteQuest,
            SCTX = new MemorySlice<byte>([1]),
        };
        first.Conditions.Add(new ConditionFloat
        {
            Data = new GetQuestRunningConditionData(),
            ComparisonValue = 1,
        });
        var second = new QuestLogEntry
        {
            Entry = "Second journal entry",
        };
        second.NextQuest.SetTo(nextQuest.FormKey);
        second.Conditions.Add(new ConditionFloat
        {
            Data = new GetQuestRunningConditionData(),
            ComparisonValue = 0,
        });
        stage.LogEntries.Add(first);
        stage.LogEntries.Add(second);
        quest.Stages.Add(stage);
        var resolver = new SingleIdentityResolver(new NwrefIdentityRecord(
            nextQuest.FormKey.ToString(),
            mod.ModKey.FileName.String,
            "QUST",
            "NextQuest",
            null,
            NwrefLocalizationState.Absent,
            false));

        var progress = SkyrimQuestProgressMapper.Map(
            quest,
            mod.ModKey.FileName.String,
            resolver);

        var mappedStage = Assert.Single(progress.Stages);
        Assert.Equal(20, mappedStage.StageNumber);
        Assert.Equal("StartUpStage", mappedStage.Flags);
        Assert.Equal(2, mappedStage.LogEntries.Count);
        Assert.Equal("First journal entry", mappedStage.LogEntries[0].Text);
        Assert.Equal(0, mappedStage.LogEntries[0].SourceOrder);
        Assert.Equal("CompleteQuest", mappedStage.LogEntries[0].Flags);
        Assert.True(mappedStage.LogEntries[0].HasScriptOrFragment);
        Assert.Equal("SCTX", Assert.Single(mappedStage.LogEntries[0].FragmentFields));
        Assert.Single(mappedStage.LogEntries[0].Conditions);
        Assert.Equal("Second journal entry", mappedStage.LogEntries[1].Text);
        Assert.Equal(nextQuest.FormKey.ToString(), mappedStage.LogEntries[1].NextQuestIdentity);
        Assert.Equal("NextQuest", mappedStage.LogEntries[1].NextQuestDisplay);
        Assert.Equal("Resolved", mappedStage.LogEntries[1].NextQuestResolutionState);
        Assert.Single(mappedStage.LogEntries[1].Conditions);
    }

    [Fact]
    public void PreservesObjectivesTargetsAliasResolutionAndConditions()
    {
        var mod = new SkyrimMod(
            ModKey.FromNameAndExtension("Progress.esp"),
            SkyrimRelease.SkyrimSE);
        var quest = mod.Quests.AddNew();
        quest.Aliases.Add(new QuestAlias
        {
            ID = 3,
            Name = "MissingCaptain",
            Type = QuestAlias.TypeEnum.Reference,
        });
        var objective = new QuestObjective
        {
            Index = 30,
            Flags = QuestObjective.Flag.OrWithPrevious,
            DisplayText = "Find the captain",
        };
        var resolvedTarget = new QuestObjectiveTarget
        {
            AliasID = 3,
            Flags = Mutagen.Bethesda.Skyrim.Quest.TargetFlag.CompassMarkerIgnoresLocks,
        };
        resolvedTarget.Conditions.Add(new ConditionFloat
        {
            Data = new GetQuestRunningConditionData(),
            ComparisonValue = 1,
        });
        objective.Targets.Add(resolvedTarget);
        objective.Targets.Add(new QuestObjectiveTarget { AliasID = 99 });
        quest.Objectives.Add(objective);

        var progress = SkyrimQuestProgressMapper.Map(
            quest,
            mod.ModKey.FileName.String,
            NwrefIdentityResolver.Empty);

        var mapped = Assert.Single(progress.Objectives);
        Assert.Equal(30, mapped.ObjectiveIndex);
        Assert.True(mapped.OrWithPrevious);
        Assert.Equal("Find the captain", mapped.DisplayText);
        Assert.Equal(SkyrimLocalizationState.Resolved, mapped.LocalizationState);
        Assert.Equal(2, mapped.Targets.Count);
        Assert.True(mapped.Targets[0].AliasResolved);
        Assert.Contains("MissingCaptain", mapped.Targets[0].AliasDisplay);
        Assert.Equal("CompassMarkerIgnoresLocks", mapped.Targets[0].Flags);
        Assert.Single(mapped.Targets[0].Conditions);
        Assert.False(mapped.Targets[1].AliasResolved);
        Assert.Contains(progress.Diagnostics, diagnostic =>
            diagnostic.Message.Contains("missing quest alias 99", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingOptionalValuesRemainExplicitlyAbsent()
    {
        var mod = new SkyrimMod(
            ModKey.FromNameAndExtension("Progress.esp"),
            SkyrimRelease.SkyrimSE);
        var quest = mod.Quests.AddNew();
        var stage = new Mutagen.Bethesda.Skyrim.QuestStage { Index = 0 };
        stage.LogEntries.Add(new QuestLogEntry());
        quest.Stages.Add(stage);
        quest.Objectives.Add(new QuestObjective { Index = 10 });

        var progress = SkyrimQuestProgressMapper.Map(
            quest,
            mod.ModKey.FileName.String,
            NwrefIdentityResolver.Empty);

        var entry = Assert.Single(Assert.Single(progress.Stages).LogEntries);
        Assert.Null(entry.Text);
        Assert.Equal(SkyrimLocalizationState.Absent, entry.LocalizationState);
        Assert.Null(entry.NextQuestIdentity);
        Assert.Equal("Absent", entry.NextQuestResolutionState);
        Assert.False(entry.HasScriptOrFragment);
        var objective = Assert.Single(progress.Objectives);
        Assert.Null(objective.DisplayText);
        Assert.Equal(SkyrimLocalizationState.Absent, objective.LocalizationState);
        Assert.Empty(objective.Targets);
    }

    private sealed class SingleIdentityResolver(NwrefIdentityRecord record)
        : IIdentityResolver
    {
        public bool HasPlugin(string sourcePluginName) =>
            sourcePluginName.Equals(record.SourcePluginName,
                StringComparison.OrdinalIgnoreCase);

        public bool TryResolve(
            string sourceIdentity,
            [NotNullWhen(true)] out ResolvedReferenceIdentity? identity)
        {
            if (sourceIdentity.Equals(record.SourceIdentity,
                    StringComparison.OrdinalIgnoreCase))
            {
                identity = new ResolvedReferenceIdentity(record);
                return true;
            }

            identity = null;
            return false;
        }

        public string ResolveDisplayLabel(string sourceIdentity) =>
            TryResolve(sourceIdentity, out var identity)
                ? identity.HumanReadableLabel
                : $"[Unresolved {sourceIdentity}]";
    }
}
