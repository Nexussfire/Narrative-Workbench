using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class PapyrusCatalogLoaderTests
{
    [Fact]
    public async Task LoadsCurrentScriptKeyedSchemaCaseInsensitively()
    {
        var path = TemporaryFile("""
            {
              "Quest": {
                "extends": "Form",
                "native": true,
                "functions": {
                  "SetStage(int)": {
                    "params": [{"type":"int","name":"stage","default":""}],
                    "signature":"bool Function SetStage(int stage)",
                    "returnType":"bool",
                    "native":true
                  }
                },
                "events": {},
                "properties": {}
              }
            }
            """);
        try
        {
            var result = await new PapyrusCatalogLoader().LoadAsync(path);

            Assert.Equal(PapyrusCatalogState.Loaded, result.State);
            Assert.True(result.Catalog!.TryGetScript("quest", out var script));
            Assert.Equal("Form", script!.BaseScript);
            Assert.True(script.Functions.TryGetValue("setstage", out var function));
            Assert.Equal("bool", function!.ReturnType);
            Assert.Equal("int", Assert.Single(function.Parameters).Type);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task MissingAndCorruptCatalogsAreReportedAndNeverRewritten()
    {
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        var loader = new PapyrusCatalogLoader();
        Assert.Equal(PapyrusCatalogState.Missing,
            (await loader.LoadAsync(missing)).State);

        var corrupt = TemporaryFile("{ broken");
        try
        {
            var before = await File.ReadAllBytesAsync(corrupt);
            var result = await loader.LoadAsync(corrupt);
            Assert.Equal(PapyrusCatalogState.Corrupt, result.State);
            Assert.Equal(before, await File.ReadAllBytesAsync(corrupt));
        }
        finally
        {
            File.Delete(corrupt);
        }
    }

    [Fact]
    public async Task HonorsCancellationAndInvalidatesCacheWhenFileChanges()
    {
        var path = TemporaryFile(Catalog("First"));
        try
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                new PapyrusCatalogLoader().LoadAsync(path, cancellation.Token));

            var loader = new PapyrusCatalogLoader();
            var first = await loader.LoadAsync(path);
            await File.WriteAllTextAsync(path, Catalog("SecondLonger"));
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(2));
            var second = await loader.LoadAsync(path);

            Assert.True(first.Catalog!.Scripts.ContainsKey("First"));
            Assert.True(second.Catalog!.Scripts.ContainsKey("SecondLonger"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task PreservesSameNameOverloadsWithoutChangingLegacyLookup()
    {
        var path = TemporaryFile("""
            {
              "Utility": {
                "extends": null, "native": true,
                "functions": {
                  "Choose(int)": {"params":[{"type":"int","name":"value"}],"signature":"int Function Choose(int value)","returnType":"int","native":true},
                  "Choose(string)": {"params":[{"type":"string","name":"value"}],"signature":"string Function Choose(string value)","returnType":"string","native":true}
                },
                "events": {}, "properties": {}
              }
            }
            """);
        try
        {
            var result = await new PapyrusCatalogLoader().LoadAsync(path);
            var script = result.Catalog!.Scripts["Utility"];

            Assert.Equal(2, script.FunctionDeclarations.Count);
            Assert.Equal(2, script.FindFunctions("choose").Count);
            Assert.True(script.Functions.ContainsKey("Choose"));
        }
        finally { File.Delete(path); }
    }

    private static string Catalog(string script) => $$"""
        { "{{script}}": { "extends":"Form", "native":false, "functions":{}, "events":{}, "properties":{} } }
        """;

    private static string TemporaryFile(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        File.WriteAllText(path, content);
        return path;
    }
}
