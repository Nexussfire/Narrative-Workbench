using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Strings;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimQuestMapperTests
{
    [Fact]
    public void MapsCoreQuestAndSkyrimDetails()
    {
        var source = CreateQuest();
        source.EditorID = "ExampleQuest";
        source.Name = "An Example Quest";
        source.Priority = 75;
        source.Flags = Mutagen.Bethesda.Skyrim.Quest.Flag.StartGameEnabled;
        source.Event = new RecordType("CLOC");
        source.VirtualMachineAdapter = new QuestAdapter();
        source.VirtualMachineAdapter.Scripts.Add(new ScriptEntry
        {
            Name = "ExampleQuestScript",
        });
        var stage = new Mutagen.Bethesda.Skyrim.QuestStage
        {
            Index = 20,
        };
        stage.LogEntries.Add(new QuestLogEntry
        {
            Entry = "The example objective is complete.",
        });
        source.Stages.Add(stage);
        var relationships = new SkyrimQuestRelationshipCounts(2, 3, 4);

        var mapped = SkyrimQuestMapper.Map(
            source,
            "SelectedPlugin.esp",
            relationships);

        Assert.Contains("Example.esp", mapped.Quest.SourceIdentifier);
        Assert.Equal("ExampleQuest", mapped.Quest.EditorId);
        Assert.Equal("An Example Quest", mapped.Quest.DisplayName);
        var mappedStage = Assert.Single(mapped.Quest.Stages);
        Assert.Equal(20, mappedStage.Number);
        Assert.Equal(
            "The example objective is complete.",
            mappedStage.LogText);

        Assert.Equal("SelectedPlugin.esp", mapped.Details.SourcePlugin);
        Assert.Equal(75, mapped.Details.Priority);
        Assert.Equal("StartGameEnabled", mapped.Details.QuestFlags);
        Assert.Equal("CLOC", mapped.Details.EventType);
        Assert.Equal(0, mapped.Details.AliasCount);
        Assert.Equal(1, mapped.Details.StageCount);
        Assert.Equal(2, mapped.Details.DialogueBranchCount);
        Assert.Equal(3, mapped.Details.DialogueTopicCount);
        Assert.Equal(4, mapped.Details.ReferencedSceneCount);
        Assert.True(mapped.Details.HasVirtualMachineAdapter);
        Assert.True(mapped.Details.HasAttachedScripts);
        Assert.Equal(1, mapped.Details.AttachedScriptCount);
        Assert.Equal(
            SkyrimLocalizationState.Resolved,
            mapped.Details.DisplayNameLocalizationState);
        Assert.Equal(
            SkyrimLocalizationState.Resolved,
            mapped.Details.StageLogLocalizationState);
        Assert.Empty(mapped.Details.Diagnostics);
    }

    [Fact]
    public void MissingOptionalValuesRemainAbsent()
    {
        var source = CreateQuest();

        var mapped = SkyrimQuestMapper.Map(source, "Example.esp");

        Assert.Null(mapped.Quest.EditorId);
        Assert.Null(mapped.Quest.DisplayName);
        Assert.Null(mapped.Details.EventType);
        Assert.False(mapped.Details.HasVirtualMachineAdapter);
        Assert.False(mapped.Details.HasAttachedScripts);
        Assert.Equal(0, mapped.Details.AttachedScriptCount);
        Assert.Equal(
            SkyrimLocalizationState.Absent,
            mapped.Details.DisplayNameLocalizationState);
        Assert.Equal(
            SkyrimLocalizationState.Absent,
            mapped.Details.StageLogLocalizationState);
        Assert.Empty(mapped.Details.Diagnostics);
    }

    [Fact]
    public void UnresolvedDisplayNameProducesStateAndDiagnostic()
    {
        var source = CreateQuest();
        source.Name = new TranslatedString(
            Language.English,
            new KeyValuePair<Language, string>(
                Language.French,
                "Nom non resolu"));

        var mapped = SkyrimQuestMapper.Map(source, "Example.esp");

        Assert.Null(mapped.Quest.DisplayName);
        Assert.Equal(
            SkyrimLocalizationState.Unresolved,
            mapped.Details.DisplayNameLocalizationState);
        var diagnostic = Assert.Single(mapped.Details.Diagnostics);
        Assert.Contains("could not be resolved", diagnostic.Message);
        Assert.Equal(
            mapped.Quest.SourceIdentifier,
            diagnostic.SourceContext);
    }

    private static Mutagen.Bethesda.Skyrim.Quest CreateQuest()
    {
        var modKey = ModKey.FromNameAndExtension("Example.esp");
        return new Mutagen.Bethesda.Skyrim.Quest(
            new FormKey(modKey, 0x123),
            SkyrimRelease.SkyrimSE);
    }
}
