using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class TopicInfoNavigationTests
{
    [Fact]
    public void GraphSelectionExposesMatchingTopicInfoEvidence()
    {
        var questSource = Source("quest");
        var infoSource = Source("info");
        var topology = new SkyrimQuestTopology(
            questSource.Identifier,
            [
                new SkyrimTopologyElement(
                    questSource,
                    SkyrimTopologyElementKind.Quest,
                    "Quest"),
                new SkyrimTopologyElement(
                    infoSource,
                    SkyrimTopologyElementKind.DialogueInfo,
                    "INFO"),
            ],
            [],
            new SkyrimQuestTopologyCompleteness(true, "Fixture", []),
            []);
        var node = new SkyrimNarrativeNode(
            "npc-response:info",
            SkyrimNarrativeNodeKind.NpcResponse,
            "Response",
            [infoSource],
            SkyrimNarrativeSourceState.Resolved);
        var projection = new SkyrimNarrativeProjection(
            questSource.Identifier,
            [node],
            [],
            [],
            true);
        var info = CreateInfo(infoSource.Identifier);
        var audit = new SkyrimPluginDialogueAudit(
            "Test.esp",
            [info],
            [],
            []);
        var graph = new NarrativeGraphViewData(
            projection,
            topology,
            dialogueAudit: audit);

        var selected = graph.FindNodeBySourceIdentity(infoSource.Identifier);
        graph.SelectedNode = selected;

        Assert.NotNull(selected);
        Assert.Same(info, graph.SelectedTopicInfo);
        Assert.True(graph.HasSelectedTopicInfo);
        Assert.Contains("Say Once", graph.SelectedTopicInfoBadges);
        Assert.Contains("VMAD / fragment evidence",
            graph.SelectedTopicInfoBadges);
    }

    [Fact]
    public void ScriptMapFindsOwnerByTopicInfoSourceIdentity()
    {
        var source = Source("info");
        var owner = new SkyrimScriptMapNode(
            "owner:info",
            SkyrimScriptMapNodeKind.RecordOwner,
            "INFO",
            [source]);
        var viewData = new ScriptMapViewData(new SkyrimScriptMap(
            "quest",
            [owner],
            [],
            []));

        Assert.Equal(
            owner.Identifier,
            viewData.FindOwnerBySourceIdentity("info")?.Identifier);
        Assert.Null(viewData.FindOwnerBySourceIdentity("missing"));
    }

    private static SkyrimInfoInterpretation CreateInfo(string sourceIdentity) =>
        new(
            sourceIdentity,
            "Test.esp",
            "TestInfo",
            "topic",
            "TestTopic",
            "Topic",
            "Custom",
            "quest",
            null,
            [],
            [SkyrimInfoOwnershipKind.Quest],
            SkyrimInfoGraphInclusionKind.QuestLocal,
            "Quest-local fixture.",
            0,
            null,
            SkyrimInterpretationStatus.Absent,
            [],
            [],
            null,
            SkyrimInfoSpeakerEvidenceKind.None,
            null,
            null,
            SkyrimInterpretationStatus.Absent,
            0,
            "Absent",
            SkyrimInterpretationStatus.Absent,
            false,
            true,
            1,
            SkyrimInterpretationStatus.Absent,
            SkyrimInterpretationStatus.Partial,
            [],
            prompt: "Continue?",
            promptLocalizationState: SkyrimLocalizationState.Resolved,
            behaviorFlags: ["SayOnce"],
            vmadEvidence: new SkyrimInfoVmadEvidence(
                fragments:
                [
                    new SkyrimInfoFragmentEvidence(
                        "OnBegin",
                        "QF_Test",
                        "QF_Test",
                        "Fragment_0",
                        2),
                ],
                structuralStatus: SkyrimInterpretationStatus.Partial));

    private static SkyrimTopologySourceIdentity Source(string identifier) =>
        new(
            identifier,
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
}
