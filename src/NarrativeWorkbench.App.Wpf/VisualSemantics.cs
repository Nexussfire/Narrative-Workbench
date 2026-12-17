using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public sealed record VisualSemantic(
    string Title,
    string IconResourceKey,
    string BrushResourceKey);

public static class VisualSemantics
{
    public static VisualSemantic ForNarrativeNode(
        SkyrimNarrativeNodeKind kind)
    {
        return kind switch
        {
            SkyrimNarrativeNodeKind.DialogueEntry => new(
                "Dialogue Entry",
                "Icon.DialogueEntry",
                "Brush.Category.Dialogue"),
            SkyrimNarrativeNodeKind.DialogueMenu => new(
                "Dialogue Menu",
                "Icon.PlayerChoice",
                "Brush.Category.Dialogue"),
            SkyrimNarrativeNodeKind.NpcResponse => new(
                "NPC Response",
                "Icon.NpcResponse",
                "Brush.Category.Dialogue"),
            SkyrimNarrativeNodeKind.PlayerChoice => new(
                "Player Choice",
                "Icon.PlayerChoice",
                "Brush.Category.Dialogue"),
            SkyrimNarrativeNodeKind.ConditionGate => new(
                "Condition",
                "Icon.Condition",
                "Brush.Category.Dialogue"),
            SkyrimNarrativeNodeKind.SceneTransition => new(
                "Scene Transition",
                "Icon.Scene",
                "Brush.Category.Scene"),
            SkyrimNarrativeNodeKind.QuestStageReference => new(
                "Quest Stage",
                "Icon.QuestStage",
                "Brush.Category.Quest"),
            SkyrimNarrativeNodeKind.Terminal => new(
                "Terminal",
                "Icon.Terminal",
                "Brush.SecondaryText"),
            SkyrimNarrativeNodeKind.Unresolved => new(
                "Unresolved",
                "Icon.Unresolved",
                "Brush.Unresolved"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    public static VisualSemantic ForTopologyElement(
        SkyrimTopologyElementKind kind)
    {
        return kind switch
        {
            SkyrimTopologyElementKind.Quest => new(
                "Quest",
                "Icon.Quest",
                "Brush.Category.Quest"),
            SkyrimTopologyElementKind.Stage => new(
                "Quest Stage",
                "Icon.QuestStage",
                "Brush.Category.Quest"),
            SkyrimTopologyElementKind.StageLogEntry => new(
                "Journal Entry",
                "Icon.QuestStage",
                "Brush.Category.Quest"),
            SkyrimTopologyElementKind.QuestObjective => new(
                "Quest Objective",
                "Icon.QuestStage",
                "Brush.Category.Quest"),
            SkyrimTopologyElementKind.ObjectiveTarget => new(
                "Objective Target",
                "Icon.Alias",
                "Brush.Category.Alias"),
            SkyrimTopologyElementKind.Alias => new(
                "Alias",
                "Icon.Alias",
                "Brush.Category.Alias"),
            SkyrimTopologyElementKind.DialogueBranch
                or SkyrimTopologyElementKind.DialogueTopic
                or SkyrimTopologyElementKind.DialogueInfo
                or SkyrimTopologyElementKind.DialogueView => new(
                    "Dialogue",
                    "Icon.NpcResponse",
                    "Brush.Category.Dialogue"),
            SkyrimTopologyElementKind.Scene => new(
                "Scene",
                "Icon.Scene",
                "Brush.Category.Scene"),
            SkyrimTopologyElementKind.Condition => new(
                "Condition",
                "Icon.Condition",
                "Brush.Category.Dialogue"),
            SkyrimTopologyElementKind.ScriptOrFragment => new(
                "Script or Fragment",
                "Icon.Script",
                "Brush.Category.Script"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }
}
