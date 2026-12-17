using NarrativeWorkbench.App.Avalonia;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Core;
using NarrativeWorkbench.PluginBench;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.App.Avalonia.Tests;

public sealed class WorkbenchShellViewModelTests
{
    [Fact]
    public async Task LoadProjectsAdapterResultAcrossReadOnlyViews()
    {
        var result = CreateResult();
        var shell = new WorkbenchShellViewModel(new StubReader(result));
        shell.PluginPath = "Example.esp";
        shell.DataDirectory = "Data";

        await shell.LoadAsync();

        Assert.Single(shell.FilteredQuests);
        Assert.Single(shell.NpcConnections);
        Assert.Same(result.NpcQuestAssociations[0], shell.NpcConnections[0]);
        Assert.Equal("REFR / PlayerRef / 000014:Skyrim.esm", shell.NpcConnections[0].TechnicalLabel);
        Assert.Single(shell.NpcConnections[0].Quests);
        Assert.NotEmpty(shell.Diagnostics);
        Assert.Equal(2, shell.TopologyElements.Count);
        Assert.Single(shell.TopologyRelationships);
        Assert.Single(shell.ScriptRecords);
        Assert.Single(shell.Stages);
        Assert.Single(shell.Graph.Nodes);
        Assert.NotNull(shell.SelectedQuest);
        Assert.Contains("Loaded 1 quests", shell.Status);
        Assert.False(shell.IsSourceSelectionExpanded);
        Assert.Equal("Show Paths", shell.SourceSelectionToggleLabel);
    }

    [Fact]
    public void AvaloniaReferenceLibraryUsesSolutionCachesDuringDevelopment()
    {
        using var temporary = new TemporaryDirectory();
        var appDirectory = Path.Combine(
            temporary.Path,
            "src",
            "NarrativeWorkbench.App.Avalonia",
            "bin",
            "Debug");
        var libraryDirectory = Path.Combine(temporary.Path, "reflib");
        Directory.CreateDirectory(appDirectory);
        Directory.CreateDirectory(libraryDirectory);
        File.WriteAllText(Path.Combine(temporary.Path, "NarrativeWorkbench.sln"), string.Empty);
        File.WriteAllText(Path.Combine(libraryDirectory, "Skyrim.esm.nwref"), "fixture");

        var resolved = AvaloniaReferenceLibraryPath.Resolve(null, appDirectory);

        Assert.Equal(Path.GetFullPath(libraryDirectory), resolved);
    }

    [Fact]
    public void AvaloniaReferenceLibraryPrefersExplicitOverride()
    {
        using var temporary = new TemporaryDirectory();
        var overridePath = Path.Combine(temporary.Path, "custom-reflib");

        var resolved = AvaloniaReferenceLibraryPath.Resolve(
            overridePath,
            Path.Combine(temporary.Path, "app"));

        Assert.Equal(Path.GetFullPath(overridePath), resolved);
    }

    [Fact]
    public async Task QuestFilterSearchesIdentityNameAndPlugin()
    {
        var shell = new WorkbenchShellViewModel(new StubReader(CreateResult()));
        await shell.LoadAsync();

        shell.QuestFilterText = "Example.esp";

        Assert.Single(shell.FilteredQuests);
        Assert.Equal("TEST_Quest", shell.FilteredQuests[0].EditorId);

        shell.QuestFilterText = "missing";
        Assert.Empty(shell.FilteredQuests);
        Assert.Null(shell.SelectedQuest);
    }

    [Fact]
    public async Task EmptyQuestFilterRestoresLoadedQuests()
    {
        var shell = new WorkbenchShellViewModel(new StubReader(CreateResult()));
        await shell.LoadAsync();
        shell.QuestFilterText = "missing";

        shell.QuestFilterText = string.Empty;

        Assert.Equal(shell.TotalQuestCount, shell.FilteredQuestCount);
        Assert.NotNull(shell.SelectedQuest);
    }

    [Fact]
    public async Task ActorQuestHighlightAppearsImmediatelyAndExpires()
    {
        var shell = new WorkbenchShellViewModel(new StubReader(CreateResult()));
        await shell.LoadAsync();

        var highlight = shell.HighlightQuestsForActorAsync(
            "000014:Skyrim.esm",
            TimeSpan.FromMilliseconds(30));

        Assert.True(shell.FilteredQuests[0].IsNpcHighlighted);
        await highlight;
        Assert.False(shell.FilteredQuests[0].IsNpcHighlighted);
    }

