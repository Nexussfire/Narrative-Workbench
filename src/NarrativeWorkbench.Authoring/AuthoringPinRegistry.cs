namespace NarrativeWorkbench.Authoring;

public interface IAuthoringPinRegistry
{
    IReadOnlyList<AuthoringPinDefinition> GetPins(
        AuthoringNodeKind kind,
        bool hasIncomingConnection,
        bool hasOutgoingConnection,
        bool hasConditionFailBranch = false,
        DialogueEntryRole entryRoles = DialogueEntryRole.BranchRoot);
}

public sealed class AuthoringPinRegistry : IAuthoringPinRegistry
{
    public static AuthoringPinRegistry Default { get; } = new();

    public IReadOnlyList<AuthoringPinDefinition> GetPins(
        AuthoringNodeKind kind,
        bool hasIncomingConnection,
        bool hasOutgoingConnection,
        bool hasConditionFailBranch = false,
        DialogueEntryRole entryRoles = DialogueEntryRole.BranchRoot)
    {
        var pins = (kind switch
        {
            AuthoringNodeKind.DialogueEntry =>
                DialogueEntryPins(entryRoles),
            AuthoringNodeKind.DialogueMenu =>
            [
                Input("enter-menu", "Enter menu", AuthoringPinSemantic.EnterMenu),
                Input("return-to-menu", "Return to menu", AuthoringPinSemantic.ReturnToMenu),
                Input("conditions", "Conditions", AuthoringPinSemantic.Conditions),
            ],
            AuthoringNodeKind.NpcResponse =>
            [
                Input("flow-in", "Flow", AuthoringPinSemantic.Flow),
                Input("conditions", "Conditions", AuthoringPinSemantic.Conditions),
                Output(
                    "continue",
                    "Continue",
                    AuthoringPinSemantic.Continue),
            ],
            AuthoringNodeKind.PlayerChoice =>
            [
                Input(
                    "presented-by",
                    "Presented by",
                    AuthoringPinSemantic.PresentedBy),
                Input("conditions", "Conditions", AuthoringPinSemantic.Conditions),
                Output(
                    "selected-path",
                    "Selected path",
                    AuthoringPinSemantic.SelectedPath),
            ],
            AuthoringNodeKind.Condition =>
            [
                Output(
                    "applies-to",
                    "Applies to",
                    AuthoringPinSemantic.AppliesTo),
            ],
            AuthoringNodeKind.QuestStageReference =>
            [
                Input("trigger", "Trigger", AuthoringPinSemantic.Trigger),
                Output(
                    "continue",
                    "Continue",
                    AuthoringPinSemantic.Continue),
            ],
            AuthoringNodeKind.SceneTransition =>
            [
                Input("trigger", "Trigger", AuthoringPinSemantic.Trigger),
                Output(
                    "complete",
                    "Complete",
                    AuthoringPinSemantic.Complete),
            ],
            AuthoringNodeKind.ScriptOrFragment =>
            [
                Input("trigger", "Trigger", AuthoringPinSemantic.Trigger),
                Output(
                    "complete",
                    "Complete",
                    AuthoringPinSemantic.Complete),
            ],
            AuthoringNodeKind.Terminal =>
            [
                Input("end-flow", "End flow", AuthoringPinSemantic.EndFlow),
            ],
            AuthoringNodeKind.Unresolved => UnresolvedPins(
                hasIncomingConnection,
                hasOutgoingConnection),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        }).ToList();
        if (hasIncomingConnection
            && pins.All(pin => pin.Direction != AuthoringPinDirection.Input))
        {
            pins.Add(Input(
                "existing-in",
                "Existing incoming link",
                AuthoringPinSemantic.Flow));
        }

        if (hasOutgoingConnection
            && pins.All(pin => pin.Direction != AuthoringPinDirection.Output))
        {
            pins.Add(Output(
                "existing-out",
                "Existing outgoing link",
                AuthoringPinSemantic.Continue));
        }

        return pins.AsReadOnly();
    }

    private static IReadOnlyList<AuthoringPinDefinition> DialogueEntryPins(
        DialogueEntryRole roles)
    {
        var pins = new List<AuthoringPinDefinition>
        {
            Input(
                "conditions",
                "Conditions",
                AuthoringPinSemantic.Conditions),
            Output("start", "Start flow", AuthoringPinSemantic.Start),
        };
        if (roles.HasFlag(DialogueEntryRole.ContinuationEntry))
        {
            pins.Add(Input(
                "continue-into-topic",
                "Continue into topic",
                AuthoringPinSemantic.ContinueIntoTopic));
        }
        if (roles.HasFlag(DialogueEntryRole.SceneEntry))
        {
            pins.Add(Input(
                "scene-into-topic",
                "Scene into topic",
                AuthoringPinSemantic.SceneIntoTopic));
        }

        return pins;
    }

    private static IReadOnlyList<AuthoringPinDefinition> UnresolvedPins(
        bool hasIncomingConnection,
        bool hasOutgoingConnection)
    {
        var pins = new List<AuthoringPinDefinition>();
        if (hasIncomingConnection)
        {
            pins.Add(Input(
                "unresolved-in",
                "Existing incoming link",
                AuthoringPinSemantic.Flow));
        }

        if (hasOutgoingConnection)
        {
            pins.Add(Output(
                "unresolved-out",
                "Existing outgoing link",
                AuthoringPinSemantic.Continue));
        }

        return pins.AsReadOnly();
    }

    private static AuthoringPinDefinition Input(
        string id,
        string label,
        AuthoringPinSemantic semantic) =>
        new(id, label, AuthoringPinDirection.Input, semantic);

    private static AuthoringPinDefinition Output(
        string id,
        string label,
        AuthoringPinSemantic semantic) =>
        new(id, label, AuthoringPinDirection.Output, semantic);
}
