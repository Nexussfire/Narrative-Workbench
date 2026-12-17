using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimPapyrusSourceObservationScannerTests
{
    [Fact]
    public async Task PreservesCallsArgumentsControlFlowAndRepeatedOccurrences()
    {
        var directory = TemporaryDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Sample.psc"), """
                Scriptname Sample extends Quest
                Actor Property Speaker Auto
                Function Run()
                  If Speaker != None
                    Speaker.SetRelationshipRank(Game.GetPlayer(), 1)
                    Speaker.SetRelationshipRank(Game.GetPlayer(), 1)
                  EndIf
                EndFunction
                """);
            var result = await new SkyrimPapyrusSourceObservationScanner().ScanAsync(
                directory, "PLUGIN-HASH", Catalog());
            var calls = result.Observations.Where(value =>
                value.Kind == SkyrimPapyrusSourceObservationKind.Call).ToArray();

            Assert.Equal(4, calls.Length);
            var relationshipCalls = calls.Where(value =>
                value.Symbol?.NormalizedIdentity.Contains(
                    ".setrelationshiprank(", StringComparison.Ordinal) == true).ToArray();
            Assert.Equal(2, relationshipCalls.Length);
            Assert.Equal(2, relationshipCalls.Select(value => value.Id).Distinct().Count());
            Assert.All(relationshipCalls, value =>
            {
                Assert.Equal(2, value.Arguments.Count);
                Assert.NotEmpty(value.ControlFlow);
                Assert.Equal("Actor", value.ReceiverType);
                Assert.Equal(SkyrimNwMapResolutionState.Resolved,
                    value.ReceiverResolution);
            });
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task FingerprintAndIdsAreDeterministicAndChangeWithSource()
    {
        var directory = TemporaryDirectory();
        var path = Path.Combine(directory, "Sample.psc");
        try
        {
            await File.WriteAllTextAsync(path,
                "Scriptname Sample extends Quest\nFunction Run()\nStop()\nEndFunction");
            var scanner = new SkyrimPapyrusSourceObservationScanner();
            var first = await scanner.ScanAsync(directory, "PLUGIN-HASH", Catalog());
            var second = await scanner.ScanAsync(directory, "PLUGIN-HASH", Catalog());
            Assert.Equal(first.CorpusSha256, second.CorpusSha256);
            Assert.Equal(first.Observations.Select(value => value.Id),
                second.Observations.Select(value => value.Id));

            await File.AppendAllTextAsync(path, "\n; changed");
            var changed = await scanner.ScanAsync(directory, "PLUGIN-HASH", Catalog());
            Assert.NotEqual(first.CorpusSha256, changed.CorpusSha256);
            Assert.NotEqual(first.Observations[0].Id, changed.Observations[0].Id);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task LinksExactVmadScriptAndFragmentEvidence()
    {
        var directory = TemporaryDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Sample.psc"), """
                Scriptname Sample extends Quest
                Function Fragment_0()
                EndFunction
                """);
            var structural = new[]
            {
                Observation("vmad-script", SkyrimPapyrusObservationKind.ScriptAttachment,
                    "Sample", "skyrimse:sample"),
                Observation("vmad-fragment", SkyrimPapyrusObservationKind.FragmentAttachment,
                    "Sample.Fragment_0", "skyrimse:sample.fragment_0()"),
            };
            var result = await new SkyrimPapyrusSourceObservationScanner().ScanAsync(
                directory, "PLUGIN-HASH", Catalog(), structural);

            Assert.Contains(result.Relationships, value => value.Kind ==
                SkyrimPapyrusRelationshipKind.StructuralAttachmentMatchesSourceScript);
            Assert.Contains(result.Relationships, value => value.Kind ==
                SkyrimPapyrusRelationshipKind.StructuralFragmentMatchesSourceCallable);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task MalformedFileIsAccountedForWithoutStoppingOtherFiles()
    {
        var directory = TemporaryDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Good.psc"),
                "Scriptname Good extends Quest\nFunction Run() native");
            await File.WriteAllTextAsync(Path.Combine(directory, "Bad.psc"),
                "Scriptname Bad\nFunction Broken(\nIf (");
            var result = await new SkyrimPapyrusSourceObservationScanner().ScanAsync(
                directory, "PLUGIN-HASH", Catalog());

            Assert.Equal(2, result.FileCount);
            Assert.Equal(2, result.Observations.Count(value =>
                value.Kind == SkyrimPapyrusSourceObservationKind.Script));
            Assert.Contains(result.Diagnostics, value => value.Code.StartsWith("PAPPARSE"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task IncompatibleCallArityDoesNotResolveToCatalogApi()
    {
        var directory = TemporaryDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Sample.psc"), """
                Scriptname Sample extends Quest
                Actor Property Speaker Auto
                Function Run()
                  Speaker.EvaluatePackage(Game.GetPlayer())
                EndFunction
                """);
            var result = await new SkyrimPapyrusSourceObservationScanner().ScanAsync(
                directory, "PLUGIN-HASH", Catalog());
            var call = result.Observations.Single(value =>
                value.Kind == SkyrimPapyrusSourceObservationKind.Call
                && value.DisplayExpression?.Contains("EvaluatePackage") == true);

            Assert.Equal(SkyrimNwMapResolutionState.Unresolved,
                call.Symbol?.CatalogResolution);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task ResolvesDirectEventDeclarationWithoutCreatingSourceCall()
    {
        var directory = TemporaryDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Form.psc"), """
                Scriptname Form Hidden
                Event OnUpdate()
                EndEvent
                """);
            var catalog = new PapyrusCatalog([
                new PapyrusCatalogScript("Form", null, true, [],
                    [new("OnUpdate", "Event OnUpdate()", null, false)], []),
            ]);

            var result = await new SkyrimPapyrusSourceObservationScanner().ScanAsync(
                directory, "PLUGIN-HASH", catalog);
            var declaration = result.Observations.Single(value =>
                value.Kind == SkyrimPapyrusSourceObservationKind.Event);

            Assert.Equal("skyrimse:form.onupdate()",
                declaration.Symbol?.NormalizedIdentity);
            Assert.Equal(SkyrimNwMapResolutionState.Resolved,
                declaration.Symbol?.CatalogResolution);
            Assert.Equal(1, declaration.Symbol?.CatalogMatchCount);
            Assert.DoesNotContain(result.Observations, value =>
                value.Kind == SkyrimPapyrusSourceObservationKind.Call);
            Assert.Contains(result.Relationships, value => value.Kind ==
                SkyrimPapyrusRelationshipKind.SourceDeclarationResolvesCatalogSymbol
                && value.SourceObservationId == declaration.Id
                && value.TargetIdentity == "skyrimse:form.onupdate()");
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task ResolvesCallableKindAndParameterTypesCaseInsensitively()
    {
        var directory = TemporaryDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Sample.psc"), """
                Scriptname sample
                Event OnTracked(STRING Label, Int Value)
                EndEvent
                Bool Function TryValue(INT Value)
                  Return True
                EndFunction
                """);
            var catalog = new PapyrusCatalog([
                new PapyrusCatalogScript("Sample", null, false,
                    [new("TRYVALUE", "Bool Function TryValue(Int Value)", "Bool",
                        false, [new("Value", "int", null)])],
                    [new("ONTRACKED", "Event OnTracked(String Label, Int Value)",
                        null, false, [new("Label", "string", null),
                            new("Value", "int", null)])], []),
            ]);

            var result = await new SkyrimPapyrusSourceObservationScanner().ScanAsync(
                directory, "PLUGIN-HASH", catalog);
            var declarations = result.Observations.Where(value => value.Kind is
                SkyrimPapyrusSourceObservationKind.Function or
                SkyrimPapyrusSourceObservationKind.Event).ToArray();

            Assert.Equal(2, declarations.Length);
            Assert.All(declarations, value => Assert.Equal(
                SkyrimNwMapResolutionState.Resolved,
                value.Symbol?.CatalogResolution));
            Assert.Contains(declarations, value => value.Symbol?.NormalizedIdentity
                == "skyrimse:sample.ontracked(string,int)");
            Assert.Contains(declarations, value => value.Symbol?.NormalizedIdentity
                == "skyrimse:sample.tryvalue(int)");
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task PreservesMismatchedAndCustomDeclarationsAsUnresolved()
    {
        var directory = TemporaryDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Sample.psc"), """
                Scriptname Sample
                Event OnTracked(Float Value)
                EndEvent
                Event CustomEvent()
                EndEvent
                """);
            var catalog = new PapyrusCatalog([
                new PapyrusCatalogScript("Sample", null, false, [],
                    [new("OnTracked", "Event OnTracked(Int Value)", null, false,
                        [new("Value", "Int", null)])], []),
            ]);

            var result = await new SkyrimPapyrusSourceObservationScanner().ScanAsync(
                directory, "PLUGIN-HASH", catalog);
            var declarations = result.Observations.Where(value =>
                value.Kind == SkyrimPapyrusSourceObservationKind.Event).ToArray();

            Assert.Equal(2, declarations.Length);
            Assert.All(declarations, value => Assert.Equal(
                SkyrimNwMapResolutionState.Unresolved,
                value.Symbol?.CatalogResolution));
            Assert.Contains(result.Diagnostics, value =>
                value.Code == "PSC_DECLARATION_SIGNATURE_MISMATCH");
            Assert.Contains(result.Diagnostics, value =>
                value.Code == "PSC_DECLARATION_CATALOG_UNRESOLVED");
            Assert.DoesNotContain(result.Relationships, value => value.Kind ==
                SkyrimPapyrusRelationshipKind.SourceDeclarationResolvesCatalogSymbol);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void ScannerSemanticsVersionChangesSourceIdentityUniverse()
    {
        Assert.Equal(3, SkyrimNwMapFormat.ScannerSemanticsVersion);
        var prior = SkyrimNwMapIdentity.CreateSourceObservationId(
            "PLUGIN", 2, "FILE", "skyrimse:form", 1, 10,
            "skyrimse:form.onupdate()");
        var current = SkyrimNwMapIdentity.CreateSourceObservationId(
            "PLUGIN", SkyrimNwMapFormat.ScannerSemanticsVersion, "FILE",
            "skyrimse:form", 1, 10, "skyrimse:form.onupdate()");
        Assert.NotEqual(prior, current);
    }

    private static PapyrusCatalog Catalog() => new([
        new PapyrusCatalogScript("Quest", null, true,
            [new("Stop", "Function Stop()", null, true)], [], []),
        new PapyrusCatalogScript("Actor", null, true,
            [new("SetRelationshipRank",
                "Function SetRelationshipRank(Actor akOther, int aiRank)", null,
                true, [new("akOther", "Actor", null), new("aiRank", "Int", null)]),
             new("EvaluatePackage", "Function EvaluatePackage()", null, true)],
            [], []),
        new PapyrusCatalogScript("Game", null, true,
            [new("GetPlayer", "Actor Function GetPlayer()", "Actor", true,
                isGlobal: true)], [], []),
    ]);

    private static SkyrimPapyrusObservation Observation(string id,
        SkyrimPapyrusObservationKind kind, string spelling, string identity) => new(
            id, kind, "owner", "Quest", "path", 0,
            new(spelling, identity, SkyrimNwMapResolutionState.Resolved),
            null, null, null, SkyrimNwMapResolutionState.NotApplicable);

    private static string TemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
