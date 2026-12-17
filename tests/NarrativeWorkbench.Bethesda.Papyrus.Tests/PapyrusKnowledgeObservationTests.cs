using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class PapyrusKnowledgeObservationTests
{
    [Fact]
    public void ObservedIsDistinctFromAllPriorEvidenceStates()
    {
        PapyrusKnowledgeEvidenceState[] prior =
        [
            PapyrusKnowledgeEvidenceState.Exact,
            PapyrusKnowledgeEvidenceState.Documented,
            PapyrusKnowledgeEvidenceState.Derived,
            PapyrusKnowledgeEvidenceState.Curated,
            PapyrusKnowledgeEvidenceState.Unknown,
            PapyrusKnowledgeEvidenceState.Conflict,
        ];
        Assert.DoesNotContain(PapyrusKnowledgeEvidenceState.Observed, prior);
    }

    [Fact]
    public void OverlayImprovesOnlyDirectStructuralFields()
    {
        var entry = Entry();
        var library = new PapyrusKnowledgeLibrary(1, "SkyrimSE", [entry]);
        var observation = new PapyrusKnowledgeObservationEvidence("obs:1",
            entry.Identity, PapyrusKnowledgeObservationKind.ScriptAttachment,
            "owner", "Quest", true, true);
        var overlay = new PapyrusKnowledgeObservationOverlayBuilder()
            .Build(library, [observation]).Entries.Single();

        Assert.Equal(PapyrusKnowledgeEvidenceState.Exact,
            overlay.Fields.Single(value => value.Field == "ownerTypeResolution")
                .EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Observed,
            overlay.Fields.Single(value => value.Field == "observedStructuralUse")
                .EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeCoverageGapReason.UnobservableWithoutPex,
            overlay.Fields.Single(value => value.Field == "executionSemantics")
                .GapReason);
        Assert.Equal(PapyrusKnowledgeCoverageGapReason.UnobservableFromStaticEvidence,
            overlay.Fields.Single(value => value.Field == "sideEffects").GapReason);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
            overlay.Fields.Single(value => value.Field == "sideEffects")
                .EffectiveEvidence);
    }

    [Fact]
    public void SourceCallsImproveOnlyObservableSourceFields()
    {
        var entry = Entry();
        var library = new PapyrusKnowledgeLibrary(1, "SkyrimSE", [entry]);
        var observation = new PapyrusKnowledgeObservationEvidence("src:1",
            entry.Identity, PapyrusKnowledgeObservationKind.SourceCall,
            "skyrimse:sample", "PapyrusSource", true, true,
            ArgumentCount: 1, IsReceiverTypeResolved: true,
            HasControlFlowContext: true);

        var overlay = new PapyrusKnowledgeObservationOverlayBuilder()
            .Build(library, [observation]).Entries.Single();

        Assert.Equal(PapyrusKnowledgeEvidenceState.Observed,
            overlay.Fields.Single(value => value.Field == "examples").EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Observed,
            overlay.Fields.Single(value => value.Field == "observedArgumentShapes").EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Observed,
            overlay.Fields.Single(value => value.Field == "observedControlFlowContext").EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
            overlay.Fields.Single(value => value.Field == "executionSemantics").EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
            overlay.Fields.Single(value => value.Field == "sideEffects").EffectiveEvidence);
    }

    [Fact]
    public void SourceDeclarationsImproveOnlyDeclarationEvidence()
    {
        var entry = Entry();
        var library = new PapyrusKnowledgeLibrary(1, "SkyrimSE", [entry]);
        var observation = new PapyrusKnowledgeObservationEvidence("src:declaration",
            entry.Identity, PapyrusKnowledgeObservationKind.SourceDeclaration,
            "skyrimse:quest", "PapyrusSource", true, true);

        var overlay = new PapyrusKnowledgeObservationOverlayBuilder()
            .Build(library, [observation]).Entries.Single();

        Assert.Equal(1, overlay.SourceDeclarationCount);
        Assert.Equal(0, overlay.SourceCallCount);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Observed,
            overlay.Fields.Single(value => value.Field
                == "observedSourceDeclaration").EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
            overlay.Fields.Single(value => value.Field
                == "observedSourceCallUse").EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
            overlay.Fields.Single(value => value.Field == "examples").EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
            overlay.Fields.Single(value => value.Field
                == "executionSemantics").EffectiveEvidence);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Unknown,
            overlay.Fields.Single(value => value.Field == "sideEffects").EffectiveEvidence);
    }

    private static PapyrusKnowledgeEntry Entry() => new(
        "skyrimse:quest.setstage(int)", "SkyrimSE",
        PapyrusKnowledgeSymbolKind.Function, "SetStage", "Quest",
        ["SetStage"], PapyrusKnowledgeOrigin.BaseApi,
        new("SetStage(int)", "bool",
            [new("aiStage", "int", null)], true, false, "Form", "catalog"),
        [new("executionSemantics", [], PapyrusKnowledgeEvidenceState.Unknown, [], 0)],
        [new("sideEffects", [], PapyrusKnowledgeEvidenceState.Unknown, [], 0)],
        [], [], [], [],
        [new("catalog", PapyrusKnowledgeSourceClass.StructuralCatalog, "fixture")],
        [new("executionSemantics", "Unknown"), new("sideEffects", "Unknown")]);
}