    [Fact]
    public async Task RepeatedActorHighlightRefreshesExpiration()
    {
        var shell = new WorkbenchShellViewModel(new StubReader(CreateResult()));
        await shell.LoadAsync();

        var first = shell.HighlightQuestsForActorAsync(
            "000014:Skyrim.esm",
            TimeSpan.FromMilliseconds(100));
        await Task.Delay(60);
        var refreshed = shell.HighlightQuestsForActorAsync(
            "000014:Skyrim.esm",
            TimeSpan.FromMilliseconds(200));

        await first;
        await Task.Delay(70);
        Assert.True(shell.FilteredQuests[0].IsNpcHighlighted);

        await refreshed;
        Assert.False(shell.FilteredQuests[0].IsNpcHighlighted);
    }

    [Fact]
    public async Task DirectOpenCannotEnterEditModeWithoutPluginBench()
    {
        var shell = new WorkbenchShellViewModel(new StubReader(CreateResult()));
        await shell.LoadAsync();

        var gate = await shell.EnterEditModeAsync();

        Assert.Equal(PluginBenchAuthoringGateState.ImportRequired, gate.State);
        Assert.False(shell.IsEditMode);
        Assert.Contains("PluginBench", gate.Message);
    }

    [Fact]
    public void DiagnosticDockAndExpansionStatesAreIndependent()
    {
        var shell = new WorkbenchShellViewModel(new StubReader(CreateResult()))
        {
            IsDiagnosticsDocked = false,
            IsDiagnosticsExpanded = false,
        };

        Assert.False(shell.IsDiagnosticsDocked);
        Assert.False(shell.IsDiagnosticsExpanded);
        Assert.Equal("Expand", shell.DiagnosticsToggleLabel);

        shell.IsDiagnosticsDocked = true;
        shell.IsDiagnosticsExpanded = true;

        Assert.True(shell.IsDiagnosticsDocked);
        Assert.True(shell.IsDiagnosticsExpanded);
        Assert.Equal("Collapse", shell.DiagnosticsToggleLabel);
    }

    [Fact]
    public void SourcePathToggleLabelDescribesTheAvailableAction()
    {
        var shell = new WorkbenchShellViewModel(new StubReader(CreateResult()));

        Assert.Equal("Hide Paths", shell.SourceSelectionToggleLabel);

        shell.IsSourceSelectionExpanded = false;

        Assert.Equal("Show Paths", shell.SourceSelectionToggleLabel);
    }

    [Fact]
    public async Task CancelStopsAnActiveRead()
    {
        var reader = new BlockingReader();
        var shell = new WorkbenchShellViewModel(reader);

        var load = shell.LoadAsync();
        await reader.Started.Task;
        shell.CancelLoad();
        await load;

        Assert.False(shell.IsLoading);
        Assert.True(shell.IsSourceSelectionExpanded);
        Assert.Equal("Plugin loading cancelled.", shell.Status);
    }

    [Fact]
    public void GraphStatusIsProjectedToShellStatusBar()
    {
        var shell = new WorkbenchShellViewModel(new StubReader(CreateResult()));
        shell.Graph.LoadDefinition(NarrativeGraphFixtureFactory.Create(50));

        shell.Graph.Zoom = 0.5;

        Assert.Equal(shell.Graph.Status, shell.Status);
        Assert.Contains("Compact", shell.Status);
    }

    [Fact]
    public async Task ProductionLoadScopesReferenceCachesBeforeReadingQuests()
    {
        var library = new EmptyReferenceLibrary();
        var metadata = new PluginBenchPluginMetadata(
            "bethesda.skyrim.se",
            "Example.esp",
            "Example.esp",
            PluginBenchPluginType.Esp,
            [],
            false,
            false,
            ["Skyrim.esm"],
            new PluginBenchFingerprint(1, DateTimeOffset.UnixEpoch, new string('A', 64)));
        var readerCreated = false;
        var shell = new WorkbenchShellViewModel(
            library,
            new StubMetadataReader(metadata),
            _ =>
            {
                readerCreated = true;
                return new StubReader(CreateResult());
            })
        {
            PluginPath = "Example.esp",
            DataDirectory = library.LibraryPath,
        };

        await shell.LoadAsync();

        Assert.True(readerCreated);
        Assert.Equal(2, shell.ReferenceRequirements.Count);
        Assert.Contains(shell.ReferenceRequirements, value =>
            value.SourcePlugin == "Skyrim.esm" && value.Status == "Missing");
        Assert.Contains("usable identities", shell.ReferenceContextSummary);
    }

