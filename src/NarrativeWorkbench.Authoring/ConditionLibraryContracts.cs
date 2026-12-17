using System.Collections.ObjectModel;
using System.Globalization;

namespace NarrativeWorkbench.Authoring;

public readonly record struct ConditionDefinitionId
{
    public ConditionDefinitionId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    public string Value { get; }

    public override string ToString() => Value;
}

public enum ConditionCategory
{
    IdentityAndActor,
    AliasAndRole,
    Inventory,
    QuestProgress,
    Faction,
    Relationship,
    Location,
    GlobalAndVariable,
    State,
    AdvancedOrUnsupported,
}

public enum ConditionParameterKind
{
    ActorOrReferenceIdentity,
    QuestIdentity,
    QuestAlias,
    ItemIdentity,
    FactionIdentity,
    LocationIdentity,
    GlobalIdentity,
    QuestVariableName,
    NumericLiteral,
    Boolean,
    RelationshipRank,
    QuestStageNumber,
    ComparisonOperator,
    RunOnTarget,
    FailOutput,
}

public enum ConditionResultType
{
    Boolean,
    Number,
}

public enum ConditionRunOnTargetKind
{
    Subject,
    Target,
    Reference,
    CombatTarget,
    LinkedReference,
    QuestAlias,
    PackageData,
    EventData,
    Unknown,
}

public enum ConditionSupportLevel
{
    FullyRecognized,
    PartiallyRecognized,
    Unsupported,
    InvalidSourceData,
}

public enum ConditionLogicOperator
{
    AllOf,
    AnyOf,
}

public enum ConditionConnectionKind
{
    Flow,
    Gate,
    ReturnOrLink,
    MenuReturn,
    MenuTransition,
    Scene,
    Unresolved,
}

