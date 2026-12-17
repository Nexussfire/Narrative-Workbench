using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class PapyrusKnowledgeDefinitionSynthesizerTests
{
    [Fact]
    public void PreservesDocumentedDefinitionAndClassifiesStructuralAndConflictingEntries()
    {
        var documented = Entry("quest", "GetStage", PapyrusKnowledgeSymbolKind.Function,
            documentation: [Fact("description", "Returns the quest stage.",
                PapyrusKnowledgeEvidenceState.Documented)]);
        var structural = Entry("actor", "DoWork", PapyrusKnowledgeSymbolKind.Function);
        var conflict = Entry("objectreference", "MoveTo",
            PapyrusKnowledgeSymbolKind.Function,
            semantics: [Fact("behavior", "Conflicting behavior evidence.",
                PapyrusKnowledgeEvidenceState.Conflict)]);
        var result = Synthesize([documented, structural, conflict], Map());

        AssertDefinition(result.Library, documented.Identity,
            "Returns the quest stage.", PapyrusKnowledgeDefinitionCompleteness.Full);
        AssertDefinition(result.Library, structural.Identity,
            "actor.DoWork is a PSC-defined Papyrus function",
            PapyrusKnowledgeDefinitionCompleteness.StructuralOnly);
        AssertDefinition(result.Library, conflict.Identity,
            "objectreference.MoveTo is a PSC-defined Papyrus function",
            PapyrusKnowledgeDefinitionCompleteness.Conflict);
    }

    [Fact]
    public void PscStructureAndObservedCallsProducePartialEvidenceWithoutRuntimeClaims()
    {
        var entry = Entry("quest", "Advance", PapyrusKnowledgeSymbolKind.Function);
        var declaration = Source("decl", SkyrimPapyrusSourceObservationKind.Function,
            entry.Identity, callable: "Advance");
        var statement = Source("stmt", SkyrimPapyrusSourceObservationKind.Statement,
            null, statement: "ReturnStatement");
        var call = Source("call", SkyrimPapyrusSourceObservationKind.Call,
            "skyrimse:quest.setstage(int)", expression: "SetStage(10)");
        var map = Map([declaration, statement, call], [
            Relationship("r1", SkyrimPapyrusRelationshipKind.SourceCallableContainsStatement,
                declaration.Id, statement.Id),
            Relationship("r2", SkyrimPapyrusRelationshipKind.SourceStatementContainsCall,
                statement.Id, call.Id),
        ]);

        var result = Synthesize([entry], map);
        var actual = Assert.Single(result.Library.Entries);

        Assert.Equal(PapyrusKnowledgeDefinitionCompleteness.Partial,
            Completeness(actual));
        var behavior = Assert.Single(actual.Documentation,
            value => value.Field == "sourceBehaviorSummary").Values.Single();
        Assert.Contains("Lexical structure does not prove runtime execution", behavior);
        Assert.DoesNotContain("will execute", behavior, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PrefixAndProvenRelationshipFragmentsAreExcludedWithoutProse()
    {
        var prefix = Entry("QF_TestQuest_01000001", "Fragment_0",
            PapyrusKnowledgeSymbolKind.Function);
        var related = Entry("CustomQuestScript", "Fragment_1",
            PapyrusKnowledgeSymbolKind.Function);
        var declaration = Source("fragment", SkyrimPapyrusSourceObservationKind.Function,
            related.Identity, callable: "Fragment_1");
        var attachment = new SkyrimPapyrusObservation("attachment",
            SkyrimPapyrusObservationKind.FragmentAttachment, "owner", "Quest",
            "fragments/0", 0, null, null, null, null,
            SkyrimNwMapResolutionState.NotApplicable);
        var map = Map([declaration], [new SkyrimPapyrusRelationship("match",
            SkyrimPapyrusRelationshipKind.StructuralFragmentMatchesSourceCallable,
            attachment.Id, declaration.Id, null)], [attachment]);

        var result = Synthesize([prefix, related], map);

        Assert.All(result.Library.Entries, value =>
        {
            Assert.Equal(PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment,
                Completeness(value));
            Assert.DoesNotContain(value.Documentation,
                fact => fact.Field == "definitionSummary");
        });
        Assert.Equal(2, result.Report.FragmentCount);
    }

    [Fact]
    public void SynthesisIsIdempotentAndKeepsSkseRequirementVisible()
    {
        var entry = Entry("quest", "GetPriority", PapyrusKnowledgeSymbolKind.Function,
            runtime: new(PapyrusRuntimeSourceKind.SkyrimScriptExtender,
                "Skyrim Script Extender (SKSE)", "SKSE", null, ["CK Wiki"]));
        var first = Synthesize([entry], Map());
        var second = new PapyrusKnowledgeDefinitionSynthesizer().Synthesize(
            first.Library, Map(), "MAPHASH");
        var actual = Assert.Single(second.Library.Entries);

        Assert.Single(actual.Documentation, value => value.Field == "definitionSummary");
        Assert.Single(actual.Documentation, value => value.Field == "definitionCompleteness");
        Assert.Contains("Skyrim Script Extender (SKSE)",
            Assert.Single(actual.Documentation,
                value => value.Field == "definitionSummary").Values.Single());
        Assert.Single(actual.Provenance,
            value => value.Id.StartsWith("synthesis:v", StringComparison.Ordinal));
    }

    [Fact]
    public void RejectsMismatchedCatalogAndInsufficientSourceEvidence()
    {
        var library = Library([Entry("quest", "Test", PapyrusKnowledgeSymbolKind.Function)]);
        var mismatch = Map(catalog: "OTHER");
        Assert.Contains("catalog fingerprint", Assert.Throws<InvalidDataException>(() =>
            new PapyrusKnowledgeDefinitionSynthesizer().Synthesize(
                library, mismatch, "MAPHASH")).Message);

        var old = Map(scanner: 2);
        Assert.Contains("scanner semantics 3", Assert.Throws<InvalidDataException>(() =>
            new PapyrusKnowledgeDefinitionSynthesizer().Synthesize(
                library, old, "MAPHASH")).Message);
    }

    [Fact]
    public void SynthesisIsDeterministicAndHonorsCancellation()
    {
        var library = Library([Entry("quest", "Test",
            PapyrusKnowledgeSymbolKind.Function)]);
        var map = Map();
        var synthesizer = new PapyrusKnowledgeDefinitionSynthesizer();
        var writer = new PapyrusKnowledgeJsonWriter();

        var first = synthesizer.Synthesize(library, map, "MAPHASH");
        var second = synthesizer.Synthesize(first.Library, map, "MAPHASH");
        Assert.Equal(writer.WriteCompressedLibrary(first.Library),
            writer.WriteCompressedLibrary(second.Library));

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => synthesizer.Synthesize(
            library, map, "MAPHASH", cancellation.Token));
    }

    private static PapyrusKnowledgeDefinitionSynthesisResult Synthesize(
        IReadOnlyList<PapyrusKnowledgeEntry> entries, SkyrimNwMapDocument map) =>
        new PapyrusKnowledgeDefinitionSynthesizer().Synthesize(
            Library(entries), map, "MAPHASH");

    private static PapyrusKnowledgeLibrary Library(
        IReadOnlyList<PapyrusKnowledgeEntry> entries) => new(3, "SkyrimSE", entries,
        new("fixture", 1, "CAT", entries.Count(value =>
                value.SymbolKind == PapyrusKnowledgeSymbolKind.Function),
            entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Event),
            entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Property),
            entries.Count, 0));

    private static PapyrusKnowledgeEntry Entry(string owner, string name,
        PapyrusKnowledgeSymbolKind kind,
        IReadOnlyList<PapyrusKnowledgeFact>? documentation = null,
        IReadOnlyList<PapyrusKnowledgeFact>? semantics = null,
        PapyrusRuntimeSource? runtime = null)
    {
        var identity = kind == PapyrusKnowledgeSymbolKind.Property
            ? PapyrusKnowledgeIdentity.Property("SkyrimSE", owner, name)
            : PapyrusKnowledgeIdentity.Callable("SkyrimSE", owner, name, []);
        return new(identity, "SkyrimSE", kind, name, owner, [name],
            PapyrusKnowledgeOrigin.BethesdaShippedScript,
            new($"Function {name}()", null, [], false, false, null,
                "catalog", PapyrusKnowledgeEvidenceState.Exact),
            [], semantics ?? [], [], [], [], documentation ?? [],
            [new("catalog", PapyrusKnowledgeSourceClass.StructuralCatalog, "fixture")],
            [], runtime ?? new(PapyrusRuntimeSourceKind.BethesdaShippedScript,
                "Bethesda-shipped script"));
    }

    private static PapyrusKnowledgeFact Fact(string field, string value,
        PapyrusKnowledgeEvidenceState evidence) => new(field, [value], evidence);

    private static SkyrimPapyrusSourceObservation Source(string id,
        SkyrimPapyrusSourceObservationKind kind, string? identity,
        string? callable = null, string? statement = null, string? expression = null) =>
        new(id, kind == SkyrimPapyrusSourceObservationKind.Call
                ? SkyrimPapyrusEvidenceClass.ObservedSourceCall
                : SkyrimPapyrusEvidenceClass.ObservedSourceControlFlow,
            kind, "skyrimse:test", "Test.psc", "FILE", 0, 1, 1, 0, 5,
            callableName: callable, statementKind: statement,
            displayExpression: expression,
            symbol: identity is null ? null : new(identity, identity,
                SkyrimNwMapResolutionState.Resolved, 1));

    private static SkyrimPapyrusRelationship Relationship(string id,
        SkyrimPapyrusRelationshipKind kind, string source, string target) =>
        new(id, kind, source, target, null);

    private static SkyrimNwMapDocument Map(
        IReadOnlyList<SkyrimPapyrusSourceObservation>? source = null,
        IReadOnlyList<SkyrimPapyrusRelationship>? relationships = null,
        IReadOnlyList<SkyrimPapyrusObservation>? observations = null,
        string catalog = "CAT", int scanner = 3)
    {
        source = (source ?? []).Prepend(new SkyrimPapyrusSourceObservation(
            "script", SkyrimPapyrusEvidenceClass.ObservedSourceControlFlow,
            SkyrimPapyrusSourceObservationKind.Script, "skyrimse:test",
            "Test.psc", "FILE", -1, 1, 1, 0, 5,
            parseStatus: SkyrimPapyrusSourceParseStatus.Complete)).ToArray();
        relationships ??= [];
        observations ??= [];
        return new(new(2, scanner, "SkyrimSE", "Skyrim.esm", 1, "PLUGIN",
                2, "NWREF", catalog, observations.Count,
                relationships.Count, "PSC", 1, source.Count),
            observations, relationships, new([]), [], source);
    }

    private static PapyrusKnowledgeDefinitionCompleteness Completeness(
        PapyrusKnowledgeEntry entry) => Enum.Parse<PapyrusKnowledgeDefinitionCompleteness>(
        Assert.Single(entry.Documentation,
            value => value.Field == "definitionCompleteness").Values.Single());

    private static void AssertDefinition(PapyrusKnowledgeLibrary library,
        string identity, string expectedText,
        PapyrusKnowledgeDefinitionCompleteness completeness)
    {
        var entry = Assert.Single(library.Entries, value => value.Identity == identity);
        Assert.Contains(expectedText, Assert.Single(entry.Documentation,
            value => value.Field == "definitionSummary").Values.Single());
        Assert.Equal(completeness, Completeness(entry));
    }
}
