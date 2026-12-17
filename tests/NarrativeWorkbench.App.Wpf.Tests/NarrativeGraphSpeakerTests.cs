using System.Windows;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class NarrativeGraphSpeakerTests
{
    [Fact]
    public void NpcResponseKindTitleIncludesResolvedSpeaker()
    {
        var identity = new SkyrimTopologySourceIdentity(
            "info",
            "Example.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var node = new SkyrimNarrativeNode(
            "npc-response:info",
            SkyrimNarrativeNodeKind.NpcResponse,
            "I used to be an adventurer.",
            [identity],
            SkyrimNarrativeSourceState.Resolved,
            speakerDisplayName: "Whiterun Guard");

        var viewData = new NarrativeGraphNodeViewData(
            node,
            node.DisplayLabel,
            new Point(0, 0),
            false);

        Assert.Equal("Whiterun Guard NPC Response", viewData.KindTitle);
        Assert.Equal("NPC Response", viewData.NodeHeaderTitle);
        Assert.Equal("Whiterun Guard", viewData.NodeSecondaryLabel);
        Assert.Equal("I used to be an adventurer.", viewData.NodeBodyText);
    }

    [Fact]
    public void NpcResponseVisualReportsAmbiguousSpeakerEvidence()
    {
        var identity = new SkyrimTopologySourceIdentity(
            "info",
            "Example.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var node = new SkyrimNarrativeNode(
            "npc-response:info",
            SkyrimNarrativeNodeKind.NpcResponse,
            "Hello",
            [identity],
            SkyrimNarrativeSourceState.PartiallyResolved,
            speakerResolution: new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Ambiguous,
                [
                    new SkyrimSpeakerCandidate(
                        "npc-a", "Aela", "NPC Connections → Quest: Dialogue speaker"),
                    new SkyrimSpeakerCandidate(
                        "npc-b", "Lydia", "NPC Connections → Quest: Dialogue speaker"),
                ],
                "Multiple candidates"));

        var viewData = new NarrativeGraphNodeViewData(
            node,
            node.DisplayLabel,
            new Point(0, 0),
            false);

        Assert.Equal("Speaker Ambiguous", viewData.NodeSecondaryLabel);
        Assert.Contains("Aela", viewData.NodeSpeakerEvidence);
        Assert.Contains("NPC Connections", viewData.NodeSpeakerEvidence);
    }
}
