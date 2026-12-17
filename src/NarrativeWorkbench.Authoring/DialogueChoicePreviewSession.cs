using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Authoring;

public enum DialogueChoicePreviewTraversalStatus
{
    Completed,
    Ambiguous,
    Blocked,
    Unresolved,
    ConditionUnknown,
    ConditionUnsupported,
    RuntimeDependent,
}

public sealed record DialogueChoicePreviewPresentation(
    bool IsVisited,
    bool IsVisible,
    bool IsEnabled,
    bool IsFaded,
    bool IsPolicyResolved,
    DialogueChoicePreviewAvailability Availability =
        DialogueChoicePreviewAvailability.NotEvaluated,
    string? AvailabilityMessage = null);

public sealed record DialogueChoicePreviewResult(
    DialogueChoicePreviewTraversalStatus Status,
    IReadOnlyList<string> TraversedNodeIds,
    DialogueMenuId? ActiveMenuId,
    string Message,
    DialogueChoicePreviewConditionGroupResult? ConditionEvaluation = null);

/// <summary>
/// Simulates only authored structural choice state. It does not evaluate
/// engine conditions or claim runtime execution behavior.
/// </summary>
public sealed class DialogueChoicePreviewSession
{
    private readonly NarrativeAuthoringDocument _document;
    private IConditionPreviewEvaluator? _conditionEvaluator;
    private readonly HashSet<string> _visited = new(StringComparer.Ordinal);

    public DialogueChoicePreviewSession(
        NarrativeAuthoringDocument document,
        IConditionPreviewEvaluator? conditionEvaluator = null)
    {
        _document = document?.Clone()
            ?? throw new ArgumentNullException(nameof(document));
        _conditionEvaluator = conditionEvaluator;
    }

    public DialogueMenuId? ActiveMenuId { get; private set; }

    public IReadOnlySet<string> VisitedChoiceNodeIds => _visited;

    public bool IsConditionEvaluationEnabled => _conditionEvaluator is not null;

    public void SetConditionEvaluator(IConditionPreviewEvaluator? evaluator)
    {
        _conditionEvaluator = evaluator;
    }

    public void Activate(DialogueMenuId menuId)
    {
        if (!_document.NarrativeFlow.DialogueMenus.Any(menu =>
            menu.MenuId == menuId))
        {
            throw new KeyNotFoundException(
                $"Dialogue menu '{menuId}' does not exist.");
        }
        ActiveMenuId = menuId;
    }

    public DialogueChoicePreviewPresentation GetPresentation(
        AuthoringDialogueMenuChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var visited = _visited.Contains(choice.ChoiceNodeId);
        var conditions = EvaluateConditions(choice.ChoiceNodeId);
        var availability = Availability(conditions);
        var isConditionUnavailable = conditions?.Evaluation.Result
            == ConditionPreviewResultKind.False;
        return choice.ReofferPolicy switch
        {
            DialogueChoiceReofferPolicy.HideAfterSelection when visited =>
                new(true, false, false, false, true, availability,
                    conditions?.Evaluation.Message),
            DialogueChoiceReofferPolicy.DisableAfterSelection when visited =>
                new(true, true, false, true, true, availability,
                    conditions?.Evaluation.Message),
            DialogueChoiceReofferPolicy.ReofferAfterReset when visited =>
                new(true, true, false, true, true, availability,
                    conditions?.Evaluation.Message),
            DialogueChoiceReofferPolicy.RemainAvailable when visited =>
                new(true, true, !isConditionUnavailable, true, true,
                    availability, conditions?.Evaluation.Message),
            DialogueChoiceReofferPolicy.Unspecified =>
                new(visited, true, !isConditionUnavailable, visited, false,
                    availability, conditions?.Evaluation.Message),
            _ => new(visited, true, !isConditionUnavailable, false, true,
                availability, conditions?.Evaluation.Message),
        };
    }

    public DialogueChoicePreviewPresentation GetPresentation(
        string choiceNodeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(choiceNodeId);
        choiceNodeId = ResolveNodeId(choiceNodeId);
        var choice = _document.NarrativeFlow.DialogueMenus
            .SelectMany(menu => menu.Choices)
            .FirstOrDefault(value => value.ChoiceNodeId == choiceNodeId);
        return choice is null
            ? new DialogueChoicePreviewPresentation(
                false,
                true,
                true,
                false,
                false)
            : GetPresentation(choice);
    }

