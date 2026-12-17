using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Core;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimQuestReadResultTests
{
    [Fact]
    public void SelectionFindsDetachedDetailsBySourceIdentifier()
    {
        var quest = new Quest("000123:Example.esp", null, null, []);
        var details = new SkyrimQuestDetails(
            quest.SourceIdentifier,
            "Example.esp",
            null,
            0,
            "None",
            null,
            0,
            0,
            0,
            0,
            0,
            false,
            0,
            SkyrimLocalizationState.Absent,
            SkyrimLocalizationState.Absent,
            []);
        var result = new SkyrimQuestReadResult(
            [quest],
            new Dictionary<string, SkyrimQuestDetails>
            {
                [quest.SourceIdentifier] = details,
            },
            []);

        var found = result.TryGetQuestDetails(quest, out var selected);

        Assert.True(found);
        Assert.Same(details, selected);
    }

    [Fact]
    public void SelectionFindsDetachedTopologyBySourceIdentifier()
    {
        var quest = new Quest("000123:Example.esp", null, null, []);
        var root = new SkyrimTopologyElement(
            new SkyrimTopologySourceIdentity(
                quest.SourceIdentifier,
                "Example.esp",
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            SkyrimTopologyElementKind.Quest,
            "Example quest");
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [root],
            [],
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                []),
            []);
        var result = new SkyrimQuestReadResult(
            [quest],
            new Dictionary<string, SkyrimQuestDetails>(),
            new Dictionary<string, SkyrimQuestTopology>
            {
                [quest.SourceIdentifier] = topology,
            },
            []);

        var found = result.TryGetQuestTopology(quest, out var selected);

        Assert.True(found);
        Assert.Same(topology, selected);
    }

    [Fact]
    public void SelectionFindsDetachedNarrativeProjection()
    {
        var quest = new Quest("000123:Example.esp", null, null, []);
        var projection = new SkyrimNarrativeProjection(
            quest.SourceIdentifier,
            [
                new SkyrimNarrativeNode(
                    "entry",
                    SkyrimNarrativeNodeKind.DialogueEntry,
                    "Entry",
                    [
                        new SkyrimTopologySourceIdentity(
                            quest.SourceIdentifier,
                            "Example.esp",
                            SkyrimTopologySourceScope.PresentInSelectedPlugin),
                    ],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [],
            [],
            false);
        var result = new SkyrimQuestReadResult(
            [quest],
            new Dictionary<string, SkyrimQuestDetails>(),
            new Dictionary<string, SkyrimQuestTopology>(),
            new Dictionary<string, SkyrimNarrativeProjection>
            {
                [quest.SourceIdentifier] = projection,
            },
            []);

        var found = result.TryGetNarrativeProjection(quest, out var selected);

        Assert.True(found);
        Assert.Same(projection, selected);
    }

    [Fact]
    public async Task InspectionLoadsOnceOnDemandAndCachesProjection()
    {
        var quest = new Quest("000123:Example.esp", "ExampleQuest", null, []);
        var source = new SkyrimTopologySourceIdentity(
            quest.SourceIdentifier,
            "Example.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [new SkyrimTopologyElement(source, SkyrimTopologyElementKind.Quest,
                "Example quest")],
            [],
            new SkyrimQuestTopologyCompleteness(false, "Selected plugin", []),
            []);
        var details = new SkyrimQuestDetails(
                quest.SourceIdentifier,
                "Example.esp",
                quest.EditorId,
                0,
                "None",
                null,
                0,
                0,
                0,
                0,
                0,
                false,
                0,
                SkyrimLocalizationState.Absent,
                SkyrimLocalizationState.Absent,
                []);
        var progress = new SkyrimQuestProgress(
            quest.SourceIdentifier,
            [new SkyrimSourceQuestStage(
                quest.SourceIdentifier + "/stage/10/0",
                10,
                "None",
                [])],
            [],
            []);
        var inspection = new SkyrimQuestInspection(
            details,
            progress,
            topology,
            new SkyrimNarrativeProjection(
                quest.SourceIdentifier, [], [], [], false),
            new SkyrimScriptMap(quest.SourceIdentifier, [], [], []),
            SkyrimPluginDialogueAudit.Empty("Example.esp"));
        var loader = new StubInspectionLoader(inspection);
        using var result = new SkyrimQuestReadResult(
            [quest],
            new Dictionary<string, SkyrimQuestDetails>(),
            new Dictionary<string, SkyrimQuestTopology>(),
            new Dictionary<string, SkyrimNarrativeProjection>(),
            [],
            inspectionLoader: loader);

        Assert.Empty(result.QuestTopologies);
        Assert.True(await result.LoadQuestInspectionAsync(quest));
        Assert.True(await result.LoadQuestInspectionAsync(quest));

        Assert.Equal(1, loader.LoadCount);
        Assert.True(result.TryGetQuestTopology(quest, out var loaded));
        Assert.Same(topology, loaded);
        Assert.True(result.TryGetQuestProgress(quest, out var loadedProgress));
        Assert.Same(progress, loadedProgress);
        using var refreshed = new SkyrimReferenceResolutionRefreshService()
            .Refresh(result, NarrativeWorkbench.ReferenceFormat.NwrefIdentityResolver.Empty);
        Assert.True(refreshed.TryGetQuestProgress(quest, out var refreshedProgress));
        Assert.Same(progress, refreshedProgress);
    }

    private sealed class StubInspectionLoader(
        SkyrimQuestInspection inspection) : ISkyrimQuestInspectionLoader
    {
        public int LoadCount { get; private set; }

        public Task<SkyrimQuestInspection> LoadAsync(
            string questSourceIdentifier,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LoadCount++;
            return Task.FromResult(inspection);
        }

        public void Dispose()
        {
        }
    }
}
