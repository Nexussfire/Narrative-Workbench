using System.Text.Json;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class PapyrusBaseApiKnowledgeTests
{
    [Fact]
    public async Task BuildsCompleteBaseScriptSurfaceWithStableNormalizedIdentities()
    {
        var catalog = await CreateCatalogAsync();
        try
        {
            var result = await BuildAsync(catalog);

            Assert.Equal(31, result.Library.Entries.Count);
            Assert.Equal(31, result.Library.Entries.Select(value => value.Identity)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(3, result.Library.FormatVersion);
            Assert.Equal("skyrimse-base-api", result.Library.Header?.LibraryId);
            Assert.Equal(30, result.Library.Header?.FunctionCount);
            Assert.Equal(1, result.Library.Header?.EventCount);
            Assert.Equal(30, result.Library.Entries.Count(value =>
                value.Provenance.Any(provenance => provenance.SourceClass
                    == PapyrusKnowledgeSourceClass.ManualCuration)));
            var removeAll = Entry(result, "ObjectReference.RemoveAllItems");
            Assert.Contains("RemoveAllItems(...)", removeAll.SourceSpellings);
            Assert.Equal(
                "skyrimse:objectreference.removeallitems(objectreference,bool,bool)",
                removeAll.Identity);
            Assert.All(result.Library.Entries, entry =>
                Assert.Contains(entry.Provenance, provenance =>
                    provenance.SourceClass
                        == PapyrusKnowledgeSourceClass.StructuralCatalog));
            Assert.Equal(PapyrusKnowledgeSymbolKind.Event,
                Entry(result, "Form.OnUpdate").SymbolKind);
            Assert.Equal("Form", Entry(result, "Quest.Start").Declaration.BaseScript);
            Assert.True(Entry(result, "Utility.Wait").Declaration.IsGlobal);
            Assert.Equal("true", Entry(result, "Actor.AddSpell").Declaration.Parameters
                .Single(value => value.Name == "abVerbose").DefaultValue);
        }
        finally
        {
            File.Delete(catalog);
        }
    }

    [Fact]
    public async Task PreservesCuratedEvidenceWithoutOverclaiming()
    {
        var catalog = await CreateCatalogAsync();
        try
        {
            var result = await BuildAsync(catalog);
            var setStage = Entry(result, "Quest.SetStage");
            Assert.Equal(PapyrusKnowledgeEvidenceState.Documented,
                Fact(setStage, "latentStatus").Evidence);
            Assert.Contains("MayExecuteStageFragments",
                Fact(setStage, "sideEffects").Values);
            Assert.Contains(setStage.Relationships, relationship =>
                relationship.Kind == PapyrusKnowledgeRelationshipKind.RelatedStateQuery);

            var isDone = Entry(result, "Quest.IsStageDone");
            Assert.Contains("not equivalent", Fact(isDone, "caveats").Values[0]);

            var rank = Entry(result, "Actor.SetRelationshipRank");
            var rankDomain = rank.ParameterSemantics.Single(value =>
                value.ParameterName.Equals("aiRank", StringComparison.OrdinalIgnoreCase))
                .ValueDomain;
            Assert.Equal(PapyrusKnowledgeEvidenceState.Curated, rankDomain.Evidence);
            Assert.Contains("-4=Archnemesis", rankDomain.Values);
            Assert.Contains("4=Lover", rankDomain.Values);

            var evaluate = Entry(result, "Actor.EvaluatePackage");
            Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
                Fact(evaluate, "latentStatus").Evidence);
            Assert.Contains(evaluate.UnresolvedFields,
                value => value.Field == "latentStatus");

            var wrapper = Entry(result, "Utility.HelperWrapper");
            Assert.False(wrapper.Declaration.IsNative);
            Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
                Fact(wrapper, "description").Evidence);
            Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
                Fact(wrapper, "sideEffects").Evidence);
            Assert.DoesNotContain(wrapper.Documentation,
                value => value.Values.Count > 0);
        }
        finally
        {
            File.Delete(catalog);
        }
    }

    [Fact]
    public async Task ConstructsTypedRelationshipsWithDistinctEvidence()
    {
        var catalog = await CreateCatalogAsync();
        try
        {
            var result = await BuildAsync(catalog);
            Assert.Contains(Entry(result, "Quest.GetStageDone").Relationships,
                value => value.Kind == PapyrusKnowledgeRelationshipKind.AliasOf
                    && value.Evidence == PapyrusKnowledgeEvidenceState.Documented);
            Assert.Contains(Entry(result, "ObjectReference.Enable").Relationships,
                value => value.Kind == PapyrusKnowledgeRelationshipKind.InverseOperation
                    && value.Evidence == PapyrusKnowledgeEvidenceState.Derived);
            Assert.Contains(Entry(result, "Form.RegisterForUpdate").Relationships,
                value => value.Kind == PapyrusKnowledgeRelationshipKind.RegistersEvent
                    && value.TargetIdentity.EndsWith("form.onupdate()", StringComparison.Ordinal));
            Assert.Contains(Entry(result, "Form.UnregisterForUpdate").Relationships,
                value => value.Kind == PapyrusKnowledgeRelationshipKind.CancelsEvent);
        }
        finally
        {
            File.Delete(catalog);
        }
    }

    [Fact]
    public async Task SerializationAndCoverageAreDeterministicAndHonest()
    {
        var catalog = await CreateCatalogAsync();
        try
        {
            var first = await BuildAsync(catalog);
            var second = await BuildAsync(catalog);
            var writer = new PapyrusKnowledgeJsonWriter();

            Assert.Equal(writer.WriteLibrary(first.Library),
                writer.WriteLibrary(second.Library));
            Assert.Equal(writer.WriteCoverage(first.Coverage),
                writer.WriteCoverage(second.Coverage));
            Assert.Equal(100, Coverage(first, "declaration").UsefulCoveragePercent);
            Assert.Equal(100, Coverage(first, "provenance").UsefulCoveragePercent);
            Assert.True(Coverage(first, "caveats").UsefulCoveragePercent < 80);
            Assert.True(Coverage(first, "relationships").UsefulCoveragePercent < 85);
            Assert.Contains("Symbols: 31", first.HumanReport);
            Assert.Contains("PSC wrapper functions", first.HumanReport);
        }
        finally
        {
            File.Delete(catalog);
        }
    }

    [Fact]
    public void ReaderAcceptsV1AndRejectsFutureOrCorruptLibraries()
    {
        var writer = new PapyrusKnowledgeJsonWriter();
        var v1 = new PapyrusKnowledgeLibrary(1, "SkyrimSE", []);
        Assert.Equal(1, writer.ReadLibrary(writer.WriteLibrary(v1)).FormatVersion);

        var future = System.Text.Encoding.UTF8.GetBytes(
            "{\"formatVersion\":4,\"gameProfile\":\"SkyrimSE\",\"entries\":[]}");
        var unsupported = Assert.Throws<InvalidDataException>(() =>
            writer.ReadLibrary(future));
        Assert.Contains("version 4", unsupported.Message);
        Assert.Throws<InvalidDataException>(() =>
            writer.ReadLibrary("{"u8));
        Assert.Throws<InvalidDataException>(() =>
            new PapyrusKnowledgeLibrary(2, "SkyrimSE", []));
    }

    [Fact]
    public async Task HeaderUsesCatalogFingerprintAndAtomicWriterHonorsCancellation()
    {
        var catalog = await CreateCatalogAsync();
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var result = await BuildAsync(catalog);
            var expectedHash = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(
                    await File.ReadAllBytesAsync(catalog)));
            Assert.Equal(expectedHash, result.Library.Header?.SourceCatalogSha256);
            PapyrusKnowledgeLibraryValidator.ValidateCatalogFingerprint(
                result.Library, expectedHash.ToLowerInvariant());
            Assert.Throws<InvalidDataException>(() =>
                PapyrusKnowledgeLibraryValidator.ValidateCatalogFingerprint(
                    result.Library, "WRONG"));

            await new PapyrusKnowledgeJsonWriter().WriteBaseApiAsync(result, directory);
            var libraryPath = Path.Combine(directory, "skyrim-base-api-v1.json");
            Assert.True(File.Exists(libraryPath));
            var roundTrip = new PapyrusKnowledgeJsonWriter().ReadLibrary(
                await File.ReadAllBytesAsync(libraryPath));
            Assert.Equal(result.Library.Header, roundTrip.Header);
            Assert.Equal(result.Library.Entries.Select(value => value.Identity),
                roundTrip.Entries.Select(value => value.Identity));
            Assert.Empty(Directory.EnumerateFiles(directory, "*.tmp"));

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                new PapyrusKnowledgeJsonWriter().WriteBaseApiAsync(
                    result, Path.Combine(directory, "cancelled"), cancellation.Token));
            Assert.Empty(Directory.Exists(Path.Combine(directory, "cancelled"))
                ? Directory.EnumerateFiles(Path.Combine(directory, "cancelled"), "*.tmp")
                : []);
        }
        finally
        {
            File.Delete(catalog);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task SelectionExpectationsRejectUnexpectedCatalogSurface()
    {
        var catalog = await CreateCatalogAsync();
        try
        {
            var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
                new PapyrusBaseApiKnowledgeBuilder().BuildAsync(catalog,
                    new PapyrusBaseApiBuildExpectations(5, 29, 1, 30)));
            Assert.Contains("approved Skyrim Base API surface", exception.Message);
        }
        finally { File.Delete(catalog); }
    }

    [Fact]
    public async Task DuplicateIdentitiesAndCancellationAreRejected()
    {
        var catalog = await CreateCatalogAsync();
        try
        {
            var result = await BuildAsync(catalog);
            var entry = result.Library.Entries[0];
            Assert.Throws<InvalidDataException>(() =>
                new PapyrusKnowledgeLibrary(1, "SkyrimSE", [entry, entry]));

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                new PapyrusBaseApiKnowledgeBuilder().BuildAsync(catalog,
                    new PapyrusBaseApiBuildExpectations(5, 30, 1, 31),
                    cancellation.Token));
        }
        finally { File.Delete(catalog); }
    }

    private static PapyrusKnowledgeEntry Entry(
        PapyrusBaseApiKnowledgeBuildResult result,
        string ownerAndName) => result.Library.Entries.Single(value =>
            string.Equals($"{value.Owner}.{value.CanonicalName}", ownerAndName,
                StringComparison.OrdinalIgnoreCase));

    private static PapyrusKnowledgeFact Fact(
        PapyrusKnowledgeEntry entry,
        string field) => entry.AllFacts().First(value => value.Field == field);

    private static PapyrusKnowledgeCoverageField Coverage(
        PapyrusBaseApiKnowledgeBuildResult result,
        string field) => result.Coverage.Aggregate.Single(value => value.Field == field);

    private static Task<PapyrusBaseApiKnowledgeBuildResult> BuildAsync(string catalog) =>
        new PapyrusBaseApiKnowledgeBuilder().BuildAsync(catalog,
            new PapyrusBaseApiBuildExpectations(5, 30, 1, 31));

    private static async Task<string> CreateCatalogAsync()
    {
        var scripts = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        AddScript("Quest", "Form",
        [
            Fn("SetStage", "bool", P("int", "aiStage")), Fn("GetStage", "int"),
            Fn("GetCurrentStageID", "int"), Fn("IsStageDone", "bool", P("int", "aiStage")),
            Fn("GetStageDone", "bool", P("int", "aiStage")),
            Fn("SetObjectiveDisplayed", "void", P("int", "aiObjective"), P("bool", "abDisplayed", "true"), P("bool", "abForce", "false")),
            Fn("IsObjectiveDisplayed", "bool", P("int", "aiObjective")),
            Fn("SetObjectiveCompleted", "void", P("int", "aiObjective"), P("bool", "abCompleted", "true")),
            Fn("IsObjectiveCompleted", "bool", P("int", "aiObjective")), Fn("Start", "bool"),
        ]);
        AddScript("Actor", "ObjectReference",
        [
            Fn("SetRelationshipRank", "void", P("Actor", "akOther"), P("int", "aiRank")),
            Fn("GetRelationshipRank", "int", P("Actor", "akOther")),
            Fn("SetFactionRank", "void", P("Faction", "akFaction"), P("int", "aiRank")),
            Fn("AddSpell", "bool", P("Spell", "akSpell"), P("bool", "abVerbose", "true")),
            Fn("EvaluatePackage", "void"), Fn("Kill", "void", P("Actor", "akKiller", "None")),
            Fn("Resurrect", "void"),
        ]);
        AddScript("ObjectReference", "Form",
        [
            Fn("AddItem", "void", P("Form", "akItemToAdd"), P("int", "aiCount", "1"), P("bool", "abSilent", "false")),
            Fn("RemoveItem", "void", P("Form", "akItemToRemove"), P("int", "aiCount", "1"), P("bool", "abSilent", "false"), P("ObjectReference", "akOtherContainer", "None")),
            Fn("GetItemCount", "int", P("Form", "akItem")),
            Fn("RemoveAllItems", "void", P("ObjectReference", "akTransferTo", "None"), P("bool", "abKeepOwnership", "false"), P("bool", "abRemoveQuestItems", "false")),
            Fn("Enable", "void", P("bool", "abFadeIn", "false")), Fn("Disable", "void", P("bool", "abFadeOut", "false")),
            Fn("MoveTo", "void", P("ObjectReference", "akTarget"), P("float", "afXOffset", "0.0"), P("float", "afYOffset", "0.0"), P("float", "afZOffset", "0.0"), P("bool", "abMatchRotation", "true")),
        ]);
        AddScript("Utility", null,
        [Fn("Wait", "void", P("float", "afSeconds"), true),
         Fn("WaitGameTime", "void", P("float", "afHours"), true),
         Fn("WaitMenuMode", "void", P("float", "afSeconds"), true),
         Wrapper("HelperWrapper", "int")]);
        AddScript("Form", null,
        [Fn("RegisterForUpdate", "void", P("float", "afInterval")), Fn("UnregisterForUpdate", "void")],
        [Fn("OnUpdate", null, isEvent: true)]);

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(scripts,
            new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            }));
        return path;

        void AddScript(string name, string? extends, IEnumerable<Callable> functions,
            IEnumerable<Callable>? events = null) => scripts[name] = new
        {
            extends,
            native = false,
            functions = functions.ToDictionary(value => value.Key, value => value.Value),
            events = (events ?? []).ToDictionary(value => value.Key, value => value.Value),
            properties = new { },
        };
    }

    private static Callable Fn(string name, string? returns,
        Parameter? parameter = null, bool global = false, bool isEvent = false) =>
        Fn(name, returns, parameter is null ? [] : [parameter], global, isEvent);

    private static Callable Fn(string name, string? returns,
        Parameter parameter1, Parameter parameter2, bool global = false) =>
        Fn(name, returns, [parameter1, parameter2], global, false);

    private static Callable Fn(string name, string? returns,
        Parameter parameter1, Parameter parameter2, Parameter parameter3) =>
        Fn(name, returns, [parameter1, parameter2, parameter3], false, false);

    private static Callable Fn(string name, string? returns,
        Parameter parameter1, Parameter parameter2, Parameter parameter3,
        Parameter parameter4) => Fn(name, returns,
            [parameter1, parameter2, parameter3, parameter4], false, false);

    private static Callable Fn(string name, string? returns,
        Parameter parameter1, Parameter parameter2, Parameter parameter3,
        Parameter parameter4, Parameter parameter5) => Fn(name, returns,
            [parameter1, parameter2, parameter3, parameter4, parameter5], false, false);

    private static Callable Fn(string name, string? returns,
        IReadOnlyList<Parameter> parameters, bool global, bool isEvent)
    {
        var signature = isEvent
            ? $"Event {name}()"
            : $"{returns} Function {name}("
              + string.Join(", ", parameters.Select(value => $"{value.Type} {value.Name}")) + ")";
        var key = name + "(" + string.Join(',', parameters.Select(value => value.Type)) + ")";
        return new Callable(key, new
        {
            returns,
            @params = parameters,
            signature,
            native = !isEvent,
            global,
            description = "",
        });
    }

    private static Callable Wrapper(string name, string? returns)
    {
        var callable = Fn(name, returns);
        var value = new
        {
            returns,
            @params = Array.Empty<Parameter>(),
            signature = $"{returns} Function {name}()",
            native = false,
            global = false,
            description = "",
        };
        return new Callable(callable.Key, value);
    }

    private static Parameter P(string type, string name, string? @default = "") =>
        new(type, name, @default);

    private sealed record Parameter(string Type, string Name, string? Default);
    private sealed record Callable(string Key, object Value);
}