public sealed record ConditionParameterValue
{
    public ConditionParameterValue(
        string parameterId,
        ConditionParameterKind kind,
        string? value,
        string? displayValue = null,
        bool isResolved = true,
        string? sourcePlugin = null,
        string? expectedRecordType = null,
        AuthoringAliasReference? aliasReference = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parameterId);
        ParameterId = parameterId.Trim();
        Kind = kind;
        Value = Normalize(value);
        DisplayValue = Normalize(displayValue);
        IsResolved = isResolved;
        SourcePlugin = Normalize(sourcePlugin);
        ExpectedRecordType = Normalize(expectedRecordType);
        AliasReference = aliasReference;
    }

    public string ParameterId { get; }

    public ConditionParameterKind Kind { get; }

    public string? Value { get; }

    public string? DisplayValue { get; }

    public bool IsResolved { get; }

    public string? SourcePlugin { get; }

    public string? ExpectedRecordType { get; }

    public AuthoringAliasReference? AliasReference { get; }

    public string EffectiveDisplay =>
        DisplayValue
        ?? (IsResolved
            ? Value ?? "(not set)"
            : $"[Unresolved {Value ?? ExpectedRecordType ?? "value"}]");

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record ConditionParameterDefinition
{
    public ConditionParameterDefinition(
        string parameterId,
        string displayLabel,
        ConditionParameterKind kind,
        bool isRequired,
        string helpText,
        IEnumerable<string>? allowedIdentityRecordTypes = null,
        bool aliasesAllowed = false,
        bool literalNumbersAllowed = false,
        bool globalsOrVariablesAllowed = false,
        ConditionParameterValue? defaultValue = null,
        double? minimum = null,
        double? maximum = null,
        string? expressionRole = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parameterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(helpText);
        ParameterId = parameterId.Trim();
        DisplayLabel = displayLabel.Trim();
        Kind = kind;
        IsRequired = isRequired;
        HelpText = helpText.Trim();
        AllowedIdentityRecordTypes = Array.AsReadOnly(
            (allowedIdentityRecordTypes ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray());
        AliasesAllowed = aliasesAllowed;
        LiteralNumbersAllowed = literalNumbersAllowed;
        GlobalsOrVariablesAllowed = globalsOrVariablesAllowed;
        DefaultValue = defaultValue;
        Minimum = minimum;
        Maximum = maximum;
        ExpressionRole = string.IsNullOrWhiteSpace(expressionRole)
            ? null
            : expressionRole.Trim();
    }

    public string ParameterId { get; }

    public string DisplayLabel { get; }

    public ConditionParameterKind Kind { get; }

    public bool IsRequired { get; }

    public string HelpText { get; }

    public IReadOnlyList<string> AllowedIdentityRecordTypes { get; }

    public bool AliasesAllowed { get; }

    public bool LiteralNumbersAllowed { get; }

    public bool GlobalsOrVariablesAllowed { get; }

    public ConditionParameterValue? DefaultValue { get; }

    public double? Minimum { get; }

    public double? Maximum { get; }

    public string? ExpressionRole { get; }
}

public sealed record ConditionDefinition
{
    public ConditionDefinition(
        ConditionDefinitionId id,
        string adapterId,
        string engineFunctionName,
        string designerName,
        ConditionCategory category,
        string summaryTemplate,
        string titleTemplate,
        ConditionResultType resultType,
        IEnumerable<ConditionRunOnTargetKind> supportedRunOnTargets,
        IEnumerable<ConditionParameterDefinition> parameters,
        IEnumerable<AuthoringComparisonOperator> supportedComparisons,
        ConditionSupportLevel supportLevel =
            ConditionSupportLevel.FullyRecognized,
        IEnumerable<string>? searchKeywords = null,
        string? futureExportMetadata = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adapterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(engineFunctionName);
        ArgumentException.ThrowIfNullOrWhiteSpace(designerName);
        ArgumentException.ThrowIfNullOrWhiteSpace(summaryTemplate);
        ArgumentException.ThrowIfNullOrWhiteSpace(titleTemplate);
        Id = id;
        AdapterId = adapterId.Trim();
        EngineFunctionName = engineFunctionName.Trim();
        DesignerName = designerName.Trim();
        Category = category;
        SummaryTemplate = summaryTemplate.Trim();
        TitleTemplate = titleTemplate.Trim();
        ResultType = resultType;
        SupportedRunOnTargets = Array.AsReadOnly(
            supportedRunOnTargets.Distinct().ToArray());
        Parameters = Array.AsReadOnly(parameters.ToArray());
        SupportedComparisons = Array.AsReadOnly(
            supportedComparisons.Distinct().ToArray());
        SupportLevel = supportLevel;
        SearchKeywords = Array.AsReadOnly(
            (searchKeywords ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray());
        FutureExportMetadata = string.IsNullOrWhiteSpace(futureExportMetadata)
            ? null
            : futureExportMetadata.Trim();

        var duplicateParameter = Parameters
            .GroupBy(parameter => parameter.ParameterId, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateParameter is not null)
        {
            throw new ArgumentException(
                $"Condition definition '{id}' contains duplicate parameter "
                + $"ID '{duplicateParameter.Key}'.",
                nameof(parameters));
        }
    }

    public ConditionDefinitionId Id { get; }

    public string AdapterId { get; }

    public string EngineFunctionName { get; }

    public string DesignerName { get; }

    public ConditionCategory Category { get; }

    public string SummaryTemplate { get; }

    public string TitleTemplate { get; }

    public ConditionResultType ResultType { get; }

    public IReadOnlyList<ConditionRunOnTargetKind> SupportedRunOnTargets { get; }

    public IReadOnlyList<ConditionParameterDefinition> Parameters { get; }

    public IReadOnlyList<AuthoringComparisonOperator> SupportedComparisons
        { get; }

    public ConditionSupportLevel SupportLevel { get; }

    public IReadOnlyList<string> SearchKeywords { get; }

    public string? FutureExportMetadata { get; }

    public override string ToString() => DesignerName;
}

public sealed record ConditionRawSource
{
    public ConditionRawSource(
        string functionName,
        IReadOnlyDictionary<string, string> fields)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        ArgumentNullException.ThrowIfNull(fields);
        FunctionName = functionName.Trim();
        Fields = new ReadOnlyDictionary<string, string>(
            fields.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value,
                    StringComparer.Ordinal));
    }

    public string FunctionName { get; }

    public IReadOnlyDictionary<string, string> Fields { get; }
}

