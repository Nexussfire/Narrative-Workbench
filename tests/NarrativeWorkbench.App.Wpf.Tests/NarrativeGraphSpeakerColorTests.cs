using System.Windows;
using System.Windows.Media;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class NarrativeGraphSpeakerColorTests
{
    [Fact]
    public void TextPaletteIsBrighterAndPreservesAssociationIndexing()
    {
        for (var index = 0; index < 3; index++)
        {
            var rowColor = NpcQuestHighlightPalette.ColorFor(index, 3);
            var textColor = NpcQuestHighlightPalette.TextColorFor(index, 3);

            Assert.NotEqual(rowColor, textColor);
            Assert.True(Luminance(textColor) > Luminance(rowColor));
            Assert.Equal(
                textColor,
                NpcQuestHighlightPalette.TextColorFor(index + 3, 3));
        }
    }

    [Fact]
    public void ResolvedSourceSpeakerUsesMatchingNpcConnectionColor()
    {
        var node = CreateSourceNode(
            new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Resolved,
                [new SkyrimSpeakerCandidate("npc-b", "Aela", "direct")]),
            "Aela");
        var viewData = new NarrativeGraphNodeViewData(
            node,
            node.DisplayLabel,
            new Point(0, 0),
            false);
        var associations = new[]
        {
            CreateAssociation("npc-a", "Lydia"),
            CreateAssociation("npc-b", "Aela"),
        };

        viewData.ApplyNpcSpeakerColorContext(
            NpcSpeakerColorContext.Create(associations));

        Assert.Equal(
            NpcQuestHighlightPalette.TextColorFor(1, associations.Length),
            Assert.IsType<SolidColorBrush>(viewData.SpeakerBrush).Color);
    }

    [Fact]
    public void ResolvedDraftSpeakerUsesMatchingNpcConnectionColor()
    {
        var ownership = new AuthoringSpeakerOwnership(
            AuthoringSpeakerResolutionStatus.Resolved,
            [new AuthoringSpeakerCandidate("npc-a", "Lydia")]);
        var node = new NarrativeAuthoringNode(
            "authoring-node",
            null,
            AuthoringNodeKind.NpcResponse,
            "Hello",
            new AuthoringPoint(0, 0),
            false,
            AuthoringChangeState.New,
            [],
            [],
            dialogueText: "Hello",
            speakerOwnership: ownership);
        var viewData = new NarrativeGraphNodeViewData(node);
        var associations = new[]
        {
            CreateAssociation("npc-a", "Lydia"),
        };

        viewData.ApplyNpcSpeakerColorContext(
            NpcSpeakerColorContext.Create(associations));

        Assert.Equal(
            NpcQuestHighlightPalette.TextColorFor(0, associations.Length),
            Assert.IsType<SolidColorBrush>(viewData.SpeakerBrush).Color);
    }

    [Theory]
    [InlineData(SkyrimSpeakerResolutionStatus.Ambiguous)]
    [InlineData(SkyrimSpeakerResolutionStatus.Partial)]
    [InlineData(SkyrimSpeakerResolutionStatus.Unresolved)]
    [InlineData(SkyrimSpeakerResolutionStatus.Pending)]
    public void NonUniqueSpeakerResolutionKeepsDefaultColor(
        SkyrimSpeakerResolutionStatus status)
    {
        var node = CreateSourceNode(
            new SkyrimSpeakerResolution(
                status,
                [new SkyrimSpeakerCandidate("npc-a", "Lydia", "candidate")]),
            "Lydia");
        var viewData = new NarrativeGraphNodeViewData(
            node,
            node.DisplayLabel,
            new Point(0, 0),
            false);
        var defaultColor = Assert.IsType<SolidColorBrush>(
            viewData.SpeakerBrush).Color;

        viewData.ApplyNpcSpeakerColorContext(
            NpcSpeakerColorContext.Create(
                [CreateAssociation("npc-a", "Lydia")]));

        Assert.Equal(
            defaultColor,
            Assert.IsType<SolidColorBrush>(viewData.SpeakerBrush).Color);
    }

    [Fact]
    public void ApplyingNewContextRaisesSpeakerBrushChangedAndClearsOldColor()
    {
        var node = CreateSourceNode(
            new SkyrimSpeakerResolution(
                SkyrimSpeakerResolutionStatus.Resolved,
                [new SkyrimSpeakerCandidate("npc-a", "Lydia", "direct")]),
            "Lydia");
        var viewData = new NarrativeGraphNodeViewData(
            node,
            node.DisplayLabel,
            new Point(0, 0),
            false);
        var changed = 0;
        viewData.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(viewData.SpeakerBrush))
            {
                changed++;
            }
        };

        viewData.ApplyNpcSpeakerColorContext(
            NpcSpeakerColorContext.Create(
                [CreateAssociation("npc-a", "Lydia")]));
        var colored = Assert.IsType<SolidColorBrush>(
            viewData.SpeakerBrush).Color;
        viewData.ApplyNpcSpeakerColorContext(NpcSpeakerColorContext.Empty);

        Assert.True(changed >= 2);
        Assert.NotEqual(
            colored,
            Assert.IsType<SolidColorBrush>(viewData.SpeakerBrush).Color);
    }

    private static SkyrimNarrativeNode CreateSourceNode(
        SkyrimSpeakerResolution resolution,
        string speakerDisplayName) =>
        new(
            "npc-response:info",
            SkyrimNarrativeNodeKind.NpcResponse,
            "Hello",
            [new SkyrimTopologySourceIdentity(
                "info",
                "Example.esp",
                SkyrimTopologySourceScope.PresentInSelectedPlugin)],
            SkyrimNarrativeSourceState.Resolved,
            speakerDisplayName: speakerDisplayName,
            speakerResolution: resolution);

    private static SkyrimNpcQuestAssociation CreateAssociation(
        string sourceIdentity,
        string displayName) =>
        new(
            sourceIdentity,
            displayName,
            sourceIdentity,
            [new SkyrimNpcQuestReference(
                "quest",
                null,
                null,
                [])]);

    private static double Luminance(Color color) =>
        (0.2126 * color.R) + (0.7152 * color.G) + (0.0722 * color.B);
}
