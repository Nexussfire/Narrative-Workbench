using NarrativeWorkbench.Core;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimActorSourceContextTests
{
    [Fact]
    public async Task RetainsOnlyQuestsWithProvenActorEvidenceAndCachesResult()
    {
        using var fixture = new SourcePluginFixture();
        var reader = new FakeReader(BuildResult());
        var loader = new MutagenSkyrimActorSourceContextLoader(reader);
        var request = fixture.Request("000123:Skyrim.esm");

        var first = await loader.LoadAsync(request);
        var second = await loader.LoadAsync(request);

        var context = Assert.Single(first.Quests);
        Assert.Equal("RelevantQuest", context.Quest.EditorId);
        Assert.Contains("Dialogue speaker", context.AssociationEvidence);
        Assert.Equal(2, first.QuestsScanned);
        Assert.False(first.WasCacheHit);
        Assert.True(second.WasCacheHit);
        Assert.Equal(1, reader.CallCount);
    }

    [Fact]
    public async Task MissingSourcePluginReturnsContextualDiagnostic()
    {
        using var fixture = new SourcePluginFixture(createPlugin: false);
        var loader = new MutagenSkyrimActorSourceContextLoader(
            new FakeReader(BuildResult()));

        var result = await loader.LoadAsync(
            fixture.Request("000123:Skyrim.esm"));

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(QuestReadDiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("actual plugin is required", diagnostic.Message);
        Assert.Equal(fixture.PluginPath, diagnostic.SourceContext);
    }

    [Fact]
    public async Task ActorBaseSelectionIncludesProvenPlacedReferences()
    {
        using var fixture = new SourcePluginFixture();
        var relevant = BuildQuest(
            "quest:placed",
            "PlacedReferenceQuest",
            "000456:Skyrim.esm");
        var readResult = new SkyrimQuestReadResult(
            [relevant.Quest],
            new Dictionary<string, SkyrimQuestDetails>
            {
                [relevant.Quest.SourceIdentifier] = relevant.Details,
            },
            new Dictionary<string, SkyrimQuestTopology>
            {
                [relevant.Quest.SourceIdentifier] = relevant.Topology,
            },
            new Dictionary<string, SkyrimNarrativeProjection>
            {
                [relevant.Quest.SourceIdentifier] = relevant.Projection,
            },
            [],
            scriptMaps: new Dictionary<string, SkyrimScriptMap>
            {
                [relevant.Quest.SourceIdentifier] = relevant.ScriptMap,
            },
            selectedPluginActorRecords:
            [
                new NwrefActorRecord(
                    "000456:Skyrim.esm",
                    "Skyrim.esm",
                    NwrefActorRecordKind.PlacedReference,
                    actorBaseIdentity: "000123:Skyrim.esm"),
            ]);
        var loader = new MutagenSkyrimActorSourceContextLoader(
            new FakeReader(readResult));

        var result = await loader.LoadAsync(
            fixture.Request("000123:Skyrim.esm"));

        Assert.Equal(
            "PlacedReferenceQuest",
            Assert.Single(result.Quests).Quest.EditorId);
    }

    [Fact]
    public async Task PreCancelledLoadDoesNotInvokeReader()
    {
        using var fixture = new SourcePluginFixture();
        var reader = new FakeReader(BuildResult());
        var loader = new MutagenSkyrimActorSourceContextLoader(reader);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            loader.LoadAsync(
                fixture.Request("000123:Skyrim.esm"),
                cancellationToken: cancellation.Token));
        Assert.Equal(0, reader.CallCount);
    }

    [Fact]
    public async Task FailureInUnrelatedQuestDoesNotAbortActorScan()
    {
        using var fixture = new SourcePluginFixture();
        var broken = new Quest("quest:broken", "BrokenQuest", null, []);
        var relevant = BuildQuest(
            "quest:relevant",
            "NazeemQuest",
            "000123:Skyrim.esm");
        var result = new SkyrimQuestReadResult(
            [broken, relevant.Quest],
            new Dictionary<string, SkyrimQuestDetails>(),
            new Dictionary<string, SkyrimQuestTopology>(),
            new Dictionary<string, SkyrimNarrativeProjection>(),
            [],
            scriptMaps: new Dictionary<string, SkyrimScriptMap>(),
            inspectionLoader: new SelectiveInspectionLoader(
                broken.SourceIdentifier,
                new SkyrimQuestInspection(
                    relevant.Details,
                    relevant.Topology,
                    relevant.Projection,
                    relevant.ScriptMap,
                    SkyrimPluginDialogueAudit.Empty("Skyrim.esm"))));
        var loader = new MutagenSkyrimActorSourceContextLoader(
            new FakeReader(result));

        var loaded = await loader.LoadAsync(
            fixture.Request("000123:Skyrim.esm"));

        Assert.Equal(2, loaded.QuestsScanned);
        Assert.Equal("NazeemQuest", Assert.Single(loaded.Quests).Quest.EditorId);
        Assert.Contains(loaded.Diagnostics, value =>
            value.SourceContext == broken.SourceIdentifier
            && value.Message.Contains(
                "NotImplementedException",
                StringComparison.Ordinal));
    }

    [Fact]
    public void UnsupportedMutagenParameterAccessRetainsExactFailure()
    {
        var read = SkyrimConditionParameterAccess.TryRead(
            () => throw new NotImplementedException("Fixture parameter"),
            out var value,
            out var diagnostic);

        Assert.False(read);
        Assert.Null(value);
        Assert.Equal(
            "NotImplementedException: Fixture parameter",
            diagnostic);
    }

    private static SkyrimQuestReadResult BuildResult()
    {
        var relevant = BuildQuest("quest:1", "RelevantQuest", "000123:Skyrim.esm");
        var irrelevant = BuildQuest("quest:2", "OtherQuest", "000999:Skyrim.esm");
        return new SkyrimQuestReadResult(
            [relevant.Quest, irrelevant.Quest],
            new Dictionary<string, SkyrimQuestDetails>
            {
                [relevant.Quest.SourceIdentifier] = relevant.Details,
                [irrelevant.Quest.SourceIdentifier] = irrelevant.Details,
            },
            new Dictionary<string, SkyrimQuestTopology>
            {
                [relevant.Quest.SourceIdentifier] = relevant.Topology,
                [irrelevant.Quest.SourceIdentifier] = irrelevant.Topology,
            },
            new Dictionary<string, SkyrimNarrativeProjection>
            {
                [relevant.Quest.SourceIdentifier] = relevant.Projection,
                [irrelevant.Quest.SourceIdentifier] = irrelevant.Projection,
            },
            [],
            scriptMaps: new Dictionary<string, SkyrimScriptMap>
            {
                [relevant.Quest.SourceIdentifier] = relevant.ScriptMap,
                [irrelevant.Quest.SourceIdentifier] = irrelevant.ScriptMap,
            });
    }

    private static QuestFixture BuildQuest(
        string questIdentity,
        string editorId,
        string speakerIdentity)
    {
        var quest = new Quest(questIdentity, editorId, null, []);
        var questSource = new SkyrimTopologySourceIdentity(
            questIdentity,
            "Skyrim.esm",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var infoSource = new SkyrimTopologySourceIdentity(
            questIdentity + ":info",
            "Skyrim.esm",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var topology = new SkyrimQuestTopology(
            questIdentity,
            [
                new SkyrimTopologyElement(
                    questSource,
                    SkyrimTopologyElementKind.Quest,
                    editorId),
                new SkyrimTopologyElement(
                    infoSource,
                    SkyrimTopologyElementKind.DialogueInfo,
                    "Response",
                    new Dictionary<string, string>
                    {
                        ["SpeakerIdentity"] = speakerIdentity,
                        ["SpeakerDisplay"] = speakerIdentity == "000123:Skyrim.esm"
                            ? "Nazeem"
                            : "Other Actor",
                        ["SpeakerTechnical"] = $"NPC_ / {speakerIdentity}",
                    }),
            ],
            [],
            new SkyrimQuestTopologyCompleteness(true, "Fixture", []),
            []);
        var projection = new SkyrimNarrativeProjection(
            questIdentity,
            [new SkyrimNarrativeNode(
                questIdentity + ":node",
                SkyrimNarrativeNodeKind.NpcResponse,
                "Response",
                [infoSource],
                SkyrimNarrativeSourceState.Resolved)],
            [],
            [],
            true);
        var details = new SkyrimQuestDetails(
            questIdentity,
            "Skyrim.esm",
            editorId,
            0,
            string.Empty,
            null,
            0,
            0,
            0,
            1,
            0,
            false,
            0,
            SkyrimLocalizationState.Absent,
            SkyrimLocalizationState.Absent,
            []);
        var scriptMap = new SkyrimScriptMap(
            questIdentity,
            [],
            [],
            []);
        return new QuestFixture(
            quest,
            details,
            topology,
            projection,
            scriptMap);
    }

    private sealed class FakeReader(SkyrimQuestReadResult result)
        : ISkyrimQuestReader
    {
        public int CallCount { get; private set; }

        public Task<SkyrimQuestReadResult> ReadQuestsAsync(
            SkyrimPluginReadRequest request,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(result);
        }
    }

    private sealed class SelectiveInspectionLoader(
        string brokenQuestIdentity,
        SkyrimQuestInspection relevantInspection)
        : ISkyrimQuestInspectionLoader
    {
        public Task<SkyrimQuestInspection> LoadAsync(
            string questSourceIdentifier,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return questSourceIdentifier == brokenQuestIdentity
                ? Task.FromException<SkyrimQuestInspection>(
                    new NotImplementedException("Unsupported fixture condition"))
                : Task.FromResult(relevantInspection);
        }

        public void Dispose()
        {
        }
    }

    private sealed record QuestFixture(
        Quest Quest,
        SkyrimQuestDetails Details,
        SkyrimQuestTopology Topology,
        SkyrimNarrativeProjection Projection,
        SkyrimScriptMap ScriptMap);

    private sealed class SourcePluginFixture : IDisposable
    {
        public SourcePluginFixture(bool createPlugin = true)
        {
            DirectoryPath = Path.Combine(
                Path.GetTempPath(),
                "NarrativeWorkbench.Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(DirectoryPath);
            PluginPath = Path.Combine(DirectoryPath, "Skyrim.esm");
            if (createPlugin)
            {
                File.WriteAllBytes(PluginPath, [1, 2, 3]);
            }
        }

        public string DirectoryPath { get; }

        public string PluginPath { get; }

        public SkyrimActorSourceContextRequest Request(string identity) => new(
            identity,
            identity,
            "Nazeem",
            PluginPath,
            DirectoryPath);

        public void Dispose() => Directory.Delete(DirectoryPath, true);
    }
}
