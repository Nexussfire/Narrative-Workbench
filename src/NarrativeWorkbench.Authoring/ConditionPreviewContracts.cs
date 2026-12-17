namespace NarrativeWorkbench.Authoring;

/// <summary>
/// The result of evaluating one condition against explicitly supplied
/// hypothetical preview state. These values are deliberately not booleans:
/// incomplete knowledge must not be presented as a failed condition.
/// </summary>
public enum ConditionPreviewResultKind
{
    True,
    False,
    Unknown,
    Unsupported,
    RuntimeDependent,
}

public sealed record ConditionPreviewEvaluation(
    ConditionPreviewResultKind Result,
    string Message)
{
    public bool IsDeterministic => Result is
        ConditionPreviewResultKind.True
            or ConditionPreviewResultKind.False;
}

public sealed record DialogueChoicePreviewConditionResult(
    string ConditionNodeId,
    string Expression,
    ConditionPreviewEvaluation Evaluation);

public sealed record DialogueChoicePreviewConditionGroupResult(
    string TargetNodeId,
    ConditionLogicOperator Operator,
    IReadOnlyList<DialogueChoicePreviewConditionResult> Conditions,
    ConditionPreviewEvaluation Evaluation);

public enum DialogueChoicePreviewAvailability
{
    NotEvaluated,
    Available,
    Unavailable,
    Unknown,
    Unsupported,
    RuntimeDependent,
}

/// <summary>
/// Adapter-owned evaluation callback used by the engine-neutral structural
/// choice preview. The callback receives preserved source/authoring condition
/// metadata and must never execute engine code.
/// </summary>
public interface IConditionPreviewEvaluator
{
    ConditionPreviewEvaluation Evaluate(
        AuthoringConditionGroupMember condition);
}
