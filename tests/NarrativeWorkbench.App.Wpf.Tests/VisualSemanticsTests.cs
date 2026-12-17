using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class VisualSemanticsTests
{
    [Theory]
    [InlineData(SkyrimNarrativeNodeKind.NpcResponse, "NPC Response", "Icon.NpcResponse", "Brush.Category.Dialogue")]
    [InlineData(SkyrimNarrativeNodeKind.PlayerChoice, "Player Choice", "Icon.PlayerChoice", "Brush.Category.Dialogue")]
    [InlineData(SkyrimNarrativeNodeKind.ConditionGate, "Condition", "Icon.Condition", "Brush.Category.Dialogue")]
    [InlineData(SkyrimNarrativeNodeKind.QuestStageReference, "Quest Stage", "Icon.QuestStage", "Brush.Category.Quest")]
    [InlineData(SkyrimNarrativeNodeKind.SceneTransition, "Scene Transition", "Icon.Scene", "Brush.Category.Scene")]
    [InlineData(SkyrimNarrativeNodeKind.Unresolved, "Unresolved", "Icon.Unresolved", "Brush.Unresolved")]
    public void NarrativeKindsHaveHumanReadableSemanticMappings(
        SkyrimNarrativeNodeKind kind,
        string title,
        string iconKey,
        string brushKey)
    {
        var semantic = VisualSemantics.ForNarrativeNode(kind);

        Assert.Equal(title, semantic.Title);
        Assert.Equal(iconKey, semantic.IconResourceKey);
        Assert.Equal(brushKey, semantic.BrushResourceKey);
    }

    [Theory]
    [InlineData(SkyrimTopologyElementKind.Quest, "Brush.Category.Quest")]
    [InlineData(SkyrimTopologyElementKind.DialogueInfo, "Brush.Category.Dialogue")]
    [InlineData(SkyrimTopologyElementKind.Scene, "Brush.Category.Scene")]
    [InlineData(SkyrimTopologyElementKind.Alias, "Brush.Category.Alias")]
    [InlineData(SkyrimTopologyElementKind.ScriptOrFragment, "Brush.Category.Script")]
    public void TopologyKindsUseCategoryColors(
        SkyrimTopologyElementKind kind,
        string brushKey)
    {
        Assert.Equal(
            brushKey,
            VisualSemantics.ForTopologyElement(kind).BrushResourceKey);
    }
}