    public DialogueChoicePreviewResult Select(string choiceNodeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(choiceNodeId);
        choiceNodeId = ResolveNodeId(choiceNodeId);
        var menu = _document.NarrativeFlow.DialogueMenus.FirstOrDefault(value =>
            value.Choices.Any(choice => choice.ChoiceNodeId == choiceNodeId))
            ?? throw new KeyNotFoundException(
                $"Dialogue choice '{choiceNodeId}' does not belong to a menu.");
        var choice = menu.Choices.First(value =>
            value.ChoiceNodeId == choiceNodeId);
        var presentation = GetPresentation(choice);
        if (!presentation.IsVisible || !presentation.IsEnabled)
        {
            if (presentation.Availability ==
                DialogueChoicePreviewAvailability.Unavailable)
            {
                var failedConditions = EvaluateConditions(choiceNodeId);
                return Result(
                    DialogueChoicePreviewTraversalStatus.Blocked,
                    [],
                    failedConditions?.Evaluation.Message
                        ?? "This choice is unavailable in the current preview state.",
                    failedConditions);
            }
            return Result(
                DialogueChoicePreviewTraversalStatus.Blocked,
                [],
                "This choice is unavailable in the current preview state.");
        }

        var initialConditions = EvaluateConditions(choiceNodeId);
        if (initialConditions is not null
            && initialConditions.Evaluation.Result
                != ConditionPreviewResultKind.True)
        {
            return Result(
                TraversalStatus(initialConditions.Evaluation.Result),
                [],
                initialConditions.Evaluation.Message,
                initialConditions);
        }

        var lastConditions = initialConditions;

        ActiveMenuId = menu.MenuId;
        _visited.Add(choiceNodeId);
        var traversed = new List<string> { choiceNodeId };
        var current = choiceNodeId;
        var seen = new HashSet<string>(StringComparer.Ordinal) { current };
        while (true)
        {
            var conditions = EvaluateConditions(current);
            lastConditions = conditions ?? lastConditions;
            if (conditions is not null
                && conditions.Evaluation.Result
                    != ConditionPreviewResultKind.True)
            {
                return Result(
                    TraversalStatus(conditions.Evaluation.Result),
                    traversed,
                    conditions.Evaluation.Message,
                    conditions);
            }

            var outgoing = _document.Connections.Where(connection =>
                    connection.SourceNodeId == current
                    && connection.Kind != ConditionConnectionKind.Gate)
                .ToArray();
            if (outgoing.Length == 0)
            {
                return Result(
                    DialogueChoicePreviewTraversalStatus.Unresolved,
                    traversed,
                    "The authored path has no structural destination.",
                    lastConditions);
            }
            if (outgoing.Length != 1)
            {
                return Result(
                    DialogueChoicePreviewTraversalStatus.Ambiguous,
                    traversed,
                    "Multiple outgoing paths exist; preview will not choose one.",
                    lastConditions);
            }

            var edge = outgoing[0];
            if (edge.Kind is ConditionConnectionKind.MenuReturn
                or ConditionConnectionKind.MenuTransition)
            {
                var targetMenu = _document.NarrativeFlow.DialogueMenus
                    .FirstOrDefault(value => value.MenuNodeId
                        == edge.TargetNodeId);
                ActiveMenuId = targetMenu?.MenuId;
                traversed.Add(edge.TargetNodeId);
                return Result(
                    DialogueChoicePreviewTraversalStatus.Completed,
                    traversed,
                    edge.Kind == ConditionConnectionKind.MenuReturn
                        ? "Path returns to the dialogue menu."
                        : "Path enters another dialogue menu.",
                    lastConditions);
            }

            traversed.Add(edge.TargetNodeId);
            var target = _document.FindNode(edge.TargetNodeId);
            if (target?.Kind == AuthoringNodeKind.Terminal)
            {
                ActiveMenuId = null;
                return Result(
                    DialogueChoicePreviewTraversalStatus.Completed,
                    traversed,
                    "Path reaches an authored terminal.",
                    lastConditions);
            }
            if (target is null || !seen.Add(target.AuthoringNodeId))
            {
                return Result(
                    DialogueChoicePreviewTraversalStatus.Unresolved,
                    traversed,
                    "Path is missing or cyclic without an explicit menu return.",
                    lastConditions);
            }
            current = target.AuthoringNodeId;
        }
    }

    public void Reset()
    {
        _visited.Clear();
        ActiveMenuId = null;
    }

    private DialogueChoicePreviewResult Result(
        DialogueChoicePreviewTraversalStatus status,
        IEnumerable<string> traversed,
        string message,
        DialogueChoicePreviewConditionGroupResult? conditions = null) => new(
            status,
            new ReadOnlyCollection<string>(traversed.ToArray()),
            ActiveMenuId,
            message,
            conditions);

    private string ResolveNodeId(string nodeId)
    {
        if (_document.FindNode(nodeId) is not null
            || _document.NarrativeFlow.DialogueMenus
                .SelectMany(menu => menu.Choices)
                .Any(choice => choice.ChoiceNodeId == nodeId))
        {
            return nodeId;
        }

        return _document.Nodes.FirstOrDefault(node =>
                string.Equals(
                    node.SourceProjectionId,
                    nodeId,
                    StringComparison.Ordinal))?.AuthoringNodeId
            ?? nodeId;
    }

