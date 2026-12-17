using System.IO.Compression;
using System.Text;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class PapyrusKnowledgeRuntimeTests
{
    private static readonly Lazy<Task<PapyrusKnowledgeRuntimeLoadResult>> Loaded =
        new(() => new PapyrusKnowledgeRuntimeService(ArtifactPath()).LoadAsync());

    [Fact]
    public void PathResolutionUsesApplicationDirectoryForDefaultsAndRelativeOverrides()
    {
        var application = Path.Combine(Path.GetTempPath(), "NW App");
        var resolver = new PapyrusKnowledgeLibraryPathResolver(application);

        Assert.Equal(Path.Combine(application, "PapyrusKnowledge",
            "skyrimse-papyrus-knowledge-v3.json.gz"), resolver.Resolve());
        Assert.Equal(Path.Combine(application, "configured", "library.json.gz"),
            resolver.Resolve(Path.Combine("configured", "library.json.gz")));
    }

    [Fact]
    public async Task BundledLibraryLoadsCompactEntriesAndDefaultSearchReturnsFunctions()
    {
        var result = await Loaded.Value;

        Assert.True(result.IsReady, result.Diagnostics.FirstOrDefault()?.Message);
        Assert.Equal(70_389, result.Runtime!.Entries.Count);
        var search = await result.Runtime.SearchAsync(new());
        Assert.NotEmpty(search.Entries);
        Assert.All(search.Entries, entry =>
            Assert.Equal(PapyrusKnowledgeSymbolKind.Function, entry.SymbolKind));
        Assert.DoesNotContain(typeof(PapyrusKnowledgeRuntimeEntry).GetProperties(),
            property => property.PropertyType == typeof(byte[]));
    }

    [Fact]
    public async Task BundledSynthesizedLibraryDefinesEveryNonFragmentAndExcludesFragments()
    {
        var runtime = (await Loaded.Value).Runtime!;

        Assert.All(runtime.Entries, entry =>
        {
            Assert.NotNull(entry.DefinitionCompleteness);
            if (PapyrusGeneratedFragmentClassifier.IsGeneratedOwner(entry.Owner)
                || entry.DefinitionCompleteness ==
                    PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment)
            {
                Assert.Equal(PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment,
                    entry.DefinitionCompleteness);
                Assert.Null(entry.DefinitionSummary);
            }
            else
                Assert.False(string.IsNullOrWhiteSpace(entry.DefinitionSummary));
        });
        Assert.True(runtime.TryGetByIdentity("skyrimse:quest.getstage()",
            out var getStage));
        Assert.NotNull(getStage!.DefinitionSummary);
        Assert.All(runtime.Entries.Where(entry =>
            entry.RuntimeSource.Kind is (PapyrusRuntimeSourceKind.SkyrimScriptExtender or
                PapyrusRuntimeSourceKind.OtherScriptExtender)
            && entry.DefinitionCompleteness !=
                PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment), entry =>
            Assert.Contains(entry.RuntimeSource.DisplayLabel,
                entry.DefinitionSummary, StringComparison.Ordinal));
    }

    [Fact]
    public async Task SearchRanksQualifiedAndExactNamesAndCombinesTokens()
    {
        var runtime = (await Loaded.Value).Runtime!;

        var qualified = await runtime.SearchAsync(new("Quest.GetStage"));
        var exact = await runtime.SearchAsync(new("GetStage"));
        var tokens = await runtime.SearchAsync(new("quest stage"));

        Assert.Equal("skyrimse:quest.getstage()", qualified.Entries[0].Identity);
        Assert.Equal("GetStage", exact.Entries[0].CanonicalName);
        Assert.Contains(tokens.Entries, value =>
            value.QualifiedName.Equals("Quest.GetStage", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task FiltersExposeEventsPropertiesDocumentationAndRuntimeSources()
    {
        var runtime = (await Loaded.Value).Runtime!;

        var events = await runtime.SearchAsync(new(Kind: PapyrusKnowledgeSymbolKind.Event));
        var properties = await runtime.SearchAsync(new(Kind: PapyrusKnowledgeSymbolKind.Property));
        var documented = await runtime.SearchAsync(new(DocumentedOnly: true));
        var skse = await runtime.SearchAsync(new(Kind: null,
            RuntimeSource: PapyrusRuntimeSourceKind.SkyrimScriptExtender));

        Assert.All(events.Entries, value => Assert.Equal(PapyrusKnowledgeSymbolKind.Event, value.SymbolKind));
        Assert.All(properties.Entries, value => Assert.Equal(PapyrusKnowledgeSymbolKind.Property, value.SymbolKind));
        Assert.All(documented.Entries, value => Assert.True(value.HasDocumentation));
        Assert.All(skse.Entries, value => Assert.Contains("Skyrim Script Extender (SKSE)",
            value.RuntimeSource.DisplayLabel, StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetStageAndGetPriorityRetainDistinctOriginAndExtenderEvidence()
    {
        var runtime = (await Loaded.Value).Runtime!;
        var stage = Assert.Single((await runtime.SearchAsync(new("Quest.GetStage"))).Entries,
            value => value.QualifiedName.Equals("Quest.GetStage", StringComparison.OrdinalIgnoreCase));
        var priority = Assert.Single((await runtime.SearchAsync(new("Quest.GetPriority"))).Entries,
            value => value.QualifiedName.Equals("Quest.GetPriority", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(PapyrusKnowledgeOrigin.BaseApi, stage.Origin);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Exact, stage.Declaration.Evidence);
        Assert.True(stage.HasDocumentation);
        Assert.Equal(PapyrusKnowledgeOrigin.ExternalLibrary, priority.Origin);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Documented, priority.Declaration.Evidence);
        Assert.Equal(PapyrusRuntimeSourceKind.SkyrimScriptExtender,
            priority.RuntimeSource.Kind);
        Assert.Contains("Skyrim Script Extender (SKSE)",
            priority.RuntimeSource.DisplayLabel, StringComparison.Ordinal);
        Assert.Contains("Skyrim Script Extender (SKSE)",
            priority.DefinitionSummary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NonSeekableStreamLoadsAndTruncatedContentFailsContextually()
    {
        await using var file = File.OpenRead(ArtifactPath());
        await using var stream = new NonSeekableReadStream(file);
        var loaded = await PapyrusKnowledgeRuntimeService.LoadFromStreamAsync(
            stream, "non-seekable fixture", file.Length);

        Assert.True(loaded.IsReady, loaded.Diagnostics.FirstOrDefault()?.Message);

        await using var truncated = new MemoryStream([0x1f, 0x8b, 0x08, 0x00]);
        var failed = await PapyrusKnowledgeRuntimeService.LoadFromStreamAsync(
            truncated, "truncated fixture");
        Assert.Equal(PapyrusKnowledgeRuntimeState.Corrupt, failed.State);
        Assert.Equal("truncated fixture", failed.Diagnostics[0].SourceContext);
    }

    [Fact]
    public async Task SharedLoadSurvivesCallerCancellationAndPathChangesInvalidateIt()
    {
        var service = new PapyrusKnowledgeRuntimeService(ArtifactPath());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.LoadAsync(cancellation.Token));

        var first = await service.LoadAsync();
        var second = await service.LoadAsync();
        Assert.Same(first.Runtime, second.Runtime);

        service.Configure(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json.gz"));
        var missing = await service.LoadAsync();
        Assert.Equal(PapyrusKnowledgeRuntimeState.Missing, missing.State);
    }

    [Fact]
    public async Task DefinitionFieldsSupportExactLookupSearchAndCompletenessFiltering()
    {
        const string json = """
            {"formatVersion":3,"gameProfile":"SkyrimSE","header":{"libraryId":"fixture","selectionPolicyVersion":1,"sourceCatalogSha256":"ABC","functionCount":1,"eventCount":0,"propertyCount":0,"localSymbolCount":1,"externalDocumentedSymbolCount":0},"entries":[{"identity":"fixture:test()","gameProfile":"SkyrimSE","symbolKind":"Function","canonicalName":"Test","owner":"Fixture","origin":"BaseApi","declaration":{"signature":"Function Test()","returnType":null,"parameters":[],"isNative":true,"isGlobal":false,"baseScript":null,"provenanceId":"fixture","evidence":"Exact"},"documentation":[{"field":"definitionSummary","values":["Explains the fixture callable without claiming runtime behavior."],"evidence":"Derived","provenanceIds":["synthesis"]},{"field":"definitionCompleteness","values":["Partial"],"evidence":"Derived","provenanceIds":["synthesis"]},{"field":"definitionBasis","values":["Exact declaration; Loose PSC lexical structure"],"evidence":"Derived","provenanceIds":["synthesis"]}],"provenance":[{"id":"synthesis","sourceClass":"DerivedSemanticClassification","locator":"fixture"}]}]}
            """;
        await using var stream = Compress(json);
        var loaded = await PapyrusKnowledgeRuntimeService.LoadFromStreamAsync(
            stream, "definition fixture");

        Assert.True(loaded.IsReady, loaded.Diagnostics.FirstOrDefault()?.Message);
        Assert.True(loaded.Runtime!.TryGetByIdentity("fixture:test()", out var entry));
        Assert.Equal(PapyrusKnowledgeDefinitionCompleteness.Partial,
            entry!.DefinitionCompleteness);
        Assert.Contains("fixture callable", entry.DefinitionSummary);
        var searched = await loaded.Runtime.SearchAsync(new("explains fixture",
            DefinitionCompleteness: PapyrusKnowledgeDefinitionCompleteness.Partial));
        Assert.Same(entry, Assert.Single(searched.Entries));
        Assert.Empty((await loaded.Runtime.SearchAsync(new(DefinitionCompleteness:
            PapyrusKnowledgeDefinitionCompleteness.Full))).Entries);
    }

    [Theory]
    [InlineData(4, 1, false, false, PapyrusKnowledgeRuntimeState.UnsupportedVersion)]
    [InlineData(3, 0, false, false, PapyrusKnowledgeRuntimeState.Corrupt)]
    [InlineData(3, 2, true, false, PapyrusKnowledgeRuntimeState.Corrupt)]
    [InlineData(3, 1, false, true, PapyrusKnowledgeRuntimeState.Corrupt)]
    public async Task RejectsUnsupportedCountsDuplicatesAndMislabeledSkse(
        int version, int declaredFunctions, bool duplicate, bool mislabeledSkse,
        PapyrusKnowledgeRuntimeState expected)
    {
        var entry = EntryJson(mislabeledSkse);
        var entries = duplicate ? $"{entry},{entry}" : entry;
        var count = duplicate ? 2 : 1;
        var json = $$"""
            {"formatVersion":{{version}},"gameProfile":"SkyrimSE","header":{"libraryId":"fixture","selectionPolicyVersion":1,"sourceCatalogSha256":"ABC","functionCount":{{declaredFunctions}},"eventCount":0,"propertyCount":0,"localSymbolCount":{{count}},"externalDocumentedSymbolCount":0},"entries":[{{entries}}]}
            """;
        await using var stream = Compress(json);

        var result = await PapyrusKnowledgeRuntimeService.LoadFromStreamAsync(
            stream, "validation fixture");

        Assert.Equal(expected, result.State);
    }

    private static string ArtifactPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "docs", "papyrus-knowledge",
                "skyrimse-papyrus-knowledge-v3.json.gz");
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException("The committed Papyrus Knowledge artifact was not found.");
    }

    private static string EntryJson(bool mislabeledSkse)
    {
        var runtime = mislabeledSkse
            ? "\"runtimeSource\":{\"kind\":\"SkyrimScriptExtender\",\"displayLabel\":\"Extension\",\"extenderName\":\"SKSE\",\"evidence\":[\"fixture\"]},"
            : string.Empty;
        return "{" + runtime
            + "\"identity\":\"fixture:test()\",\"gameProfile\":\"SkyrimSE\","
            + "\"symbolKind\":\"Function\",\"canonicalName\":\"Test\","
            + "\"owner\":\"Fixture\",\"origin\":\"BaseApi\","
            + "\"declaration\":{\"signature\":\"Function Test()\",\"returnType\":null,"
            + "\"parameters\":[],\"isNative\":true,\"isGlobal\":false,"
            + "\"baseScript\":null,\"provenanceId\":\"fixture\",\"evidence\":\"Exact\"}}";
    }

    private static MemoryStream Compress(string json)
    {
        var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize,
                   leaveOpen: true))
            gzip.Write(Encoding.UTF8.GetBytes(json));
        output.Position = 0;
        return output;
    }

    private sealed class NonSeekableReadStream(Stream inner) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
        public override async ValueTask DisposeAsync() { await inner.DisposeAsync(); GC.SuppressFinalize(this); }
    }
}
