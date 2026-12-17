using System.Security.Cryptography;
using System.Text;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimPapyrusSourceAnalysisTests
{
    [Fact]
    public async Task ResolvesLocalInheritedCatalogAndUnresolvedCalls()
    {
        var catalog = TemporaryCatalog("""
            {
              "Quest": {
                "extends":"Form", "native":false,
                "functions":{"SetStage(int)":{"signature":"bool Function SetStage(int stage)","returnType":"bool","native":true,"params":[{"name":"stage","type":"int"}]}},
                "events":{}, "properties":{}
              },
              "Game": {
                "extends":"Form", "native":true,
                "functions":{"GetPlayer()":{"signature":"Actor Function GetPlayer() Global","returnType":"Actor","native":true,"params":[]}},
                "events":{}, "properties":{}
              }
            }
            """);
        const string source = """
            Scriptname Analysis extends Quest
            Function LocalWork()
            EndFunction
            Function Fragment_0()
              LocalWork()
              SetStage(10)
              Game.GetPlayer()
              MissingCall()
            EndFunction
            """;
        try
        {
            var result = await new SkyrimPapyrusSourceAnalysisService(catalog)
                .AnalyzeAsync(
                    "Analysis",
                    source,
                    Hash(source),
                    "Fragment_0");

            Assert.Equal(SkyrimPapyrusAnalysisCompleteness.Partial,
                result.Completeness);
            Assert.Contains(result.Calls, value =>
                value.CallableName == "LocalWork"
                && value.ResolutionState == SkyrimPapyrusReferenceState.Local);
            Assert.Contains(result.Calls, value =>
                value.CallableName == "SetStage"
                && value.ResolutionState == SkyrimPapyrusReferenceState.Inherited);
            Assert.Contains(result.Calls, value =>
                value.CallableName == "GetPlayer"
                && value.ResolutionState == SkyrimPapyrusReferenceState.CatalogResolved
                && value.KnowledgeIdentity == "skyrimse:game.getplayer()");
            Assert.Contains(result.Calls, value =>
                value.CallableName == "MissingCall"
                && value.ResolutionState == SkyrimPapyrusReferenceState.Unresolved);
            Assert.True(result.FragmentMatch?.IsMatched);
            Assert.Equal(4, result.FragmentMatch?.Line);
            Assert.Contains(result.Diagnostics, value => value.Contains(
                "does not prove runtime execution",
                StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(catalog);
        }
    }

    [Fact]
    public async Task MissingCatalogStillReturnsSyntaxAndUnavailableReferences()
    {
        const string source = "Scriptname Analysis extends Quest\nFunction Fragment_0()\nSetStage(10)\nEndFunction";
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");

        var result = await new SkyrimPapyrusSourceAnalysisService(missing)
            .AnalyzeAsync("Analysis", source, Hash(source), isDraftText: true);

        Assert.Equal(SkyrimPapyrusAnalysisCompleteness.CatalogUnavailable,
            result.Completeness);
        Assert.Equal("PluginBench draft text", result.SourceKind);
        Assert.Contains(result.Declarations, value =>
            value.Kind == "Function" && value.Name == "Fragment_0");
        Assert.Equal(SkyrimPapyrusReferenceState.CatalogUnavailable,
            Assert.Single(result.Calls).ResolutionState);
    }

    [Fact]
    public async Task ResolvesCallsThroughParameterAndLocalVariableTypes()
    {
        var catalog = TemporaryCatalog("""
            {
              "Actor": {
                "extends":"ObjectReference", "native":true,
                "functions":{"SetRelationshipRank(Actor,int)":{"signature":"Function SetRelationshipRank(Actor other, int rank)","returnType":"","native":true,"params":[{"name":"other","type":"Actor"},{"name":"rank","type":"int"}]}},
                "events":{}, "properties":{}
              }
            }
            """);
        const string source = """
            Scriptname Analysis
            Function Work(Actor participant)
              Actor localActor = participant
              participant.SetRelationshipRank(localActor, 1)
              localActor.SetRelationshipRank(participant, 1)
            EndFunction
            """;
        try
        {
            var result = await new SkyrimPapyrusSourceAnalysisService(catalog)
                .AnalyzeAsync("Analysis", source, Hash(source));

            Assert.Equal(2, result.Calls.Count);
            Assert.All(result.Calls, call =>
                Assert.Equal(
                    SkyrimPapyrusReferenceState.CatalogResolved,
                    call.ResolutionState));
            Assert.All(result.Calls, call => Assert.Equal("Actor", call.OwningType));
        }
        finally
        {
            File.Delete(catalog);
        }
    }

    [Fact]
    public async Task ResolvesCompatibleOverloadsToExactKnowledgeIdentities()
    {
        var catalog = TemporaryCatalog("""
            {
              "Overloads": {
                "native":false,
                "functions":{
                  "Choose(int)":{"signature":"Function Choose(int value)","params":[{"name":"value","type":"int"}]},
                  "Choose(string)":{"signature":"Function Choose(string value)","params":[{"name":"value","type":"string"}]}
                },
                "events":{}, "properties":{}
              }
            }
            """);
        const string source = """
            Scriptname Analysis
            Function Work(Overloads choices)
              choices.Choose(1)
              choices.Choose("one")
            EndFunction
            """;
        try
        {
            var result = await new SkyrimPapyrusSourceAnalysisService(catalog)
                .AnalyzeAsync("Analysis", source, Hash(source));

            Assert.Equal([
                "skyrimse:overloads.choose(int)",
                "skyrimse:overloads.choose(string)"],
                result.Calls.Select(value => value.KnowledgeIdentity));
            Assert.All(result.Calls, value => Assert.Equal(
                SkyrimPapyrusReferenceState.CatalogResolved, value.ResolutionState));
        }
        finally { File.Delete(catalog); }
    }

    [Fact]
    public async Task StateOwnershipDoesNotLeakToGlobalDeclarations()
    {
        var catalog = TemporaryCatalog("{}");
        const string source = """
            Scriptname Analysis
            State Waiting
              Event OnBeginState()
              EndEvent
            EndState
            Function GlobalWork()
            EndFunction
            """;
        try
        {
            var result = await new SkyrimPapyrusSourceAnalysisService(catalog)
                .AnalyzeAsync("Analysis", source, Hash(source));

            Assert.Equal("Waiting", result.Declarations.Single(value =>
                value.Name == "OnBeginState").StateName);
            Assert.Null(result.Declarations.Single(value =>
                value.Name == "GlobalWork").StateName);
        }
        finally
        {
            File.Delete(catalog);
        }
    }

    [Fact]
    public async Task CancellationIsHonoredBeforeAnalysis()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new SkyrimPapyrusSourceAnalysisService().AnalyzeAsync(
                "Test",
                "Scriptname Test extends Quest",
                "HASH",
                cancellationToken: cancellation.Token));
    }

    private static string Hash(string value) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string TemporaryCatalog(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        File.WriteAllText(path, content);
        return path;
    }
}