    private static SkyrimQuestReadResult CreateResult()
    {
        const string questId = "000800:Example.esp";
        var quest = new Quest(
            questId,
            "TEST_Quest",
            "Test Quest",
            [new QuestStage(10, "Initial conversation")]);
        var questIdentity = new SkyrimTopologySourceIdentity(
            questId,
            "Example.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var stageIdentity = new SkyrimTopologySourceIdentity(
            $"{questId}:stage:10",
            "Example.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var topology = new SkyrimQuestTopology(
            questId,
            [
                new SkyrimTopologyElement(questIdentity, SkyrimTopologyElementKind.Quest, "TEST_Quest"),
                new SkyrimTopologyElement(
                    stageIdentity,
                    SkyrimTopologyElementKind.Stage,
                    "Stage 10",
                    new Dictionary<string, string> { ["StageNumber"] = "10" }),
            ],
            [new SkyrimTopologyRelationship(questId, SkyrimTopologyRelationshipKind.Owns, stageIdentity.Identifier)],
            new SkyrimQuestTopologyCompleteness(true, "Selected plugin", []),
            []);
        var node = new SkyrimNarrativeNode(
            "entry:test",
            SkyrimNarrativeNodeKind.DialogueEntry,
            "Greeting",
            [questIdentity],
            SkyrimNarrativeSourceState.Resolved);
        var projection = new SkyrimNarrativeProjection(questId, [node], [], [], true);
        var scriptMap = new SkyrimScriptMap(
            questId,
            [new SkyrimScriptMapNode("script:test", SkyrimScriptMapNodeKind.Script, "TestScript", [questIdentity], "TestScript")],
            [],
            []);
        var details = new SkyrimQuestDetails(
            questId,
            "Example.esp",
            quest.EditorId,
            50,
            "StartGameEnabled",
            null,
            0,
            1,
            1,
            1,
            0,
            true,
            1,
            SkyrimLocalizationState.Resolved,
            SkyrimLocalizationState.Resolved,
            []);
        var npc = new SkyrimNpcQuestAssociation(
            "000014:Skyrim.esm",
            "Player",
            "REFR / PlayerRef / 000014:Skyrim.esm",
            [new SkyrimNpcQuestReference(questId, quest.EditorId, quest.DisplayName, ["Dialogue speaker"])]);
        return new SkyrimQuestReadResult(
            [quest],
            new Dictionary<string, SkyrimQuestDetails> { [questId] = details },
            new Dictionary<string, SkyrimQuestTopology> { [questId] = topology },
            new Dictionary<string, SkyrimNarrativeProjection> { [questId] = projection },
            [new QuestReadDiagnostic(QuestReadDiagnosticSeverity.Information, "Fixture loaded")],
            npcQuestAssociations: [npc],
            scriptMaps: new Dictionary<string, SkyrimScriptMap> { [questId] = scriptMap });
    }

    private sealed class StubReader(SkyrimQuestReadResult result) : ISkyrimQuestReader
    {
        public Task<SkyrimQuestReadResult> ReadQuestsAsync(
            SkyrimPluginReadRequest request,
            CancellationToken cancellationToken = default) => Task.FromResult(result);
    }

    private sealed class BlockingReader : ISkyrimQuestReader
    {
        public TaskCompletionSource Started { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<SkyrimQuestReadResult> ReadQuestsAsync(
            SkyrimPluginReadRequest request,
            CancellationToken cancellationToken = default)
        {
            Started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable");
        }
    }

    private sealed class StubMetadataReader(PluginBenchPluginMetadata metadata)
        : IPluginMetadataReader
    {
        public Task<PluginBenchPluginMetadata> ReadAsync(
            string pluginPath,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(metadata);
    }

    private sealed class EmptyReferenceLibrary : IReferenceLibrary
    {
        public EmptyReferenceLibrary()
        {
            LibraryPath = Path.Combine(
                Path.GetTempPath(),
                "NarrativeWorkbench-Avalonia-Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(LibraryPath);
        }

        public string LibraryPath { get; }

        public ReferenceLibraryLoadResult? Current { get; private set; }

        public Task<ReferenceLibraryLoadResult> RefreshAsync(
            string? dataDirectory = null,
            bool verifyHashes = false,
            CancellationToken cancellationToken = default) =>
            RefreshSelectedAsync([], dataDirectory, verifyHashes, cancellationToken);

        public Task<ReferenceLibraryLoadResult> RefreshSelectedAsync(
            IEnumerable<string> sourcePluginNames,
            string? dataDirectory = null,
            bool verifyHashes = false,
            CancellationToken cancellationToken = default)
        {
            Current = new ReferenceLibraryLoadResult(
                LibraryPath,
                [],
                [],
                TimeSpan.Zero);
            return Task.FromResult(Current);
        }

        public IIdentityResolver CreateResolver(
            IEnumerable<string>? includedPlugins = null) =>
            NwrefIdentityResolver.Empty;
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "NarrativeWorkbench-Avalonia-Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