public sealed record ConditionInstance
{
    public ConditionInstance(
        ConditionDefinitionId definitionId,
        IEnumerable<ConditionParameterValue> parameterValues,
        ConditionRunOnTargetKind runOnTarget,
        AuthoringComparisonOperator comparisonOperator,
        string? comparisonValue,
        string? logicGroupId = null,
        ConditionSupportLevel supportLevel =
            ConditionSupportLevel.FullyRecognized,
        ConditionRawSource? rawSource = null,
        string? sourceIdentity = null,
        AuthoringChangeState changeState = AuthoringChangeState.New,
        string? authorNote = null)
    {
        ArgumentNullException.ThrowIfNull(parameterValues);
        DefinitionId = definitionId;
        ParameterValues = new ReadOnlyDictionary<string, ConditionParameterValue>(
            parameterValues.ToDictionary(
                parameter => parameter.ParameterId,
                StringComparer.Ordinal));
        RunOnTarget = runOnTarget;
        ComparisonOperator = comparisonOperator;
        ComparisonValue = Normalize(comparisonValue);
        LogicGroupId = Normalize(logicGroupId);
        SupportLevel = supportLevel;
        RawSource = rawSource;
        SourceIdentity = Normalize(sourceIdentity);
        ChangeState = changeState;
        AuthorNote = Normalize(authorNote);
    }

    public ConditionDefinitionId DefinitionId { get; }

    public IReadOnlyDictionary<string, ConditionParameterValue> ParameterValues
        { get; }

    public ConditionRunOnTargetKind RunOnTarget { get; }

    public AuthoringComparisonOperator ComparisonOperator { get; }

    public string? ComparisonValue { get; }

    public string? LogicGroupId { get; }

    public ConditionSupportLevel SupportLevel { get; }

    public ConditionRawSource? RawSource { get; }

    public string? SourceIdentity { get; }

    public AuthoringChangeState ChangeState { get; }

    public string? AuthorNote { get; }

    public ConditionParameterValue? GetParameter(string parameterId) =>
        ParameterValues.GetValueOrDefault(parameterId);

    public ConditionInstance WithParameter(ConditionParameterValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var values = ParameterValues.Values
            .Where(parameter => parameter.ParameterId != value.ParameterId)
            .Append(value);
        return Copy(
            parameterValues: values,
            changeState: AuthoringChangeState.Modified);
    }

    public ConditionInstance Copy(
        IEnumerable<ConditionParameterValue>? parameterValues = null,
        ConditionRunOnTargetKind? runOnTarget = null,
        AuthoringComparisonOperator? comparisonOperator = null,
        string? comparisonValue = null,
        bool preserveComparisonValue = true,
        ConditionSupportLevel? supportLevel = null,
        AuthoringChangeState? changeState = null,
        string? authorNote = null,
        bool preserveAuthorNote = true) =>
        new(
            DefinitionId,
            parameterValues ?? ParameterValues.Values,
            runOnTarget ?? RunOnTarget,
            comparisonOperator ?? ComparisonOperator,
            preserveComparisonValue ? ComparisonValue : comparisonValue,
            LogicGroupId,
            supportLevel ?? SupportLevel,
            RawSource,
            SourceIdentity,
            changeState ?? ChangeState,
            preserveAuthorNote ? AuthorNote : authorNote);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record ConditionDecodeResult(
    ConditionSupportLevel Outcome,
    ConditionInstance? Instance,
    IReadOnlyList<AuthoringValidationIssue> Diagnostics,
    ConditionMemberCapabilityAssessment? Capability = null)
{
    public bool IsEditable =>
        Capability?.IsEditable
        ?? Outcome == ConditionSupportLevel.FullyRecognized
            && Instance is not null;
}

public sealed record ConditionPresentationDetail(string Label, string Value);

public sealed record ConditionExplanationResult(
    string Title,
    string Summary,
    IReadOnlyList<ConditionPresentationDetail> Details,
    string EngineExpression,
    ConditionSupportLevel SupportLevel,
    IReadOnlyList<string> Diagnostics);

public sealed record ConditionValidationResult(
    IReadOnlyList<AuthoringValidationIssue> Issues)
{
    public bool IsValid => Issues.All(issue =>
        issue.Severity != AuthoringDiagnosticSeverity.Error);
}

public sealed record ConditionGroup
{
    public ConditionGroup(
        string targetNodeId,
        ConditionLogicOperator @operator,
        IEnumerable<string> orderedConditionNodeIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetNodeId);
        ArgumentNullException.ThrowIfNull(orderedConditionNodeIds);
        TargetNodeId = targetNodeId.Trim();
        Operator = @operator;
        OrderedConditionNodeIds = Array.AsReadOnly(
            orderedConditionNodeIds
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .ToArray());
    }

