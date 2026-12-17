using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class PapyrusDocumentationHarvesterTests
{
    [Fact]
    public async Task EnrichesLocalAndStrictExternalSkseSymbolsWithCacheResume()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var writer = new PapyrusKnowledgeJsonWriter();
            var input = Path.Combine(directory, "input.json.gz");
            var output = Path.Combine(directory, "output.json.gz");
            await writer.WriteLibraryAtomicAsync(input, Library());
            var handler = new WikiHandler(throttleFirst: true);
            var harvester = new PapyrusDocumentationHarvester(new HttpClient(handler));
            var options = new PapyrusDocumentationHarvestOptions(input, output,
                Path.Combine(directory, "cache"), UserAgent: "NW-Test/1.0",
                ApiEndpoint: new Uri("https://example.test/api.php"),
                RequestInterval: TimeSpan.Zero);

            var first = await harvester.HarvestAsync(options);
            var getStage = first.Library.Entries.Single(value =>
                value.CanonicalName == "GetStage");
            var getPriority = first.Library.Entries.Single(value =>
                value.CanonicalName == "GetPriority");
            var mystery = first.Library.Entries.Single(value =>
                value.CanonicalName == "MysteryFunction");

            Assert.Equal(PapyrusKnowledgeEvidenceState.Exact,
                getStage.Declaration.Evidence);
            Assert.Contains(getStage.Documentation, value => value.Field == "description"
                && value.Values.Contains("Returns the quest stage."));
            Assert.Equal(PapyrusKnowledgeOrigin.ExternalLibrary, getPriority.Origin);
            Assert.Equal(PapyrusKnowledgeEvidenceState.Documented,
                getPriority.Declaration.Evidence);
            Assert.Equal(PapyrusRuntimeSourceKind.SkyrimScriptExtender,
                getPriority.RuntimeSource.Kind);
            Assert.Equal("Skyrim Script Extender (SKSE)",
                getPriority.RuntimeSource.DisplayLabel);
            Assert.NotEmpty(getPriority.RuntimeSource.Evidence!);
            Assert.Equal(PapyrusRuntimeSourceKind.UnknownOrUnverified,
                mystery.RuntimeSource.Kind);
            Assert.NotEqual(PapyrusRuntimeSourceKind.VanillaSkyrim,
                mystery.RuntimeSource.Kind);
            Assert.Equal(7, handler.Requests);
            Assert.Equal(1, first.Report.ThrottledRequests);
            Assert.All(handler.UserAgents, value => Assert.Contains("NW-Test/1.0", value));

            var secondHandler = new WikiHandler();
            var second = await new PapyrusDocumentationHarvester(new HttpClient(secondHandler))
                .HarvestAsync(options with { OutputLibraryPath = Path.Combine(directory, "second.json.gz") });
            Assert.Equal(0, secondHandler.Requests);
            Assert.Equal(3, second.Report.CachedPages);
            Assert.Equal(writer.WriteCompressedLibrary(first.Library),
                writer.WriteCompressedLibrary(second.Library));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void RejectsSkseEntryThatIsNotExplicitlyLabeled()
    {
        var entry = Entry("GetPriority", PapyrusKnowledgeOrigin.ExternalLibrary,
            PapyrusKnowledgeEvidenceState.Documented,
            new PapyrusRuntimeSource(PapyrusRuntimeSourceKind.SkyrimScriptExtender,
                "SKSE", "SKSE", null, ["SKSE Function"]));

        var exception = Assert.Throws<InvalidDataException>(() => new PapyrusKnowledgeLibrary(
            3, "SkyrimSE", [entry], Header(1, 0, 1)));

        Assert.Contains("explicitly labeled", exception.Message);
    }

    [Fact]
    public void CompressedV3RoundTripIsDeterministicAndLegacyV2RemainsReadable()
    {
        var writer = new PapyrusKnowledgeJsonWriter();
        var library = Library();
        Assert.Equal(writer.WriteCompressedLibrary(library),
            writer.WriteCompressedLibrary(library));
        Assert.Equal(3, writer.ReadLibrary(writer.WriteCompressedLibrary(library)).FormatVersion);

        var entry = Entry("GetStage", PapyrusKnowledgeOrigin.BaseApi,
            PapyrusKnowledgeEvidenceState.Exact,
            new PapyrusRuntimeSource(PapyrusRuntimeSourceKind.VanillaSkyrim, "Vanilla Skyrim"));
        var legacy = new PapyrusKnowledgeLibrary(2, "SkyrimSE", [entry],
            new PapyrusKnowledgeLibraryHeader("legacy", 1, "HASH", 1, 0));
        Assert.Equal(2, writer.ReadLibrary(writer.WriteLibrary(legacy)).FormatVersion);
    }

    [Fact]
    public async Task AccessDenialIsNotCachedAndCancellationLeavesNoOutput()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var input = Path.Combine(directory, "input.json.gz");
            var output = Path.Combine(directory, "output.json.gz");
            var cache = Path.Combine(directory, "cache");
            await new PapyrusKnowledgeJsonWriter().WriteLibraryAtomicAsync(input, Library());
            var denied = new PapyrusDocumentationHarvester(new HttpClient(
                new ConstantHandler(HttpStatusCode.Forbidden)));
            var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
                denied.HarvestAsync(new(input, output, cache,
                    UserAgent: "NW-Test/1.0", ApiEndpoint: new("https://example.test/api.php"),
                    RequestInterval: TimeSpan.Zero)));
            Assert.Contains("403", exception.Message);
            Assert.False(File.Exists(output));
            Assert.Empty(Directory.Exists(cache)
                ? Directory.EnumerateFiles(cache, "*.json") : []);

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                new PapyrusDocumentationHarvester().HarvestAsync(new(
                    input, output, cache), cancellationToken: cancellation.Token));
            Assert.False(File.Exists(output));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static PapyrusKnowledgeLibrary Library()
    {
        var entry = Entry("GetStage", PapyrusKnowledgeOrigin.BaseApi,
            PapyrusKnowledgeEvidenceState.Exact,
            new PapyrusRuntimeSource(PapyrusRuntimeSourceKind.VanillaSkyrim, "Vanilla Skyrim"));
        return new(3, "SkyrimSE", [entry], Header(1, 1, 0));
    }

    private static PapyrusKnowledgeLibraryHeader Header(int functions, int local,
        int external) => new("test-library", 1, "CATALOG", functions, 0, 0,
            local, external, 1);

    private static PapyrusKnowledgeEntry Entry(string name, PapyrusKnowledgeOrigin origin,
        PapyrusKnowledgeEvidenceState declarationEvidence,
        PapyrusRuntimeSource runtime) => new(
        $"skyrimse:quest.{name.ToLowerInvariant()}()", "SkyrimSE",
        PapyrusKnowledgeSymbolKind.Function, name, "Quest", [name], origin,
        new PapyrusKnowledgeDeclaration($"int Function {name}()", "int", [], true,
            false, "Form", "catalog", declarationEvidence),
        [], [], [], [], [],
        [new PapyrusKnowledgeFact("description", [], PapyrusKnowledgeEvidenceState.Unknown)],
        [new PapyrusKnowledgeProvenance("catalog", PapyrusKnowledgeSourceClass.StructuralCatalog,
            "catalog.json")], [], runtime);

    private sealed class WikiHandler : HttpMessageHandler
    {
        private readonly bool _throttleFirst;

        public WikiHandler(bool throttleFirst = false)
        {
            _throttleFirst = throttleFirst;
        }

        public int Requests { get; private set; }
        public List<string> UserAgents { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests++;
            UserAgents.Add(request.Headers.UserAgent.ToString());
            if (_throttleFirst && Requests == 1)
            {
                var throttled = new HttpResponseMessage((HttpStatusCode)429);
                throttled.Headers.RetryAfter = new(TimeSpan.Zero);
                return Task.FromResult(throttled);
            }
            var query = ParseQuery(request.RequestUri!.Query);
            string content;
            if (query.TryGetValue("meta", out var meta) && meta == "siteinfo")
            {
                content = """
                    {"query":{"general":{"sitename":"CK Wiki"},"rightsinfo":{"text":"Creative Commons Attribution Share Alike 4.0","url":"https://creativecommons.org/licenses/by-sa/4.0/"}}}
                    """;
            }
            else if (query.ContainsKey("titles"))
            {
                content = """
                    {"query":{"redirects":[{"from":"GetStage - Quest","to":"GetCurrentStageID - Quest"}],"pages":[{"title":"GetCurrentStageID - Quest"}]}}
                    """;
            }
            else if (query["action"] == "query")
            {
                content = """
                    {"query":{"categorymembers":[
                      {"title":"GetPriority - Quest"},
                      {"title":"MysteryFunction - Quest"}
                    ]}}
                    """;
            }
            else
            {
                var title = query["page"];
                var isSkse = title.StartsWith("GetPriority", StringComparison.Ordinal);
                var member = title.Split(" - ", StringSplitOptions.None)[0];
                var summary = isSkse
                    ? "Returns the quest priority. Skyrim Script Extender (SKSE) Function."
                    : "Returns the quest stage.";
                var html = $"<p>{summary}</p><h2>Syntax</h2><pre>int Function {member}() native</pre>"
                    + "<h2>Return Value</h2><p>The current integer value.</p>"
                    + (isSkse ? "<h2>Notes</h2><p>SKSE Member of Quest.</p>" : "");
                content = JsonSerializer.Serialize(new
                {
                    parse = new
                    {
                        title,
                        revid = 42,
                        text = html,
                        categories = isSkse
                            ? new[] { new { category = "SKSE Functions" } }
                            : Array.Empty<object>(),
                    },
                });
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(content, Encoding.UTF8, "application/json"),
            });
        }

        private static Dictionary<string, string> ParseQuery(string query) => query
            .TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Split('=', 2))
            .ToDictionary(value => Uri.UnescapeDataString(value[0]),
                value => Uri.UnescapeDataString(value[1]));
    }

    private sealed class ConstantHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(new HttpResponseMessage(status));
    }
}
