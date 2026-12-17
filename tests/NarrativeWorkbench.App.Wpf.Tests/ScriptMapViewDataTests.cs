using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class ScriptMapViewDataTests
{
    [Fact]
    public void LayoutIsDeterministicAndSelectionExposesRelationships()
    {
        var identity = new SkyrimTopologySourceIdentity(
            "000100:Test.esp",
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var owner = new SkyrimScriptMapNode(
            "owner",
            SkyrimScriptMapNodeKind.RecordOwner,
            "Quest",
            [identity]);
        var script = new SkyrimScriptMapNode(
            "script",
            SkyrimScriptMapNodeKind.Script,
            "QuestScript",
            [identity],
            "QuestScript");
        var fragment = new SkyrimScriptMapNode(
            "fragment",
            SkyrimScriptMapNodeKind.Fragment,
            "Stage 10: Fragment_0",
            [identity],
            "QuestScript",
            "Fragment_0");
        var map = new SkyrimScriptMap(
            identity.Identifier,
            [fragment, script, owner],
            [
                new(
                    owner.Identifier,
                    SkyrimScriptMapRelationshipKind.AttachesScript,
                    script.Identifier),
                new(
                    script.Identifier,
                    SkyrimScriptMapRelationshipKind.OwnsFragment,
                    fragment.Identifier),
            ],
            []);

        var first = new ScriptMapViewData(map);
        var second = new ScriptMapViewData(map);
        first.SelectedNode = first.Nodes.Single(
            node => node.Identifier == "script");

        Assert.Equal(
            first.Nodes.Select(node => node.Location),
            second.Nodes.Select(node => node.Location));
        Assert.True(first.CanOpenSource);
        Assert.Single(first.SelectedIncoming);
        Assert.Single(first.SelectedOutgoing);
        Assert.Contains("1 script", first.Summary);

        first.MarkSourceState(
            "QuestScript",
            SkyrimScriptSourceState.DraftModified);

        Assert.Equal(
            "Modified in draft",
            first.SelectedNode.SourceStatus);
    }

    [Fact]
    public void SelectedScriptExposesSessionAnalysisWithoutPersistingItInMap()
    {
        var identity = new SkyrimTopologySourceIdentity(
            "000100:Test.esp",
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var script = new SkyrimScriptMapNode(
            "script",
            SkyrimScriptMapNodeKind.Script,
            "QuestScript",
            [identity],
            "QuestScript");
        var map = new SkyrimScriptMap(identity.Identifier, [script], [], []);
        var viewData = new ScriptMapViewData(map)
        {
            SelectedNode = null,
        };
        viewData.SelectedNode = Assert.Single(viewData.Nodes);
        var analysis = new SkyrimPapyrusSourceAnalysis(
            "QuestScript",
            "HASH",
            true,
            "QuestScript",
            "Quest",
            NarrativeWorkbench.Bethesda.Papyrus.PapyrusCatalogState.Loaded,
            "catalog.json",
            [],
            [new SkyrimPapyrusCallEvidence(
                0,
                "SetStage(...)",
                "SetStage",
                "Quest",
                SkyrimPapyrusReferenceState.Inherited,
                "bool Function SetStage(int stage)",
                2,
                1,
                20,
                11,
                null)],
            null,
            ["Source order is evidence only."],
            SkyrimPapyrusAnalysisCompleteness.Complete,
            TimeSpan.FromMilliseconds(2));

        viewData.SetSourceAnalysis(analysis);

        Assert.Same(analysis, viewData.SelectedSourceAnalysis);
        Assert.True(viewData.HasSelectedSourceAnalysis);
        Assert.Contains("SetStage", Assert.Single(viewData.SelectedSourceAnalysisCalls).Header);
        Assert.Equal("Source order is evidence only.",
            Assert.Single(viewData.SelectedSourceAnalysisDiagnostics));
        Assert.Empty(map.Diagnostics);
    }

    [Fact]
    public void ExactKnowledgeIdentityAddsDefinitionWithoutChangingSourceOrder()
    {
        var identity = new SkyrimTopologySourceIdentity("quest", "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var view = new ScriptMapViewData(new SkyrimScriptMap(identity.Identifier,
            [new SkyrimScriptMapNode("script", SkyrimScriptMapNodeKind.Script,
                "QuestScript", [identity], "QuestScript")], [], []));
        view.SelectedNode = Assert.Single(view.Nodes);
        var entry = new PapyrusKnowledgeRuntimeEntry(
            "skyrimse:quest.setstage(int)", "SkyrimSE",
            PapyrusKnowledgeSymbolKind.Function, "SetStage", "Quest",
            PapyrusKnowledgeOrigin.BaseApi,
            new("bool Function SetStage(int stage)", "bool",
                [new("stage", "int", null)], true, false, "Form", "catalog"),
            documentation: [
                new("definitionSummary", ["Sets the quest to the requested stage."],
                    PapyrusKnowledgeEvidenceState.Documented),
                new("definitionCompleteness", ["Partial"],
                    PapyrusKnowledgeEvidenceState.Derived),
                new("definitionBasis", ["Exact declaration; documentation"],
                    PapyrusKnowledgeEvidenceState.Derived),
            ],
            runtimeSource: new(PapyrusRuntimeSourceKind.VanillaSkyrim,
                "Vanilla Skyrim"));
        view.SetKnowledgeRuntime(new TestRuntime(entry));
        view.SetSourceAnalysis(new SkyrimPapyrusSourceAnalysis("QuestScript", "HASH",
            false, "QuestScript", "Quest", PapyrusCatalogState.Loaded, "catalog",
            [], [new(3, "SetStage(10)", "SetStage", "Quest",
                SkyrimPapyrusReferenceState.Inherited,
                "bool Function SetStage(int stage)", 1, 1, 0, 12, null,
                entry.Identity)], null, [], SkyrimPapyrusAnalysisCompleteness.Complete,
            TimeSpan.Zero));

        var call = Assert.Single(view.SelectedSourceAnalysisCalls);
        Assert.Equal(3, call.SourceOrder);
        Assert.Equal("Sets the quest to the requested stage.", call.DefinitionSummary);
        Assert.Equal("Partial", call.DefinitionCompleteness);
    }

    private sealed class TestRuntime(PapyrusKnowledgeRuntimeEntry entry)
        : IPapyrusKnowledgeRuntime
    {
        public IReadOnlyList<PapyrusKnowledgeRuntimeEntry> Entries { get; } = [entry];

        public bool TryGetByIdentity(string identity,
            out PapyrusKnowledgeRuntimeEntry? result)
        {
            result = identity.Equals(entry.Identity, StringComparison.OrdinalIgnoreCase)
                ? entry : null;
            return result is not null;
        }

        public Task<PapyrusKnowledgeSearchResult> SearchAsync(
            PapyrusKnowledgeSearchQuery query,
            CancellationToken cancellationToken = default) => Task.FromResult(
            new PapyrusKnowledgeSearchResult(query, Entries, Entries.Count,
                TimeSpan.Zero));
    }
}