    private DialogueChoicePreviewConditionGroupResult? EvaluateConditions(
        string targetNodeId)
    {
        if (_conditionEvaluator is null)
        {
            return null;
        }

        var target = _document.FindNode(targetNodeId);
        if (target is null)
        {
            return null;
        }

        var sourceIds = _document.Connections
            .Where(connection => connection.Kind == ConditionConnectionKind.Gate
                && connection.TargetNodeId == targetNodeId)
            .Select(connection => connection.SourceNodeId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (sourceIds.Length == 0)
        {
            return null;
        }

        var members = new List<(string NodeId, AuthoringConditionGroupMember Member)>();
        ConditionLogicOperator? importedOperator = null;
        foreach (var sourceId in sourceIds)
        {
            var node = _document.FindNode(sourceId);
            if (node?.ImportedConditionGroup is { } imported)
            {
                importedOperator ??= imported.Grouping;
                members.AddRange(imported.Members.Select(member =>
                    (sourceId, member)));
                continue;
            }

            if (node?.Condition is { } condition)
            {
                members.Add((sourceId, new AuthoringConditionGroupMember(
                    0,
                    condition.Instance.SourceIdentity ?? sourceId,
                    condition.Instance.SupportLevel,
                    false,
                    condition.Instance,
                    condition.Instance.RawSource?.Fields
                        .GetValueOrDefault("EngineExpression")
                        ?? condition.Instance.RawSource?.FunctionName
                        ?? condition.Instance.DefinitionId.Value)));
            }
        }

        if (members.Count == 0)
        {
            return null;
        }

        var group = _document.ConditionGroups.FirstOrDefault(value =>
            value.TargetNodeId == targetNodeId);
        var @operator = group?.Operator
            ?? importedOperator
            ?? ConditionLogicOperator.AllOf;
        var results = members
            .Select(value => new DialogueChoicePreviewConditionResult(
                value.NodeId,
                value.Member.RawExpression,
                _conditionEvaluator.Evaluate(value.Member)))
            .ToArray();
        var aggregate = Aggregate(@operator, results.Select(value =>
            value.Evaluation));
        return new DialogueChoicePreviewConditionGroupResult(
            targetNodeId,
            @operator,
            results,
            aggregate);
    }

    private static ConditionPreviewEvaluation Aggregate(
        ConditionLogicOperator @operator,
        IEnumerable<ConditionPreviewEvaluation> values)
    {
        var evaluations = values.ToArray();
        if (evaluations.Length == 0)
        {
            return new(
                ConditionPreviewResultKind.Unknown,
                "No condition evaluation evidence is available.");
        }

        if (@operator == ConditionLogicOperator.AllOf)
        {
            if (evaluations.Any(value =>
                value.Result == ConditionPreviewResultKind.False))
            {
                return new(
                    ConditionPreviewResultKind.False,
                    "Unavailable because at least one condition failed.");
            }
            if (evaluations.All(value =>
                value.Result == ConditionPreviewResultKind.True))
            {
                return new(
                    ConditionPreviewResultKind.True,
                    "Available because all conditions passed.");
            }
        }
        else
        {
            if (evaluations.Any(value =>
                value.Result == ConditionPreviewResultKind.True))
            {
                return new(
                    ConditionPreviewResultKind.True,
                    "Available because at least one condition passed.");
            }
            if (evaluations.All(value =>
                value.Result == ConditionPreviewResultKind.False))
            {
                return new(
                    ConditionPreviewResultKind.False,
                    "Unavailable because every condition failed.");
            }
        }

        if (evaluations.Any(value =>
            value.Result == ConditionPreviewResultKind.RuntimeDependent))
        {
            return new(
                ConditionPreviewResultKind.RuntimeDependent,
                "Runtime-dependent because live engine state is required.");
        }
        if (evaluations.Any(value =>
            value.Result == ConditionPreviewResultKind.Unsupported))
        {
            return new(
                ConditionPreviewResultKind.Unsupported,
                "Unsupported because one or more condition functions cannot be evaluated safely.");
        }
        return new(
            ConditionPreviewResultKind.Unknown,
            "Unknown because required preview state was not supplied.");
    }

    private static DialogueChoicePreviewAvailability Availability(
        DialogueChoicePreviewConditionGroupResult? group) =>
        group?.Evaluation.Result switch
        {
            ConditionPreviewResultKind.True =>
                DialogueChoicePreviewAvailability.Available,
            ConditionPreviewResultKind.False =>
                DialogueChoicePreviewAvailability.Unavailable,
            ConditionPreviewResultKind.Unsupported =>
                DialogueChoicePreviewAvailability.Unsupported,
            ConditionPreviewResultKind.RuntimeDependent =>
                DialogueChoicePreviewAvailability.RuntimeDependent,
            ConditionPreviewResultKind.Unknown =>
                DialogueChoicePreviewAvailability.Unknown,
            _ => DialogueChoicePreviewAvailability.NotEvaluated,
        };

    private static DialogueChoicePreviewTraversalStatus TraversalStatus(
        ConditionPreviewResultKind result) => result switch
        {
            ConditionPreviewResultKind.Unknown =>
                DialogueChoicePreviewTraversalStatus.ConditionUnknown,
            ConditionPreviewResultKind.Unsupported =>
                DialogueChoicePreviewTraversalStatus.ConditionUnsupported,
            ConditionPreviewResultKind.RuntimeDependent =>
                DialogueChoicePreviewTraversalStatus.RuntimeDependent,
            _ => DialogueChoicePreviewTraversalStatus.Blocked,
        };
}
