using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class PapyrusLanguageServiceTests
{
    [Fact]
    public void ParserRecognizesSkyrimArrayConstruction()
    {
        var result = new PapyrusParser().Parse("""
            Scriptname Arrays
            Function Build()
              Actor[] values = new Actor[10]
            EndFunction
            """);

        Assert.False(result.HasErrors);
        var creation = Assert.Single(result.Tree.Root.DescendantsAndSelf(),
            value => value.Kind == PapyrusSyntaxKind.ArrayCreationExpression);
        Assert.Equal("Actor", creation.Value);
    }

    [Fact]
    public async Task AnalysisPreservesSyntaxAndReportsNameAndDuplicateErrors()
    {
        const string source = """
            Scriptname WrongName extends Quest
            Actor Property Target Auto
            Actor Property Target Auto
            """;
        var snapshot = new PapyrusDocumentSnapshot(
            source, 7, Path.Combine(Path.GetTempPath(), "ExpectedName.psc"));

        var result = await new PapyrusLanguageService().AnalyzeAsync(snapshot);

        Assert.Equal(7, result.Snapshot.Version);
        Assert.Contains(result.Diagnostics, value => value.Code == "PAPSEM002");
        Assert.Contains(result.Diagnostics, value => value.Code == "PAPSEM004");
        Assert.False(result.IsComplete);
    }

    [Fact]
    public async Task CompletionRanksScopeBeforeReceiverAndOffersCuratedSnippets()
    {
        var actor = new PapyrusCatalogScript(
            "Actor", "ObjectReference", true,
            [new PapyrusCatalogCallable(
                "SetRelationshipRank",
                "Function SetRelationshipRank(Actor akOther, Int aiRank)",
                null, true,
                [new("akOther", "Actor", null), new("aiRank", "Int", null)])],
            [], []);
        var catalog = new PapyrusCatalog([actor]);
        var service = new PapyrusLanguageService(catalog);
        const string text = """
            Scriptname Complete
            Actor Property Speaker Auto
            Function Test(Actor localActor)
              localActor.Set
            EndFunction
            """;
        var memberOffset = text.IndexOf("Set", StringComparison.Ordinal) + 3;

        var member = await service.CompleteAsync(new PapyrusCompletionRequest(
            new PapyrusDocumentSnapshot(text, 3), memberOffset));
        var topLevel = await service.CompleteAsync(new PapyrusCompletionRequest(
            new PapyrusDocumentSnapshot("Scriptname Complete\nfun", 4), 23));

        Assert.Contains(member.Items, value =>
            value.DisplayText == "SetRelationshipRank"
            && value.Kind == PapyrusCompletionKind.Function);
        Assert.Contains(topLevel.Items, value =>
            value.DisplayText.Equals("function", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SignatureHelpUsesReceiverTypeAndActiveArgument()
    {
        var actor = new PapyrusCatalogScript(
            "Actor", null, true,
            [new PapyrusCatalogCallable(
                "SetRelationshipRank",
                "Function SetRelationshipRank(Actor akOther, Int aiRank)",
                null, true,
                [new("akOther", "Actor", null), new("aiRank", "Int", null)])],
            [], []);
        var service = new PapyrusLanguageService(new PapyrusCatalog([actor]));
        const string text = """
            Scriptname Signature
            Actor Property Speaker Auto
            Function Test(Actor other)
              Speaker.SetRelationshipRank(other, 1
            EndFunction
            """;
        var cursor = text.IndexOf("1", StringComparison.Ordinal) + 1;

        var result = await service.GetSignatureHelpAsync(
            new PapyrusDocumentSnapshot(text, 9), cursor);

        Assert.NotNull(result);
        Assert.Equal(1, result.ActiveArgument);
        Assert.Equal("SetRelationshipRank", Assert.Single(result.Candidates)
            .Signature.Split('(')[0].Split(' ').Last());
    }

    [Fact]
    public async Task WorkspaceIndexPreservesDuplicateScriptAmbiguity()
    {
        var root = Path.Combine(Path.GetTempPath(),
            "NarrativeWorkbench.Papyrus.Tests", Guid.NewGuid().ToString("N"));
        var first = Path.Combine(root, "First");
        var second = Path.Combine(root, "Second");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(first, "Shared.psc"),
                "Scriptname Shared\nFunction One()\nEndFunction\n");
            await File.WriteAllTextAsync(Path.Combine(second, "Shared.psc"),
                "Scriptname Shared\nFunction Two()\nEndFunction\n");

            var index = await new PapyrusWorkspaceIndexer().BuildAsync(
                4, null, [first, second]);

            Assert.Equal(2, index.FindScripts("Shared").Count);
            Assert.False(index.TryGetUniqueScript("Shared", out _));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task WorkspaceReceiverCompletionUsesConfiguredSourceAndInheritance()
    {
        var parent = new PapyrusWorkspaceScript(
            "ParentScript", "parent.psc", PapyrusWorkspaceSourceKind.ConfiguredSource,
            null, [],
            [new PapyrusWorkspaceMember("InheritedCall", null,
                PapyrusSyntaxKind.Function, [], [])], []);
        var child = new PapyrusWorkspaceScript(
            "ChildScript", "child.psc", PapyrusWorkspaceSourceKind.ConfiguredSource,
            "ParentScript", [], [], []);
        var service = new PapyrusLanguageService();
        service.UpdateWorkspaceIndex(new PapyrusWorkspaceIndex(
            8, PapyrusWorkspaceIndexState.Ready, [parent, child]));
        const string text = """
            Scriptname Consumer
            ChildScript Property Target Auto
            Function Test()
              Target.Inh
            EndFunction
            """;

        var result = await service.CompleteAsync(new PapyrusCompletionRequest(
            new PapyrusDocumentSnapshot(text, 2),
            text.IndexOf("Inh", StringComparison.Ordinal) + 3));

        var item = Assert.Single(result.Items, value =>
            value.DisplayText == "InheritedCall");
        Assert.Equal("InheritedCall()", item.InsertText);
        Assert.Equal(8, result.WorkspaceGeneration);
    }

    [Fact]
    public async Task ArrayReceiverOffersOnlyConfirmedArrayIntrinsics()
    {
        const string text = """
            Scriptname Arrays
            Function Test(Actor[] actors)
              actors.Fi
            EndFunction
            """;
        var result = await new PapyrusLanguageService().CompleteAsync(
            new PapyrusCompletionRequest(new PapyrusDocumentSnapshot(text, 1),
                text.IndexOf("Fi", StringComparison.Ordinal) + 2));

        Assert.Contains(result.Items, value => value.DisplayText == "Find");
        Assert.DoesNotContain(result.Items, value => value.DisplayText == "Length");
    }

    [Fact]
    public async Task ExplicitCompletionDoesNotFilterByCurrentPrefix()
    {
        const string text = "Scriptname Complete\nFu";
        var result = await new PapyrusLanguageService().CompleteAsync(
            new PapyrusCompletionRequest(new PapyrusDocumentSnapshot(text, 1),
                text.Length, IsExplicit: true));

        Assert.Contains(result.Items, value => value.DisplayText == "While");
        Assert.Equal(2, result.ReplacementLength);
    }

    [Fact]
    public async Task CompletionResolvesCastIndexAndCallableReturnReceivers()
    {
        var helper = new PapyrusWorkspaceScript(
            "Helper", "helper.psc", PapyrusWorkspaceSourceKind.ConfiguredSource,
            null, [],
            [new PapyrusWorkspaceMember("Assist", null,
                PapyrusSyntaxKind.Function, [], [])], []);
        var factory = new PapyrusWorkspaceScript(
            "Factory", "factory.psc", PapyrusWorkspaceSourceKind.ConfiguredSource,
            null, [],
            [new PapyrusWorkspaceMember("Make", "Helper",
                PapyrusSyntaxKind.Function, [], [])], []);
        var service = new PapyrusLanguageService();
        service.UpdateWorkspaceIndex(new PapyrusWorkspaceIndex(
            3, PapyrusWorkspaceIndexState.Ready, [helper, factory]));
        var sources = new[]
        {
            "Scriptname T\nFunction F(Object x)\n(x as Helper).As\nEndFunction",
            "Scriptname T\nFunction F(Helper[] x)\nx[0].As\nEndFunction",
            "Scriptname T\nFunction F(Factory x)\nx.Make().As\nEndFunction",
        };

        foreach (var source in sources)
        {
            var result = await service.CompleteAsync(new PapyrusCompletionRequest(
                new PapyrusDocumentSnapshot(source, source.Length),
                source.LastIndexOf("As", StringComparison.Ordinal) + 2));
            Assert.Contains(result.Items, value => value.DisplayText == "Assist");
        }
    }

    [Fact]
    public async Task MissingGlobalOwnerProducesSafeQualificationAction()
    {
        var service = new PapyrusLanguageService(Catalog(
            Script("Utility", Global("GetCurrentGameTime"))));
        const string source = """
            Scriptname Clock
            Function Read()
              GetCurrentGameTime()
            EndFunction
            """;

        var analysis = await service.AnalyzeAsync(
            new PapyrusDocumentSnapshot(source, 12));

        var diagnostic = Assert.Single(analysis.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.MissingOwnerQualification);
        var action = Assert.IsType<PapyrusCodeAction>(diagnostic.PreferredAction);
        Assert.Equal(12, action.DocumentVersion);
        Assert.Equal("Utility.", Assert.Single(action.Edits).NewText);
        var edit = action.Edits[0];
        var corrected = source.Insert(edit.Span.Start.Offset, edit.NewText);
        Assert.Contains("Utility.GetCurrentGameTime()", corrected);
    }

    [Theory]
    [InlineData("Utility.GetCurrentGameTime()")]
    [InlineData("Import Utility\nGetCurrentGameTime()")]
    public async Task QualifiedOrImportedGlobalCallResolvesNormally(string invocation)
    {
        var service = new PapyrusLanguageService(Catalog(
            Script("Utility", Global("GetCurrentGameTime"))));
        var imported = invocation.StartsWith("Import ",
            StringComparison.OrdinalIgnoreCase);
        var call = imported ? invocation[(invocation.IndexOf('\n') + 1)..]
            : invocation;
        var import = imported ? invocation[..invocation.IndexOf('\n')] + "\n"
            : string.Empty;
        var source = $"Scriptname Clock\n{import}Function Read()\n{call}\nEndFunction";

        var analysis = await service.AnalyzeAsync(
            new PapyrusDocumentSnapshot(source, 1));

        Assert.DoesNotContain(analysis.Diagnostics, value => value.Category is
            PapyrusDiagnosticCategory.MissingOwnerQualification
            or PapyrusDiagnosticCategory.UnresolvedCallable
            or PapyrusDiagnosticCategory.WrongReceiverType);
    }

    [Fact]
    public async Task InstanceMemberDoesNotOfferClassQualification()
    {
        var service = new PapyrusLanguageService(Catalog(
            Script("ObjectReference", Member("Disable"))));
        const string source = "Scriptname Test\nFunction Run()\nDisable()\nEndFunction";

        var analysis = await service.AnalyzeAsync(
            new PapyrusDocumentSnapshot(source, 1));

        var diagnostic = Assert.Single(analysis.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.MemberRequiresInstance);
        Assert.Contains("instance of ObjectReference", diagnostic.Message);
        Assert.Empty(diagnostic.Actions);
    }

    [Fact]
    public async Task WrongReceiverAndAmbiguousOwnersRemainNonDestructive()
    {
        var catalog = Catalog(
            Script("Utility", Global("SharedCall")),
            Script("OtherUtility", Global("SharedCall")),
            Script("Actor"));
        var service = new PapyrusLanguageService(catalog);
        const string source = """
            Scriptname Test
            Actor Property Speaker Auto
            Function Run()
              Speaker.SharedCall()
              SharedCall()
            EndFunction
            """;

        var analysis = await service.AnalyzeAsync(
            new PapyrusDocumentSnapshot(source, 1));

        Assert.Contains(analysis.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.WrongReceiverType
            && value.Actions.Count == 0);
        Assert.Contains(analysis.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.AmbiguousOwner
            && value.Actions.Count == 0);
    }

    [Fact]
    public async Task CurrentAndInheritedCallsDoNotReceiveQualification()
    {
        var service = new PapyrusLanguageService(Catalog(
            Script("ParentScript", Member("InheritedCall"))));
        const string source = """
            Scriptname Child extends ParentScript
            Function LocalCall()
            EndFunction
            Function Run()
              LocalCall()
              InheritedCall()
            EndFunction
            """;

        var analysis = await service.AnalyzeAsync(
            new PapyrusDocumentSnapshot(source, 1));

        Assert.DoesNotContain(analysis.Diagnostics, value => value.Category is
            PapyrusDiagnosticCategory.MissingOwnerQualification
            or PapyrusDiagnosticCategory.UnresolvedCallable);
    }

    [Fact]
    public async Task CompletionQualifiesNonImportedCatalogGlobals()
    {
        var service = new PapyrusLanguageService(Catalog(
            Script("Utility", Global("GetCurrentGameTime"))));
        const string source = "Scriptname Test\nGetC";

        var completion = await service.CompleteAsync(new PapyrusCompletionRequest(
            new PapyrusDocumentSnapshot(source, 1), source.Length));

        var item = Assert.Single(completion.Items, value =>
            value.DisplayText == "Utility.GetCurrentGameTime");
        Assert.Equal("Utility.GetCurrentGameTime()", item.InsertText);
    }

    [Fact]
    public async Task KnowledgeOnlyExactGlobalCanProvideQualificationEvidence()
    {
        var entry = KnowledgeFunction("Utility", "GetCurrentGameTime",
            isGlobal: true, PapyrusKnowledgeEvidenceState.Exact);
        var service = new PapyrusLanguageService(
            knowledge: new TestKnowledgeRuntime([entry]));
        const string source = "Scriptname Test\nGetCurrentGameTime()";

        var analysis = await service.AnalyzeAsync(
            new PapyrusDocumentSnapshot(source, 3));

        var diagnostic = Assert.Single(analysis.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.MissingOwnerQualification);
        Assert.Equal(entry.Identity,
            diagnostic.PreferredAction?.DocumentationIdentity);
        Assert.Contains("Library fixture",
            diagnostic.PreferredAction?.Evidence);
    }

    [Fact]
    public async Task PartialGlobalEvidenceDoesNotCreateCodeAction()
    {
        var entry = KnowledgeFunction("Utility", "MaybeGlobal",
            isGlobal: true, PapyrusKnowledgeEvidenceState.Documented);
        var service = new PapyrusLanguageService(
            knowledge: new TestKnowledgeRuntime([entry]));

        var analysis = await service.AnalyzeAsync(new PapyrusDocumentSnapshot(
            "Scriptname Test\nMaybeGlobal()", 1));

        var diagnostic = Assert.Single(analysis.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.IncompleteIntelligence);
        Assert.Empty(diagnostic.Actions);
    }

    [Fact]
    public async Task CatalogUnavailableAndMalformedCallsDoNotFabricateFixes()
    {
        var unavailable = await new PapyrusLanguageService().AnalyzeAsync(
            new PapyrusDocumentSnapshot("Scriptname Test\nMysteryCall()", 1));
        var unavailableDiagnostic = Assert.Single(unavailable.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.IncompleteIntelligence);
        Assert.Empty(unavailableDiagnostic.Actions);

        var service = new PapyrusLanguageService(Catalog(
            Script("Utility", Global("GetCurrentGameTime"))));
        var malformed = await service.AnalyzeAsync(new PapyrusDocumentSnapshot(
            "Scriptname Test\nGetCurrentGameTime(", 2));
        var malformedDiagnostic = Assert.Single(malformed.Diagnostics, value =>
            value.Code is "PAPSEM006" or "PAPSEM010");
        Assert.Empty(malformedDiagnostic.Actions);
    }

    [Fact]
    public async Task OwnerClassCannotStandInForRequiredInstance()
    {
        var service = new PapyrusLanguageService(Catalog(
            Script("ObjectReference", Member("Disable"))));

        var analysis = await service.AnalyzeAsync(new PapyrusDocumentSnapshot(
            "Scriptname Test\nObjectReference.Disable()", 1));

        var diagnostic = Assert.Single(analysis.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.MemberRequiresInstance);
        Assert.Contains("not the owner class", diagnostic.Message);
        Assert.Empty(diagnostic.Actions);
    }

    [Fact]
    public async Task SameOwnerOverloadsCollapseToOneQualificationAction()
    {
        var service = new PapyrusLanguageService(Catalog(new PapyrusCatalogScript(
            "Utility", null, true,
            [Global("Choose"), new PapyrusCatalogCallable(
                "Choose", "Int Function Choose()", "Int", true, [], true)],
            [], [])));

        var analysis = await service.AnalyzeAsync(new PapyrusDocumentSnapshot(
            "Scriptname Test\nChoose()", 1));

        var diagnostic = Assert.Single(analysis.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.MissingOwnerQualification);
        Assert.Single(diagnostic.Actions);
    }

    [Fact]
    public async Task QualificationEditPreservesOriginalArgumentSource()
    {
        var callable = new PapyrusCatalogCallable(
            "Format", "String Function Format(String value, Int count)",
            "String", true,
            [new("value", "String", null), new("count", "Int", null)],
            isGlobal: true);
        var service = new PapyrusLanguageService(Catalog(
            Script("Utility", callable)));
        const string source = "Scriptname Test\nFormat(\"a\" + value, count = amount)";

        var analysis = await service.AnalyzeAsync(
            new PapyrusDocumentSnapshot(source, 1));
        var action = Assert.Single(analysis.Diagnostics, value =>
            value.Category == PapyrusDiagnosticCategory.MissingOwnerQualification)
            .PreferredAction!;
        var edit = Assert.Single(action.Edits);
        var corrected = source.Insert(edit.Span.Start.Offset, edit.NewText);

        Assert.EndsWith("Utility.Format(\"a\" + value, count = amount)",
            corrected, StringComparison.Ordinal);
    }

    private static PapyrusCatalog Catalog(params PapyrusCatalogScript[] scripts) =>
        new(scripts);

    private static PapyrusCatalogScript Script(
        string name,
        params PapyrusCatalogCallable[] functions) =>
        new(name, null, true, functions, [], []);

    private static PapyrusCatalogCallable Global(string name) =>
        new(name, $"Function {name}()", null, true, [], isGlobal: true);

    private static PapyrusCatalogCallable Member(string name) =>
        new(name, $"Function {name}()", null, true, [], isGlobal: false);

    private static PapyrusKnowledgeRuntimeEntry KnowledgeFunction(
        string owner,
        string name,
        bool isGlobal,
        PapyrusKnowledgeEvidenceState evidence)
    {
        var identity = PapyrusKnowledgeIdentity.Callable(
            "SkyrimSE", owner, name, []);
        return new PapyrusKnowledgeRuntimeEntry(
            identity, "SkyrimSE", PapyrusKnowledgeSymbolKind.Function,
            name, owner, PapyrusKnowledgeOrigin.BaseApi,
            new PapyrusKnowledgeDeclaration(
                $"Function {name}()", null, [], true, isGlobal, null,
                "fixture", evidence),
            provenance: [new PapyrusKnowledgeProvenance(
                "fixture", PapyrusKnowledgeSourceClass.StructuralCatalog,
                "Library fixture")],
            runtimeSource: new PapyrusRuntimeSource(
                PapyrusRuntimeSourceKind.VanillaSkyrim, "Vanilla Skyrim"));
    }

    private sealed class TestKnowledgeRuntime(
        IReadOnlyList<PapyrusKnowledgeRuntimeEntry> entries)
        : IPapyrusKnowledgeRuntime
    {
        public IReadOnlyList<PapyrusKnowledgeRuntimeEntry> Entries { get; } = entries;

        public bool TryGetByIdentity(
            string identity,
            out PapyrusKnowledgeRuntimeEntry? entry)
        {
            entry = Entries.FirstOrDefault(value => value.Identity.Equals(
                identity, StringComparison.OrdinalIgnoreCase));
            return entry is not null;
        }

        public Task<PapyrusKnowledgeSearchResult> SearchAsync(
            PapyrusKnowledgeSearchQuery query,
            CancellationToken cancellationToken = default) => Task.FromResult(
            new PapyrusKnowledgeSearchResult(query, Entries, Entries.Count,
                TimeSpan.Zero));
    }
}
