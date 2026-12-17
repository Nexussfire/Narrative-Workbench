using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class EmptyPluginQuestEntryTests
{
    [Fact]
    public void BlankVerifiedProjectAllowsFirstQuestWithoutSourceSelection()
    {
        var gate = new PluginBenchAuthoringGateResult(
            PluginBenchAuthoringGateState.Allowed,
            "Verified baseline");

        var result = NewQuestEntryAvailability.Evaluate(
            gate,
            @"C:\Projects\Blank\Source\Blank.esp",
            sourceQuestCount: 0);

        Assert.True(result.IsAllowed);
        Assert.True(result.IsFirstQuest);
        Assert.Contains("first", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void GateFailureStillBlocksBlankProjectAuthoring()
    {
        var gate = new PluginBenchAuthoringGateResult(
            PluginBenchAuthoringGateState.BaselineInvalid,
            "Baseline changed externally");

        var result = NewQuestEntryAvailability.Evaluate(
            gate,
            @"C:\Projects\Blank\Source\Blank.esp",
            sourceQuestCount: 0);

        Assert.False(result.IsAllowed);
        Assert.True(result.IsFirstQuest);
        Assert.Equal(gate.Message, result.Message);
    }

    [Fact]
    public void ActorContextPreservesKnownSelectedPluginAssociationAsEvidence()
    {
        var association = new SkyrimNpcQuestAssociation(
            "0001414D:Skyrim.esm",
            "Nazeem",
            "NPC_ / Nazeem / 0001414D:Skyrim.esm",
            [new SkyrimNpcQuestReference(
                "000123:Blank.esp",
                "BlankGreeting",
                null,
                ["Dialogue speaker", "Fixed actor alias"])]);
        using var readResult = Result([association]);

        var text = ActorReferenceContextPresenter.Describe(
            "0001414D:Skyrim.esm",
            null,
            SkyrimActorSourceScope.DeclaredMaster,
            readResult);

        Assert.Contains("BlankGreeting", text);
        Assert.Contains("Dialogue speaker", text);
        Assert.Contains("immutable", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("identity metadata only", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MissingMasterTopologyRemainsExplicit()
    {
        using var readResult = Result([]);

        var text = ActorReferenceContextPresenter.Describe(
            "0001414D:Skyrim.esm",
            null,
            SkyrimActorSourceScope.DeclaredMaster,
            readResult);

        Assert.Contains("no known participation", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not imported", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("local actor", text, StringComparison.OrdinalIgnoreCase);
    }

    private static SkyrimQuestReadResult Result(
        IEnumerable<SkyrimNpcQuestAssociation> associations) => new(
            [],
            new Dictionary<string, SkyrimQuestDetails>(),
            new Dictionary<string, SkyrimQuestTopology>(),
            new Dictionary<string, SkyrimNarrativeProjection>(),
            [],
            npcQuestAssociations: associations);
}