    public string TargetNodeId { get; }

    public ConditionLogicOperator Operator { get; }

    public IReadOnlyList<string> OrderedConditionNodeIds { get; }

    public string Summary => Operator == ConditionLogicOperator.AllOf
        ? "All conditions must pass."
        : "At least one condition must pass.";
}

public interface IConditionLibrary
{
    IReadOnlyList<ConditionDefinition> Definitions { get; }

    ConditionDefinition? Find(ConditionDefinitionId id);

    IReadOnlyList<ConditionDefinition> Search(string? query);

    ConditionValidationResult Validate(
        ConditionInstance instance,
        string? conditionNodeId = null);
}

public static class ConditionComparisonSemantics
{
    public static string Symbol(AuthoringComparisonOperator value) =>
        value switch
        {
            AuthoringComparisonOperator.Equal => "==",
            AuthoringComparisonOperator.NotEqual => "!=",
            AuthoringComparisonOperator.GreaterThan => ">",
            AuthoringComparisonOperator.GreaterThanOrEqual => ">=",
            AuthoringComparisonOperator.LessThan => "<",
            AuthoringComparisonOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                null),
        };

    public static string Label(AuthoringComparisonOperator value) =>
        value switch
        {
            AuthoringComparisonOperator.Equal => "Equal to",
            AuthoringComparisonOperator.NotEqual => "Not equal to",
            AuthoringComparisonOperator.GreaterThan => "Greater than",
            AuthoringComparisonOperator.GreaterThanOrEqual =>
                "Greater than or equal to",
            AuthoringComparisonOperator.LessThan => "Less than",
            AuthoringComparisonOperator.LessThanOrEqual =>
                "Less than or equal to",
            _ => value.ToString(),
        };

    public static string Phrase(AuthoringComparisonOperator value) =>
        value switch
        {
            AuthoringComparisonOperator.Equal => "equals",
            AuthoringComparisonOperator.NotEqual => "does not equal",
            AuthoringComparisonOperator.GreaterThan => "is more than",
            AuthoringComparisonOperator.GreaterThanOrEqual => "is at least",
            AuthoringComparisonOperator.LessThan => "is fewer than",
            AuthoringComparisonOperator.LessThanOrEqual => "is at most",
            _ => value.ToString(),
        };

    public static bool TryParse(string? value, out AuthoringComparisonOperator result)
    {
        result = value switch
        {
            "==" or "EqualTo" or "Equal" =>
                AuthoringComparisonOperator.Equal,
            "!=" or "NotEqualTo" or "NotEqual" =>
                AuthoringComparisonOperator.NotEqual,
            ">" or "GreaterThan" =>
                AuthoringComparisonOperator.GreaterThan,
            ">=" or "GreaterThanOrEqualTo" or "GreaterThanOrEqual" =>
                AuthoringComparisonOperator.GreaterThanOrEqual,
            "<" or "LessThan" =>
                AuthoringComparisonOperator.LessThan,
            "<=" or "LessThanOrEqualTo" or "LessThanOrEqual" =>
                AuthoringComparisonOperator.LessThanOrEqual,
            _ => default,
        };
        return value is "==" or "EqualTo" or "Equal"
            or "!=" or "NotEqualTo" or "NotEqual"
            or ">" or "GreaterThan"
            or ">=" or "GreaterThanOrEqualTo" or "GreaterThanOrEqual"
            or "<" or "LessThan"
            or "<=" or "LessThanOrEqualTo" or "LessThanOrEqual";
    }
}

public static class ConditionRelationshipRanks
{
    private static readonly IReadOnlyDictionary<int, string> Labels =
        new ReadOnlyDictionary<int, string>(
            new Dictionary<int, string>
            {
                [-4] = "Archnemesis",
                [-3] = "Enemy",
                [-2] = "Foe",
                [-1] = "Rival",
                [0] = "Acquaintance",
                [1] = "Friend",
                [2] = "Confidant",
                [3] = "Ally",
                [4] = "Lover",
            });

    public static bool TryGetLabel(int rank, out string? label) =>
        Labels.TryGetValue(rank, out label);

    public static string Format(string value) =>
        int.TryParse(
            value,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var rank)
        && TryGetLabel(rank, out var label)
            ? $"{label} ({rank})"
            : value;
}
