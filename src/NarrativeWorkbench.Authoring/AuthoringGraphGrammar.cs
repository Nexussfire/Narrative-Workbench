namespace NarrativeWorkbench.Authoring;

public sealed record AuthoringConnectionValidationResult(
    bool IsValid,
    string Code,
    string Message)
{
    public static AuthoringConnectionValidationResult Valid { get; } =
        new(true, "CONNECTION_VALID", "Connection is valid.");

    public static AuthoringConnectionValidationResult Invalid(
        string code,
        string message) =>
        new(false, code, message);
}

public interface IAuthoringConnectionPolicy
{
    AuthoringConnectionValidationResult Validate(
        NarrativeAuthoringDocument document,
        string sourceNodeId,
        string sourcePinId,
        string targetNodeId,
        string targetPinId,
        ConditionConnectionKind kind = ConditionConnectionKind.Flow);
}

public sealed class AuthoringGraphGrammar : IAuthoringConnectionPolicy
{
    public static AuthoringGraphGrammar Default { get; } = new();

    public AuthoringConnectionValidationResult Validate(
        NarrativeAuthoringDocument document,
        string sourceNodeId,
        string sourcePinId,
        string targetNodeId,
        string targetPinId,
        ConditionConnectionKind kind = ConditionConnectionKind.Flow)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (sourceNodeId == targetNodeId)
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_SELF",
                "A node cannot connect to itself.");
        }

        var source = document.FindNode(sourceNodeId);
        var target = document.FindNode(targetNodeId);
        if (source is null || target is null)
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_NODE_MISSING",
                "The connection references a missing node.");
        }

        if (source.Kind == AuthoringNodeKind.Terminal)
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_TERMINAL_OUTPUT",
                "Terminal nodes cannot emit flow.");
        }

        var sourcePin = source.Pins.FirstOrDefault(pin =>
            pin.PinId == sourcePinId);
        var targetPin = target.Pins.FirstOrDefault(pin =>
            pin.PinId == targetPinId);
        if (sourcePin is null || targetPin is null)
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_PIN_MISSING",
                "The connection references a missing pin.");
        }

        if (sourcePin.Direction != AuthoringPinDirection.Output
            || targetPin.Direction != AuthoringPinDirection.Input)
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_DIRECTION",
                "Connections must run from an output pin to an input pin.");
        }

        if (document.Connections.Any(connection =>
            connection.SourceNodeId == sourceNodeId
            && connection.SourcePinId == sourcePinId
            && connection.TargetNodeId == targetNodeId
            && connection.TargetPinId == targetPinId
            && connection.Kind == kind))
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_DUPLICATE",
                "That connection already exists.");
        }
        if (kind == ConditionConnectionKind.Gate
            && document.Connections.Any(connection =>
                connection.Kind == ConditionConnectionKind.Gate
                && connection.SourceNodeId == sourceNodeId
                && connection.TargetNodeId == targetNodeId))
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONDITION_GATE_DUPLICATE",
                "That condition is already attached to the target.");
        }

        var relationshipValidation = ValidateRelationship(
            document,
            source,
            sourcePin,
            target,
            targetPin,
            kind);
        if (!relationshipValidation.IsValid)
        {
            return relationshipValidation;
        }

        return AuthoringConnectionValidationResult.Valid;
    }

    public AuthoringConnectionValidationResult Evaluate(
        NarrativeAuthoringDocument document,
        string sourceNodeId,
        string sourcePinId,
        string targetNodeId,
        string targetPinId) =>
        Validate(
            document,
            sourceNodeId,
            sourcePinId,
            targetNodeId,
            targetPinId,
            DetermineKind(document, sourceNodeId, sourcePinId,
                targetNodeId, targetPinId));

    public static ConditionConnectionKind DetermineKind(
        NarrativeAuthoringDocument document,
        string sourceNodeId,
        string sourcePinId,
        string targetNodeId,
        string targetPinId)
    {
        ArgumentNullException.ThrowIfNull(document);
        var sourcePin = document.FindNode(sourceNodeId)?.Pins
            .FirstOrDefault(pin => pin.PinId == sourcePinId);
        var targetPin = document.FindNode(targetNodeId)?.Pins
            .FirstOrDefault(pin => pin.PinId == targetPinId);
        return sourcePin?.Semantic == AuthoringPinSemantic.AppliesTo
                && targetPin?.Semantic == AuthoringPinSemantic.Conditions
            ? ConditionConnectionKind.Gate
            : targetPin?.Semantic == AuthoringPinSemantic.ReturnToMenu
                ? ConditionConnectionKind.MenuReturn
                : targetPin?.Semantic == AuthoringPinSemantic.EnterMenu
                    ? ConditionConnectionKind.MenuTransition
                : targetPin?.Semantic == AuthoringPinSemantic.ContinueIntoTopic
                    ? ConditionConnectionKind.ReturnOrLink
                    : targetPin?.Semantic == AuthoringPinSemantic.SceneIntoTopic
                        ? ConditionConnectionKind.Scene
                        : ConditionConnectionKind.Flow;
    }

    private static AuthoringConnectionValidationResult ValidateRelationship(
        NarrativeAuthoringDocument document,
        NarrativeAuthoringNode source,
        AuthoringPinDefinition sourcePin,
        NarrativeAuthoringNode target,
        AuthoringPinDefinition targetPin,
        ConditionConnectionKind kind)
    {
        if (kind == ConditionConnectionKind.Unresolved)
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_UNRESOLVED_READ_ONLY",
                "Unresolved source relationships are read-only evidence.");
        }

        if (kind == ConditionConnectionKind.Gate)
        {
            return sourcePin.Semantic == AuthoringPinSemantic.AppliesTo
                && targetPin.Semantic == AuthoringPinSemantic.Conditions
                    ? AuthoringConnectionValidationResult.Valid
                    : AuthoringConnectionValidationResult.Invalid(
                        "CONNECTION_GATE_PIN_INVALID",
                        "Use Applies to and Conditions pins for a condition attachment.");
        }

        if (sourcePin.Semantic == AuthoringPinSemantic.AppliesTo
            || targetPin.Semantic == AuthoringPinSemantic.Conditions)
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_RELATIONSHIP_PIN_MISMATCH",
                $"{kind} cannot use a condition attachment pin.");
        }

        if (kind == ConditionConnectionKind.ReturnOrLink)
        {
            if (target.Kind != AuthoringNodeKind.DialogueEntry
                || !target.EntryRoles.HasFlag(
                    DialogueEntryRole.ContinuationEntry))
            {
                return AuthoringConnectionValidationResult.Invalid(
                    "CONNECTION_RETURN_TARGET_INVALID",
                    "This topic is not proven to be a continuation destination.");
            }

            return sourcePin.Semantic is AuthoringPinSemantic.SelectedPath
                    or AuthoringPinSemantic.Continue
                && targetPin.Semantic
                    == AuthoringPinSemantic.ContinueIntoTopic
                    ? AuthoringConnectionValidationResult.Valid
                    : AuthoringConnectionValidationResult.Invalid(
                        "CONNECTION_RETURN_PIN_INVALID",
                        "Return/Link must enter the topic continuation pin.");
        }

        if (kind is ConditionConnectionKind.MenuReturn
            or ConditionConnectionKind.MenuTransition)
        {
            if (target.Kind != AuthoringNodeKind.DialogueMenu)
            {
                return AuthoringConnectionValidationResult.Invalid(
                    "CONNECTION_MENU_TARGET_INVALID",
                    "Menu flow must target a dialogue menu.");
            }

            var expectedTarget = kind == ConditionConnectionKind.MenuReturn
                ? AuthoringPinSemantic.ReturnToMenu
                : AuthoringPinSemantic.EnterMenu;
            if (sourcePin.Semantic is not (AuthoringPinSemantic.SelectedPath
                    or AuthoringPinSemantic.Continue
                    or AuthoringPinSemantic.Complete)
                || targetPin.Semantic != expectedTarget)
            {
                return AuthoringConnectionValidationResult.Invalid(
                    "CONNECTION_MENU_PIN_INVALID",
                    kind == ConditionConnectionKind.MenuReturn
                        ? "Return flow must enter the menu return pin."
                        : "Menu transitions must enter the menu entry pin.");
            }

            var targetMenu = document.NarrativeFlow.DialogueMenus
                .FirstOrDefault(menu => menu.MenuNodeId == target.AuthoringNodeId);
            if (targetMenu is null)
            {
                return AuthoringConnectionValidationResult.Invalid(
                    "CONNECTION_MENU_DEFINITION_MISSING",
                    "The target menu node has no authored menu definition.");
            }

            if (kind is ConditionConnectionKind.MenuReturn
                or ConditionConnectionKind.MenuTransition)
            {
                var sourceConversation = document.NarrativeFlow.Conversations
                    .FirstOrDefault(conversation => conversation.OrderedNodeIds
                        .Contains(source.AuthoringNodeId, StringComparer.Ordinal));
                if (sourceConversation?.ConversationId != targetMenu.ConversationId)
                {
                    return AuthoringConnectionValidationResult.Invalid(
                        "CONNECTION_MENU_CROSS_CONVERSATION",
                        "A menu return or transition must remain inside its owning conversation.");
                }
            }

            return AuthoringConnectionValidationResult.Valid;
        }

        if (kind == ConditionConnectionKind.Scene)
        {
            if (target.Kind != AuthoringNodeKind.DialogueEntry
                || !target.EntryRoles.HasFlag(DialogueEntryRole.SceneEntry))
            {
                return AuthoringConnectionValidationResult.Invalid(
                    "CONNECTION_SCENE_TARGET_INVALID",
                    "The target is not proven to be a scene dialogue entry.");
            }

            return sourcePin.Semantic == AuthoringPinSemantic.Complete
                && targetPin.Semantic
                    == AuthoringPinSemantic.SceneIntoTopic
                    ? AuthoringConnectionValidationResult.Valid
                    : AuthoringConnectionValidationResult.Invalid(
                        "CONNECTION_SCENE_PIN_INVALID",
                        "Scene relationships must use the scene-entry pin.");
        }

        if (target.Kind == AuthoringNodeKind.DialogueEntry)
        {
            return AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_FLOW_INTO_BRANCH_ROOT",
                "Branch starting topics cannot receive continuation flow.");
        }

        var isFlowCompatible = sourcePin.Semantic is
                AuthoringPinSemantic.Start
                or AuthoringPinSemantic.Continue
                or AuthoringPinSemantic.SelectedPath
                or AuthoringPinSemantic.Complete
            && targetPin.Semantic is
                AuthoringPinSemantic.Flow
                or AuthoringPinSemantic.PresentedBy
                or AuthoringPinSemantic.EndFlow;
        return isFlowCompatible
            ? AuthoringConnectionValidationResult.Valid
            : AuthoringConnectionValidationResult.Invalid(
                "CONNECTION_INCOMPATIBLE",
                $"{sourcePin.Label} cannot connect to {targetPin.Label} as {kind}.");
    }
}

public sealed class AuthoringPlacementController
{
    public AuthoringNodeKind? ActiveNodeKind { get; private set; }

    public bool IsPlacementActive => ActiveNodeKind is not null;

    public void Select(AuthoringNodeKind kind)
    {
        if (kind is AuthoringNodeKind.QuestStageReference
            or AuthoringNodeKind.SceneTransition
            or AuthoringNodeKind.ScriptOrFragment
            or AuthoringNodeKind.Unresolved)
        {
            throw new InvalidOperationException(
                $"{kind} is not creatable in the current authoring milestone.");
        }

        ActiveNodeKind = kind;
    }

    public void Cancel() => ActiveNodeKind = null;

    public AuthoringNodeKind Consume()
    {
        var kind = ActiveNodeKind
            ?? throw new InvalidOperationException(
                "No placement tool is active.");
        ActiveNodeKind = null;
        return kind;
    }
}
