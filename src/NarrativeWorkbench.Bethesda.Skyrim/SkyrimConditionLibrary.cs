using System.Collections.ObjectModel;
using System.Globalization;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimConditionLibrary : IConditionLibrary
{
    public const string AdapterId = "bethesda.skyrim.se";

    public static SkyrimConditionLibrary Default { get; } = new();

    private readonly IReadOnlyDictionary<string, ConditionDefinition>
        _byId;
    private readonly IReadOnlyDictionary<string, ConditionDefinition>
        _byFunction;

    public SkyrimConditionLibrary(
        IEnumerable<ConditionDefinition>? definitions = null)
    {
        var ordered = (definitions ?? CreateDefinitions())
            .OrderBy(definition => definition.Category)
            .ThenBy(definition => definition.DesignerName, StringComparer.Ordinal)
            .ThenBy(definition => definition.Id.Value, StringComparer.Ordinal)
            .ToArray();
        var duplicate = ordered
            .GroupBy(definition => definition.Id.Value, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new ArgumentException(
                $"Duplicate condition definition ID '{duplicate.Key}'.",
                nameof(definitions));
        }

        Definitions = Array.AsReadOnly(ordered);
        _byId = new ReadOnlyDictionary<string, ConditionDefinition>(
            ordered.ToDictionary(
                definition => definition.Id.Value,
                StringComparer.Ordinal));
        _byFunction = new ReadOnlyDictionary<string, ConditionDefinition>(
            ordered.ToDictionary(
                definition => definition.EngineFunctionName,
                StringComparer.Ordinal));
    }

    public IReadOnlyList<ConditionDefinition> Definitions { get; }

    public ConditionDefinition? Find(ConditionDefinitionId id) =>
        _byId.GetValueOrDefault(id.Value);

    public ConditionDefinition? FindByFunction(string functionName) =>
        string.IsNullOrWhiteSpace(functionName)
            ? null
            : _byFunction.GetValueOrDefault(functionName);

    public IReadOnlyList<ConditionDefinition> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Definitions;
        }

        var value = query.Trim();
        return Definitions.Where(definition =>
                definition.DesignerName.Contains(
                    value,
                    StringComparison.OrdinalIgnoreCase)
                || definition.EngineFunctionName.Contains(
                    value,
                    StringComparison.OrdinalIgnoreCase)
                || CategoryLabel(definition.Category).Contains(
                    value,
                    StringComparison.OrdinalIgnoreCase)
                || definition.SearchKeywords.Any(keyword =>
                    keyword.Contains(
                        value,
                        StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    public ConditionValidationResult Validate(
        ConditionInstance instance,
        string? conditionNodeId = null)
    {
        ArgumentNullException.ThrowIfNull(instance);
        var issues = new List<AuthoringValidationIssue>();
        if (instance.SupportLevel
            == ConditionSupportLevel.PartiallyRecognized)
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.Warning,
                "The imported condition is only partially recognized and "
                    + "remains read-only.",
                conditionNodeId,
                "CONDITION_PARTIAL"));
        }
        else if (instance.SupportLevel
            is ConditionSupportLevel.Unsupported
                or ConditionSupportLevel.InvalidSourceData)
        {
            issues.Add(new AuthoringValidationIssue(
                AuthoringDiagnosticSeverity.Warning,
                "The imported condition is unsupported and remains "
                    + "read-only.",
                conditionNodeId,
                "CONDITION_UNSUPPORTED"));
        }
        var definition = Find(instance.DefinitionId);
        if (definition is null)
        {
            issues.Add(Error(
                "CONDITION_DEFINITION_MISSING",
                $"Condition definition '{instance.DefinitionId}' is not "
                    + "available.",
                conditionNodeId,
                "Select a supported condition definition."));
            return new ConditionValidationResult(issues);
        }

        if (definition.SupportLevel != ConditionSupportLevel.FullyRecognized)
        {
            issues.Add(Error(
                "CONDITION_DEFINITION_UNSUPPORTED",
                $"'{definition.DesignerName}' is not editable because its "
                    + "source semantics are not fully supported.",
                conditionNodeId,
                "Retain the imported condition as read-only."));
        }

        if (!definition.SupportedRunOnTargets.Contains(instance.RunOnTarget))
        {
            issues.Add(Error(
                "CONDITION_RUN_ON_INVALID",
                $"Run-on target '{instance.RunOnTarget}' is not valid for "
                    + $"'{definition.DesignerName}'.",
                conditionNodeId,
                "Choose a supported run-on target."));
        }

        if (!definition.SupportedComparisons.Contains(
            instance.ComparisonOperator))
        {
            issues.Add(Error(
                "CONDITION_COMPARISON_INVALID",
                $"Comparison '{instance.ComparisonOperator}' is not valid "
                    + $"for '{definition.DesignerName}'.",
                conditionNodeId,
                "Choose one of the definition's supported comparisons."));
        }

        foreach (var parameter in definition.Parameters)
        {
            var value = instance.GetParameter(parameter.ParameterId);
            if (parameter.IsRequired
                && string.IsNullOrWhiteSpace(value?.Value))
            {
                issues.Add(Error(
                    "CONDITION_PARAMETER_REQUIRED",
                    $"{parameter.DisplayLabel} is required.",
                    conditionNodeId,
                    $"Complete parameter '{parameter.ParameterId}'.",
                    parameter.ParameterId));
                continue;
            }

            if (value is null)
            {
                continue;
            }

            if (value.Kind != parameter.Kind)
            {
                issues.Add(Error(
                    "CONDITION_PARAMETER_TYPE",
                    $"{parameter.DisplayLabel} has type '{value.Kind}', but "
                        + $"'{parameter.Kind}' is required.",
                    conditionNodeId,
                    "Replace the value with the expected parameter type.",
                    parameter.ParameterId));
            }
            if (parameter.IsRequired && !value.IsResolved
                && IsIdentity(parameter.Kind))
            {
                issues.Add(Error(
                    "CONDITION_REFERENCE_UNRESOLVED",
                    $"{parameter.DisplayLabel} could not be resolved.",
                    conditionNodeId,
                    "Select a resolvable identity or alias.",
                    parameter.ParameterId));
            }
            ValidateNumber(parameter, value, conditionNodeId, issues);
        }

        if (string.IsNullOrWhiteSpace(instance.ComparisonValue))
        {
            issues.Add(Error(
                "CONDITION_COMPARISON_VALUE_REQUIRED",
                "A comparison value is required.",
                conditionNodeId,
                "Enter the value used by the comparison."));
        }
        else if (definition.Id.Value == "skyrim.relationship.rank"
            && instance.ChangeState != AuthoringChangeState.Unchanged
            && (!int.TryParse(
                    instance.ComparisonValue,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var rank)
                || rank is < -4 or > 4))
        {
            issues.Add(Error(
                "CONDITION_RELATIONSHIP_RANK_INVALID",
                "Authored relationship rank must be an integer from -4 "
                    + "through 4.",
                conditionNodeId,
                "Choose a supported relationship rank."));
        }
        else if (definition.Id.Value == "skyrim.quest.stage"
            && (!int.TryParse(
                    instance.ComparisonValue,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var stage)
                || stage < 0))
        {
            issues.Add(Error(
                "CONDITION_STAGE_INVALID",
                "Quest stage must be a non-negative integer.",
                conditionNodeId,
                "Enter a valid quest stage number."));
        }

        return new ConditionValidationResult(issues);
    }

    public ConditionInstance CreateDefault(ConditionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var values = definition.Parameters
            .Where(parameter => parameter.DefaultValue is not null)
            .Select(parameter => parameter.DefaultValue!);
        var comparison = definition.SupportedComparisons.FirstOrDefault();
        var comparisonValue = definition.ResultType == ConditionResultType.Boolean
            ? "1"
            : null;
        return new ConditionInstance(
            definition.Id,
            values,
            definition.SupportedRunOnTargets.FirstOrDefault(),
            comparison,
            comparisonValue,
            supportLevel: definition.SupportLevel);
    }

    public static string CategoryLabel(ConditionCategory category) =>
        category switch
        {
            ConditionCategory.IdentityAndActor => "Identity and Actor",
            ConditionCategory.AliasAndRole => "Alias and Role",
            ConditionCategory.Inventory => "Inventory",
            ConditionCategory.QuestProgress => "Quest Progress",
            ConditionCategory.Faction => "Faction",
            ConditionCategory.Relationship => "Relationship",
            ConditionCategory.Location => "Location",
            ConditionCategory.GlobalAndVariable => "Global and Variable",
            ConditionCategory.State => "State",
            _ => "Advanced / Unsupported",
        };

    private static IEnumerable<ConditionDefinition> CreateDefinitions()
    {
        var allComparisons = Enum.GetValues<AuthoringComparisonOperator>();
        var booleanComparisons = new[]
        {
            AuthoringComparisonOperator.Equal,
            AuthoringComparisonOperator.NotEqual,
        };
        var standardRunOn = new[]
        {
            ConditionRunOnTargetKind.Subject,
            ConditionRunOnTargetKind.Target,
            ConditionRunOnTargetKind.Reference,
            ConditionRunOnTargetKind.CombatTarget,
            ConditionRunOnTargetKind.LinkedReference,
            ConditionRunOnTargetKind.QuestAlias,
        };

        yield return Definition(
            "skyrim.alias.speaker-matches",
            Condition.Function.GetIsAliasRef,
            "Speaker Matches Quest Alias",
            ConditionCategory.AliasAndRole,
            "The run-on actor must fill the selected quest alias role.",
            "Condition: Speaker Must Be {alias}",
            ConditionResultType.Boolean,
            standardRunOn,
            [Alias()],
            booleanComparisons,
            ["speaker", "role", "alias"]);
        yield return Definition(
            "skyrim.identity.actor",
            Condition.Function.GetIsID,
            "Actor Identity Check",
            ConditionCategory.IdentityAndActor,
            "The run-on reference must match the selected actor or reference.",
            "Condition: Must Be {actor}",
            ConditionResultType.Boolean,
            standardRunOn,
            [Identity("actor", "Actor or reference", "NPC_", "REFR")],
            booleanComparisons,
            ["actor", "identity", "reference"]);
        yield return Definition(
            "skyrim.inventory.item-count",
            Condition.Function.GetItemCount,
            "Item Count Requirement",
            ConditionCategory.Inventory,
            "The run-on reference must possess the required item count.",
            "Condition: Requires {item}",
            ConditionResultType.Number,
            standardRunOn,
            [Identity(
                "item",
                "Item",
                "MISC",
                "WEAP",
                "ARMO",
                "BOOK",
                "ALCH",
                "INGR",
                "AMMO",
                "KEYM")],
            allComparisons,
            ["inventory", "count", "gold", "possess"]);
        yield return Definition(
            "skyrim.quest.stage",
            Condition.Function.GetStage,
            "Quest Stage Comparison",
            ConditionCategory.QuestProgress,
            "The selected quest stage must satisfy the comparison.",
            "Condition: {quest} Stage",
            ConditionResultType.Number,
            standardRunOn,
            [Identity("quest", "Quest", "QUST")],
            allComparisons,
            ["quest", "stage", "progress"]);
        yield return Definition(
            "skyrim.quest.stage-done",
            Condition.Function.GetStageDone,
            "Quest Stage Completed",
            ConditionCategory.QuestProgress,
            "The selected quest stage must be complete or incomplete.",
            "Condition: {quest} Stage {stage}",
            ConditionResultType.Boolean,
            standardRunOn,
            [
                Identity("quest", "Quest", "QUST"),
                Number(
                    "stage",
                    "Stage",
                    ConditionParameterKind.QuestStageNumber,
                    minimum: 0),
            ],
            booleanComparisons,
            ["quest", "stage", "complete", "done"]);
        yield return Definition(
            "skyrim.quest.running",
            Condition.Function.GetQuestRunning,
            "Quest Running",
            ConditionCategory.QuestProgress,
            "The selected quest must be running or not running.",
            "Condition: {quest} Running",
            ConditionResultType.Boolean,
            standardRunOn,
            [Identity("quest", "Quest", "QUST")],
            booleanComparisons,
            ["quest", "running", "state"]);
        yield return Definition(
            "skyrim.quest.variable",
            Condition.Function.GetVMQuestVariable,
            "Quest Variable Comparison",
            ConditionCategory.GlobalAndVariable,
            "The selected quest variable must satisfy the comparison.",
            "Condition: Variable {variable}",
            ConditionResultType.Number,
            standardRunOn,
            [
                Identity("quest", "Quest", "QUST"),
                new ConditionParameterDefinition(
                    "variable",
                    "Variable name",
                    ConditionParameterKind.QuestVariableName,
                    true,
                    "The exact variable name recorded on the quest."),
            ],
            allComparisons,
            ["quest", "variable", "VM"]);
        yield return Definition(
            "skyrim.faction.membership",
            Condition.Function.GetInFaction,
            "Faction Membership",
            ConditionCategory.Faction,
            "The run-on actor must be in or outside the selected faction.",
            "Condition: Faction {faction}",
            ConditionResultType.Boolean,
            standardRunOn,
            [Identity("faction", "Faction", "FACT")],
            booleanComparisons,
            ["faction", "membership", "member"]);
        yield return Definition(
            "skyrim.relationship.rank",
            Condition.Function.GetRelationshipRank,
            "Relationship Rank",
            ConditionCategory.Relationship,
            "The run-on actor's relationship with the other actor must meet "
                + "the required rank.",
            "Condition: Relationship with {otherActor}",
            ConditionResultType.Number,
            standardRunOn,
            [Identity("otherActor", "Other actor", "NPC_", "REFR")],
            allComparisons,
            ["relationship", "rank", "friend", "ally", "lover"]);
        yield return Definition(
            "skyrim.location.distance",
            Condition.Function.GetDistance,
            "Distance Comparison",
            ConditionCategory.Location,
            "The run-on reference's distance to the selected placed "
                + "reference or object must satisfy the comparison.",
            "Condition: Distance to {target}",
            ConditionResultType.Number,
            standardRunOn,
            [Identity("target", "Reference or object")],
            allComparisons,
            ["location", "distance", "range", "reference"]);
        yield return Definition(
            "skyrim.location.cell",
            Condition.Function.GetInCell,
            "Cell Membership",
            ConditionCategory.Location,
            "The run-on reference must be in the selected cell.",
            "Condition: In Cell {cell}",
            ConditionResultType.Boolean,
            standardRunOn,
            [Identity("cell", "Cell", "CELL")],
            booleanComparisons,
            ["location", "cell", "membership"]);
        yield return Definition(
            "skyrim.location.current",
            Condition.Function.GetIsEditorLocation,
            "Editor Location",
            ConditionCategory.Location,
            "The run-on reference's editor location must match the selected location.",
            "Condition: Editor Location {location}",
            ConditionResultType.Boolean,
            standardRunOn,
            [Identity("location", "Location", "LCTN")],
            booleanComparisons,
            ["location", "editor", "current"]);
        yield return Definition(
            "skyrim.location.in-current",
            Condition.Function.GetInCurrentLoc,
            "In Current Location",
            ConditionCategory.Location,
            "The run-on reference must be in the selected current location.",
            "Condition: In Location {location}",
            ConditionResultType.Boolean,
            standardRunOn,
            [Identity("location", "Location", "LCTN")],
            booleanComparisons,
            ["location", "current", "parent"]);
        yield return Definition(
            "skyrim.location.alias",
            Condition.Function.GetIsEditorLocAlias,
            "Editor Location Alias",
            ConditionCategory.Location,
            "The run-on reference's editor location must fill the selected location alias.",
            "Condition: Editor Location Alias {alias}",
            ConditionResultType.Boolean,
            standardRunOn,
            [Alias()],
            booleanComparisons,
            ["location", "alias", "role"]);
        yield return Definition(
            "skyrim.location.in-current-alias",
            Condition.Function.GetInCurrentLocAlias,
            "In Current Location Alias",
            ConditionCategory.Location,
            "The current location must fill the selected location alias.",
            "Condition: In Location Alias {alias}",
            ConditionResultType.Boolean,
            standardRunOn,
            [Alias()],
            booleanComparisons,
            ["location", "alias", "current"]);
        yield return Definition(
            "skyrim.global.value",
            Condition.Function.GetGlobalValue,
            "Global Value Comparison",
            ConditionCategory.GlobalAndVariable,
            "The selected global value must satisfy the comparison.",
            "Condition: Global {global}",
            ConditionResultType.Number,
            standardRunOn,
            [Identity("global", "Global", "GLOB")],
            allComparisons,
            ["global", "state", "value"]);
    }

    private static ConditionDefinition Definition(
        string id,
        Condition.Function function,
        string name,
        ConditionCategory category,
        string summary,
        string title,
        ConditionResultType resultType,
        IEnumerable<ConditionRunOnTargetKind> runOn,
        IEnumerable<ConditionParameterDefinition> parameters,
        IEnumerable<AuthoringComparisonOperator> comparisons,
        IEnumerable<string> keywords) =>
        new(
            new ConditionDefinitionId(id),
            AdapterId,
            function.ToString(),
            name,
            category,
            summary,
            title,
            resultType,
            runOn,
            parameters,
            comparisons,
            searchKeywords: keywords,
            futureExportMetadata:
                "Reserved for verified CTDA export metadata; no writer exists.");

    private static ConditionParameterDefinition Identity(
        string id,
        string label,
        params string[] recordTypes) =>
        new(
            id,
            label,
            KindFor(id),
            true,
            $"Select a {label.ToLowerInvariant()} identity. Unresolved raw "
                + "identities remain visible.",
            recordTypes,
            aliasesAllowed: false);

    private static ConditionParameterDefinition Alias() =>
        new(
            "alias",
            "Quest alias",
            ConditionParameterKind.QuestAlias,
            true,
            "A numeric alias ID from the currently selected quest. The alias "
                + "is a role and is not replaced by its filled reference.",
            aliasesAllowed: true);

    private static ConditionParameterDefinition Number(
        string id,
        string label,
        ConditionParameterKind kind =
            ConditionParameterKind.NumericLiteral,
        double? minimum = null,
        double? maximum = null) =>
        new(
            id,
            label,
            kind,
            true,
            $"Enter the numeric {label.ToLowerInvariant()}.",
            literalNumbersAllowed: true,
            minimum: minimum,
            maximum: maximum);

    private static ConditionParameterKind KindFor(string id) =>
        id switch
        {
            "quest" => ConditionParameterKind.QuestIdentity,
            "item" => ConditionParameterKind.ItemIdentity,
            "faction" => ConditionParameterKind.FactionIdentity,
            "location" => ConditionParameterKind.LocationIdentity,
            "cell" => ConditionParameterKind.LocationIdentity,
            "global" => ConditionParameterKind.GlobalIdentity,
            _ => ConditionParameterKind.ActorOrReferenceIdentity,
        };

    private static bool IsIdentity(ConditionParameterKind kind) =>
        kind is ConditionParameterKind.ActorOrReferenceIdentity
            or ConditionParameterKind.QuestIdentity
            or ConditionParameterKind.QuestAlias
            or ConditionParameterKind.ItemIdentity
            or ConditionParameterKind.FactionIdentity
            or ConditionParameterKind.LocationIdentity
            or ConditionParameterKind.GlobalIdentity;

    private static void ValidateNumber(
        ConditionParameterDefinition definition,
        ConditionParameterValue value,
        string? nodeId,
        ICollection<AuthoringValidationIssue> issues)
    {
        if (definition.Kind is not (
            ConditionParameterKind.NumericLiteral
            or ConditionParameterKind.RelationshipRank
            or ConditionParameterKind.QuestStageNumber))
        {
            if (definition.Kind == ConditionParameterKind.QuestVariableName
                && string.IsNullOrWhiteSpace(value.Value))
            {
                issues.Add(Error(
                    "CONDITION_VARIABLE_BLANK",
                    "Quest variable name cannot be blank.",
                    nodeId,
                    "Enter the exact quest variable name.",
                    definition.ParameterId));
            }
            return;
        }

        if (!double.TryParse(
            value.Value,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var number))
        {
            issues.Add(Error(
                "CONDITION_NUMBER_INVALID",
                $"{definition.DisplayLabel} must be numeric.",
                nodeId,
                "Enter a valid numeric value.",
                definition.ParameterId));
            return;
        }

        if (definition.Minimum is { } minimum && number < minimum
            || definition.Maximum is { } maximum && number > maximum)
        {
            issues.Add(Error(
                "CONDITION_NUMBER_RANGE",
                $"{definition.DisplayLabel} is outside the supported range.",
                nodeId,
                "Enter a value inside the definition's supported range.",
                definition.ParameterId));
        }
    }

    private static AuthoringValidationIssue Error(
        string code,
        string message,
        string? nodeId,
        string fixHint,
        string? parameterId = null) =>
        new(
            AuthoringDiagnosticSeverity.Error,
            message,
            nodeId,
            code,
            fixHint,
            parameterId);
}

public sealed class SkyrimConditionDecoder
{
    private readonly SkyrimConditionLibrary _library;

    public SkyrimConditionDecoder(SkyrimConditionLibrary? library = null)
    {
        _library = library ?? SkyrimConditionLibrary.Default;
    }

    public ConditionDecodeResult Decode(SkyrimTopologyElement condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (condition.Kind != SkyrimTopologyElementKind.Condition)
        {
            return Invalid(
                condition.SourceIdentifier,
                "The source topology element is not a condition.");
        }

        var metadata = NormalizeLegacyAbsentIdentities(condition.Metadata);
        if (!metadata.TryGetValue("Function", out var function)
            || string.IsNullOrWhiteSpace(function))
        {
            return Invalid(
                condition.SourceIdentifier,
                "The source condition has no function name.");
        }
        var definition = _library.FindByFunction(function);
        if (definition is null)
        {
            var mappedRecognition = metadata.GetValueOrDefault(
                "FunctionRecognition");
            var verification = SkyrimConditionVerificationCatalog.Assess(
                function);
            var structurallyRecognized = mappedRecognition == "TypedMutagen"
                || mappedRecognition is null
                    && verification.Level
                        != SkyrimConditionVerificationLevel.Unknown;
            var reasonCode = structurallyRecognized
                ? ConditionSupportReasonCode.DefinitionReadOnly
                : ConditionSupportReasonCode.UnknownFunction;
            var diagnosticCode = structurallyRecognized
                ? "CONDITION_FUNCTION_READ_ONLY"
                : "CONDITION_FUNCTION_UNSUPPORTED";
            var message = structurallyRecognized
                ? $"Condition function '{function}' is a recognized Skyrim "
                    + "CTDA, but its authoring definition is not verified."
                : $"Condition function '{function}' has no verified "
                    + "library definition.";
            var rawRunOn = ParseRunOn(
                metadata.GetValueOrDefault("RunOnType"));
            var rawComparison = HasDecodedComparison(metadata);
            var rawIdentitiesResolved = IdentityResolutionReasons(
                metadata,
                RawParameters(metadata)).Count == 0;
            return new ConditionDecodeResult(
                ConditionSupportLevel.Unsupported,
                new ConditionInstance(
                    new ConditionDefinitionId(
                        $"skyrim.unsupported.{function}"),
                    RawParameters(metadata),
                    rawRunOn,
                    ParseComparison(metadata),
                    metadata.GetValueOrDefault("ComparisonValueRaw")
                        ?? metadata.GetValueOrDefault("ComparisonValue"),
                    supportLevel: ConditionSupportLevel.Unsupported,
                    rawSource: new ConditionRawSource(function, metadata),
                    sourceIdentity: condition.SourceIdentifier,
                    changeState: AuthoringChangeState.Unchanged),
                [
                    Warning(
                        diagnosticCode,
                        message,
                        condition.SourceIdentifier),
                ],
                new ConditionMemberCapabilityAssessment(
                    function,
                    structurallyRecognized,
                    false,
                    [],
                    rawRunOn != ConditionRunOnTargetKind.Unknown,
                    rawComparison,
                    rawIdentitiesResolved,
                    HasGroupingEvidence(metadata),
                    false,
                    ConditionCapabilitySupport.Partial,
                    ConditionCapabilitySupport.Partial,
                    ConditionCapabilitySupport.None,
                    [new ConditionSupportReason(
                        reasonCode,
                        message)]));
        }

        var parameters = new List<ConditionParameterValue>();
        for (var index = 0; index < definition.Parameters.Count; index++)
        {
            var parameter = definition.Parameters[index];
            var sourceName = $"Parameter{index + 1}";
            var raw = metadata.GetValueOrDefault($"{sourceName}Identity")
                ?? metadata.GetValueOrDefault($"{sourceName}Raw");
            var display = metadata.GetValueOrDefault(
                $"{sourceName}Display");
            if (!string.IsNullOrWhiteSpace(raw)
                || !string.IsNullOrWhiteSpace(display))
            {
                parameters.Add(new ConditionParameterValue(
                    parameter.ParameterId,
                    parameter.Kind,
                    raw ?? display,
                    display,
                    IsParameterResolved(parameter.Kind, raw, display),
                    SourcePlugin(raw),
                    parameter.AllowedIdentityRecordTypes.FirstOrDefault()));
            }
        }

        var comparisonSource = metadata.GetValueOrDefault(
                "ComparisonOperatorSymbol")
            ?? metadata.GetValueOrDefault("ComparisonOperator");
        var hasComparison = ConditionComparisonSemantics.TryParse(
            comparisonSource,
            out var comparison);
        var comparisonValue = metadata.GetValueOrDefault(
                "ComparisonValueRaw")
            ?? metadata.GetValueOrDefault("ComparisonValue");
        var runOn = ParseRunOn(metadata.GetValueOrDefault("RunOnType"));
        var support = definition.SupportLevel;
        var missing = definition.Parameters
            .Where(parameter => parameter.IsRequired)
            .Where(parameter => parameters.All(value =>
                value.ParameterId != parameter.ParameterId
                || string.IsNullOrWhiteSpace(value.Value)))
            .Select(parameter => parameter.DisplayLabel)
            .ToArray();
        var diagnostics = new List<AuthoringValidationIssue>();
        if (missing.Length > 0
            || string.IsNullOrWhiteSpace(comparisonValue)
            || !hasComparison
            || !definition.SupportedRunOnTargets.Contains(runOn))
        {
            support = ConditionSupportLevel.PartiallyRecognized;
            diagnostics.Add(Warning(
                "CONDITION_PARTIAL",
                $"'{function}' matched the library, but required source data "
                    + "is missing: "
                    + string.Join(
                        ", ",
                        missing.Append(
                            string.IsNullOrWhiteSpace(comparisonValue)
                                ? "comparison value"
                                : !hasComparison
                                    ? "comparison operator"
                                    : !definition.SupportedRunOnTargets
                                        .Contains(runOn)
                                        ? "run-on target"
                                        : null)
                        .Where(value => value is not null)),
                condition.SourceIdentifier));
        }

        var instance = new ConditionInstance(
            definition.Id,
            parameters,
            runOn,
            comparison,
            comparisonValue,
            supportLevel: support,
            rawSource: new ConditionRawSource(function, metadata),
            sourceIdentity: condition.SourceIdentifier,
            changeState: AuthoringChangeState.Unchanged);
        var parametersDecoded = missing.Length == 0
            && RawParameterCount(metadata) <= definition.Parameters.Count;
        var runOnDecoded = runOn != ConditionRunOnTargetKind.Unknown;
        var runOnSupported = definition.SupportedRunOnTargets.Contains(runOn);
        var comparisonDecoded = hasComparison
            && !string.IsNullOrWhiteSpace(comparisonValue)
            && !string.Equals(comparisonValue, "Unknown",
                StringComparison.OrdinalIgnoreCase);
        var identityReasons = IdentityResolutionReasons(
            metadata,
            parameters);
        var identitiesResolved = identityReasons.Count == 0;
        var groupingPreserved = HasGroupingEvidence(metadata);
        var reasons = new List<ConditionSupportReason>();
        if (!parametersDecoded)
        {
            reasons.Add(new ConditionSupportReason(
                missing.Length > 0
                    ? ConditionSupportReasonCode.MissingRequiredData
                    : ConditionSupportReasonCode.ParameterTyping,
                missing.Length > 0
                    ? "One or more required parameters are missing."
                    : "One or more source parameters cannot be assigned a verified parameter type."));
        }
        if (!runOnDecoded || !runOnSupported)
        {
            reasons.Add(new ConditionSupportReason(
                ConditionSupportReasonCode.UnsupportedRunOn,
                !runOnDecoded
                    ? "The source run-on form could not be decoded."
                    : $"Run-on target '{runOn}' is not supported by this function definition."));
        }
        if (!comparisonDecoded)
        {
            reasons.Add(new ConditionSupportReason(
                ConditionSupportReasonCode.ComparisonDecode,
                "The comparison operator or comparison value could not be decoded."));
        }
        reasons.AddRange(identityReasons);
        if (!groupingPreserved)
        {
            reasons.Add(new ConditionSupportReason(
                ConditionSupportReasonCode.BooleanGrouping,
                "The source condition does not expose a preserved AND/OR marker."));
        }
        if (definition.SupportLevel != ConditionSupportLevel.FullyRecognized)
        {
            reasons.Add(new ConditionSupportReason(
                ConditionSupportReasonCode.DefinitionReadOnly,
                "The matched condition definition is intentionally read-only."));
        }
        var editable = reasons.Count == 0;
        var decodeSupport = !parametersDecoded || !runOnDecoded
                || !comparisonDecoded || !groupingPreserved
            ? ConditionCapabilitySupport.Partial
            : ConditionCapabilitySupport.Full;
        var explanationSupport = !identitiesResolved
                || decodeSupport != ConditionCapabilitySupport.Full
                ? ConditionCapabilitySupport.Partial
                : ConditionCapabilitySupport.Full;
        return new ConditionDecodeResult(
            support,
            instance,
            diagnostics,
            new ConditionMemberCapabilityAssessment(
                function,
                true,
                parametersDecoded,
                definition.Parameters.Select(parameter => parameter.Kind),
                runOnDecoded,
                comparisonDecoded,
                identitiesResolved,
                groupingPreserved,
                editable,
                decodeSupport,
                explanationSupport,
                editable ? ConditionCapabilitySupport.Full
                    : ConditionCapabilitySupport.None,
                reasons));
    }

    private static IEnumerable<ConditionParameterValue> RawParameters(
        IReadOnlyDictionary<string, string> metadata)
    {
        for (var index = 1; index <= 2; index++)
        {
            var raw = metadata.GetValueOrDefault($"Parameter{index}Identity")
                ?? metadata.GetValueOrDefault($"Parameter{index}Raw");
            var display = metadata.GetValueOrDefault($"Parameter{index}Display");
            if (!string.IsNullOrWhiteSpace(raw)
                || !string.IsNullOrWhiteSpace(display))
            {
                yield return new(
                    $"parameter{index}",
                    ConditionParameterKind.ActorOrReferenceIdentity,
                    raw ?? display,
                    display,
                    !string.IsNullOrWhiteSpace(display)
                        && !IsUnresolved(display),
                    SourcePlugin(raw));
            }
        }
    }

    private static AuthoringComparisonOperator ParseComparison(
        IReadOnlyDictionary<string, string> metadata) =>
        ConditionComparisonSemantics.TryParse(
            metadata.GetValueOrDefault("ComparisonOperatorSymbol")
            ?? metadata.GetValueOrDefault("ComparisonOperator"),
            out var value)
                ? value
                : AuthoringComparisonOperator.Equal;

    private static ConditionRunOnTargetKind ParseRunOn(string? value) =>
        value?.Replace(" ", string.Empty, StringComparison.OrdinalIgnoreCase)
            switch
            {
                "Subject" => ConditionRunOnTargetKind.Subject,
                "Target" => ConditionRunOnTargetKind.Target,
                "Reference" => ConditionRunOnTargetKind.Reference,
                "CombatTarget" => ConditionRunOnTargetKind.CombatTarget,
                "LinkedReference" => ConditionRunOnTargetKind.LinkedReference,
                "QuestAlias" => ConditionRunOnTargetKind.QuestAlias,
                "PackageData" => ConditionRunOnTargetKind.PackageData,
                "EventData" => ConditionRunOnTargetKind.EventData,
                _ => ConditionRunOnTargetKind.Unknown,
            };

    private static ConditionDecodeResult Invalid(
        string sourceIdentity,
        string message) =>
        new(
            ConditionSupportLevel.InvalidSourceData,
            null,
            [
                new AuthoringValidationIssue(
                    AuthoringDiagnosticSeverity.Error,
                    message,
                    sourceIdentity,
                    "CONDITION_SOURCE_INVALID"),
            ],
            new ConditionMemberCapabilityAssessment(
                "(missing)",
                false,
                false,
                [],
                false,
                false,
                false,
                false,
                false,
                ConditionCapabilitySupport.None,
                ConditionCapabilitySupport.Partial,
                ConditionCapabilitySupport.None,
                [new ConditionSupportReason(
                    ConditionSupportReasonCode.DecodeFailure,
                    message)]));

    private static bool HasDecodedComparison(
        IReadOnlyDictionary<string, string> metadata) =>
        ConditionComparisonSemantics.TryParse(
            metadata.GetValueOrDefault("ComparisonOperatorSymbol")
                ?? metadata.GetValueOrDefault("ComparisonOperator"),
            out _)
        && !string.IsNullOrWhiteSpace(
            metadata.GetValueOrDefault("ComparisonValueRaw")
                ?? metadata.GetValueOrDefault("ComparisonValue"));

    private static int RawParameterCount(
        IReadOnlyDictionary<string, string> metadata) =>
        Enumerable.Range(1, 2).Count(index =>
            !string.IsNullOrWhiteSpace(metadata.GetValueOrDefault(
                $"Parameter{index}Identity"))
            || !string.IsNullOrWhiteSpace(metadata.GetValueOrDefault(
                $"Parameter{index}Raw"))
            || !string.IsNullOrWhiteSpace(metadata.GetValueOrDefault(
                $"Parameter{index}Display")));

    private static bool HasGroupingEvidence(
        IReadOnlyDictionary<string, string> metadata) =>
        bool.TryParse(metadata.GetValueOrDefault("IsOrCondition"), out _);

    private static IReadOnlyList<ConditionSupportReason>
        IdentityResolutionReasons(
        IReadOnlyDictionary<string, string> metadata,
        IEnumerable<ConditionParameterValue> parameters)
    {
        var reasons = new List<ConditionSupportReason>();
        var identityKinds = new HashSet<ConditionParameterKind>
        {
            ConditionParameterKind.ActorOrReferenceIdentity,
            ConditionParameterKind.QuestIdentity,
            ConditionParameterKind.QuestAlias,
            ConditionParameterKind.ItemIdentity,
            ConditionParameterKind.FactionIdentity,
            ConditionParameterKind.LocationIdentity,
            ConditionParameterKind.GlobalIdentity,
        };
        foreach (var prefix in new[]
        {
            "Parameter1",
            "Parameter2",
            "ComparisonValue",
            "RunOnReference",
        })
        {
            if (!Enum.TryParse<IdentityResolutionState>(
                    metadata.GetValueOrDefault($"{prefix}ResolutionState"),
                    ignoreCase: true,
                    out var state))
            {
                continue;
            }
            var diagnostic = metadata.GetValueOrDefault(
                $"{prefix}ResolutionDiagnostic");
            switch (state)
            {
                case IdentityResolutionState.Resolved:
                case IdentityResolutionState.Absent:
                    break;
                case IdentityResolutionState.MissingReferenceContext:
                case IdentityResolutionState.ExternalContextUnavailable:
                    var contextReason = MissingContextReason(
                        metadata,
                        prefix);
                    AddReason(
                        reasons,
                        contextReason,
                        diagnostic
                            ?? "A required NWREF cache is unavailable.");
                    break;
                case IdentityResolutionState.UnresolvedIdentity:
                    AddReason(
                        reasons,
                        ConditionSupportReasonCode.IdentityNotFoundInValidCache,
                        diagnostic
                            ?? "A valid NWREF cache does not contain the referenced identity.");
                    break;
                case IdentityResolutionState.InvalidIdentity:
                    AddReason(
                        reasons,
                        ConditionSupportReasonCode.InvalidIdentity,
                        diagnostic
                            ?? "A referenced source identity is malformed.");
                    break;
                case IdentityResolutionState.UnsupportedIdentityKind:
                    AddReason(
                        reasons,
                        ConditionSupportReasonCode.ParameterTyping,
                        diagnostic
                            ?? "The resolved record type is not supported by this condition parameter.");
                    break;
                default:
                    AddReason(
                        reasons,
                        ConditionSupportReasonCode.UnresolvedIdentity,
                        diagnostic
                            ?? "The legacy identity resolution state is unknown.");
                    break;
            }
        }

        for (var index = 1; index <= 2; index++)
        {
            var prefix = $"Parameter{index}";
            if (!metadata.ContainsKey($"{prefix}ResolutionState")
                && metadata.ContainsKey($"{prefix}Identity")
                && (string.IsNullOrWhiteSpace(metadata.GetValueOrDefault(
                        $"{prefix}Display"))
                    || IsUnresolved(metadata.GetValueOrDefault(
                        $"{prefix}Display"))))
            {
                AddReason(
                    reasons,
                    ConditionSupportReasonCode.UnresolvedIdentity,
                    "At least one legacy parameter identity remains unresolved.");
            }
        }
        if (!metadata.ContainsKey("ComparisonValueResolutionState")
            && metadata.ContainsKey("ComparisonValueIdentity")
            && (string.IsNullOrWhiteSpace(metadata.GetValueOrDefault(
                    "ComparisonValueTechnical"))
                || IsUnresolved(metadata.GetValueOrDefault(
                    "ComparisonValue"))))
        {
            AddReason(
                reasons,
                ConditionSupportReasonCode.UnresolvedIdentity,
                "The legacy comparison identity remains unresolved.");
        }
        if (!metadata.ContainsKey("RunOnReferenceResolutionState")
            && metadata.ContainsKey("RunOnReference")
            && !SerializedSourceIdentity.IsAbsent(
                metadata.GetValueOrDefault("RunOnReference"))
            && (!metadata.ContainsKey("RunOnReferenceDisplay")
                || IsUnresolved(metadata.GetValueOrDefault(
                    "RunOnReferenceDisplay"))))
        {
            AddReason(
                reasons,
                ConditionSupportReasonCode.UnresolvedIdentity,
                "The legacy explicit run-on identity remains unresolved.");
        }
        if (parameters.Any(parameter => identityKinds.Contains(parameter.Kind)
            && !parameter.IsResolved)
            && reasons.Count == 0)
        {
            AddReason(
                reasons,
                ConditionSupportReasonCode.UnresolvedIdentity,
                "At least one referenced identity remains unresolved.");
        }

        return reasons;
    }

    private static ConditionSupportReasonCode MissingContextReason(
        IReadOnlyDictionary<string, string> metadata,
        string prefix) => metadata.GetValueOrDefault($"{prefix}CacheStatus")
            switch
            {
                nameof(ReferenceLibraryCacheStatus.SourceChanged) =>
                    ConditionSupportReasonCode.CacheStale,
                nameof(ReferenceLibraryCacheStatus.UnsupportedVersion) =>
                    ConditionSupportReasonCode.CacheUnsupportedVersion,
                null or "" => ConditionSupportReasonCode.CacheMissing,
                _ => ConditionSupportReasonCode.MissingReferenceContext,
            };

    private static void AddReason(
        ICollection<ConditionSupportReason> reasons,
        ConditionSupportReasonCode code,
        string message)
    {
        if (!reasons.Any(reason => reason.Code == code
            && reason.Message.Equals(message, StringComparison.Ordinal)))
        {
            reasons.Add(new ConditionSupportReason(code, message));
        }
    }

    private static IReadOnlyDictionary<string, string>
        NormalizeLegacyAbsentIdentities(
            IReadOnlyDictionary<string, string> source)
    {
        var normalized = new Dictionary<string, string>(
            source,
            StringComparer.Ordinal);
        foreach (var prefix in new[]
        {
            "RunOnReference",
            "Parameter1",
            "Parameter2",
            "ComparisonValue",
        })
        {
            var identityKey = prefix == "RunOnReference"
                ? prefix
                : $"{prefix}Identity";
            if (!normalized.TryGetValue(identityKey, out var value)
                || !SerializedSourceIdentity.IsAbsent(value))
            {
                continue;
            }

            normalized.Remove(identityKey);
            normalized.Remove($"{prefix}Display");
            normalized.Remove($"{prefix}Technical");
            normalized.Remove($"{prefix}CachePath");
            normalized.Remove($"{prefix}CacheStatus");
            normalized.Remove($"{prefix}ResolutionDiagnostic");
            normalized[$"{prefix}ResolutionState"] =
                IdentityResolutionState.Absent.ToString();
        }

        return normalized;
    }

    private static bool IsParameterResolved(
        ConditionParameterKind kind,
        string? raw,
        string? display)
    {
        var requiresIdentity = kind is
            ConditionParameterKind.ActorOrReferenceIdentity
            or ConditionParameterKind.QuestIdentity
            or ConditionParameterKind.QuestAlias
            or ConditionParameterKind.ItemIdentity
            or ConditionParameterKind.FactionIdentity
            or ConditionParameterKind.LocationIdentity
            or ConditionParameterKind.GlobalIdentity;
        return !requiresIdentity
            || string.IsNullOrWhiteSpace(raw)
            || !string.IsNullOrWhiteSpace(display) && !IsUnresolved(display);
    }

    private static AuthoringValidationIssue Warning(
        string code,
        string message,
        string sourceIdentity) =>
        new(
            AuthoringDiagnosticSeverity.Warning,
            message,
            sourceIdentity,
            code);

    private static bool IsUnresolved(string? value) =>
        value?.Contains("[Unresolved ", StringComparison.Ordinal) == true;

    private static string? SourcePlugin(string? identity)
    {
        if (string.IsNullOrWhiteSpace(identity))
        {
            return null;
        }
        var separator = identity.LastIndexOf(':');
        return separator >= 0 && separator + 1 < identity.Length
            ? identity[(separator + 1)..]
            : null;
    }
}

public sealed class SkyrimConditionExpressionFormatter
{
    private readonly SkyrimConditionLibrary _library;
    private readonly IIdentityResolver _resolver;

    public SkyrimConditionExpressionFormatter(
        IIdentityResolver? resolver = null,
        SkyrimConditionLibrary? library = null)
    {
        _resolver = SkyrimCanonicalIdentityResolver.Wrap(resolver);
        _library = library ?? SkyrimConditionLibrary.Default;
    }

    public ConditionExplanationResult Present(
        ConditionInstance instance,
        SkyrimQuestTopology? topology = null)
    {
        ArgumentNullException.ThrowIfNull(instance);
        var plannedAlias = instance.ParameterValues.Values
            .FirstOrDefault(value =>
                value.Kind == ConditionParameterKind.QuestAlias
                && value.AliasReference is DraftAliasReference);
        if (plannedAlias is not null)
        {
            var label = plannedAlias.DisplayValue
                ?? plannedAlias.Value
                ?? "Unnamed Quest Alias";
            var isSpeakerMatch = instance.DefinitionId.Value
                == "skyrim.alias.speaker-matches";
            var plannedAction = isSpeakerMatch
                ? $"Speaker matches {label}"
                : $"Condition uses {label}";
            return new ConditionExplanationResult(
                $"Planned condition: {plannedAction}",
                isSpeakerMatch
                    ? $"The condition's run-on actor is planned to fill the "
                        + $"{label} Quest Alias."
                    : $"This condition is planned to use the {label} "
                        + "Quest Alias.",
                [
                    new ConditionPresentationDetail("Quest Alias", label),
                    new ConditionPresentationDetail(
                        "Export state",
                        "No Skyrim Alias has been allocated."),
                ],
                $"Planned: {plannedAction}",
                ConditionSupportLevel.FullyRecognized,
                [
                    "This is an authoring plan, not a generated Skyrim "
                    + "engine expression.",
                ]);
        }

        var definition = _library.Find(instance.DefinitionId);
        if (definition is null)
        {
            var raw = instance.RawSource;
            return new ConditionExplanationResult(
                $"Condition: {raw?.FunctionName ?? instance.DefinitionId.Value}",
                "This condition is preserved, but its semantics are not "
                    + "supported by the active condition library.",
                [],
                raw?.Fields.GetValueOrDefault("EngineExpression")
                    ?? $"{raw?.FunctionName ?? instance.DefinitionId.Value}(...)",
                instance.SupportLevel,
                ["Unsupported conditions remain read-only."]);
        }

        var values = definition.Parameters.ToDictionary(
            parameter => parameter.ParameterId,
            parameter => Display(
                parameter,
                instance.GetParameter(parameter.ParameterId),
                topology),
            StringComparer.Ordinal);
        var title = Expand(definition.TitleTemplate, values);
        var details = definition.Parameters
            .Select(parameter => new ConditionPresentationDetail(
                parameter.DisplayLabel,
                values[parameter.ParameterId]))
            .ToList();
        details.Add(new(
            "Comparison",
            ConditionComparisonSemantics.Label(
                instance.ComparisonOperator)));
        details.Add(new(
            "Required value",
            FormatComparisonValue(definition, instance.ComparisonValue)));
        details.Add(new("Run-on target", RunOnLabel(instance.RunOnTarget)));

        var parameterExpression = string.Join(
            ", ",
            definition.Parameters.Select(parameter =>
                values[parameter.ParameterId]));
        var comparisonValue = FormatEngineValue(
            definition,
            instance.ComparisonValue);
        var expression =
            $"{definition.EngineFunctionName}({parameterExpression}) "
            + $"{ConditionComparisonSemantics.Symbol(
                instance.ComparisonOperator)} {comparisonValue}";
        var summary = Summary(definition, instance, values);
        var diagnostics = _library.Validate(instance).Issues
            .Select(issue => issue.Message)
            .Concat(instance.SupportLevel ==
                ConditionSupportLevel.FullyRecognized
                    ? []
                    : [$"Support state: {instance.SupportLevel}."])
            .ToArray();
        return new ConditionExplanationResult(
            title,
            summary,
            details,
            expression,
            instance.SupportLevel,
            diagnostics);
    }

    private string Display(
        ConditionParameterDefinition definition,
        ConditionParameterValue? value,
        SkyrimQuestTopology? topology)
    {
        if (value is null || string.IsNullOrWhiteSpace(value.Value))
        {
            return $"[Missing {definition.DisplayLabel}]";
        }
        if (definition.Kind == ConditionParameterKind.QuestAlias
            && topology is not null
            && SkyrimQuestAliasResolver.TryResolve(
                topology,
                value.Value,
                out var alias)
            && alias is not null)
        {
            return alias.EngineLabel;
        }
        if (!string.IsNullOrWhiteSpace(value.DisplayValue))
        {
            return value.DisplayValue;
        }
        if (IsIdentity(definition.Kind))
        {
            return _resolver.ResolveDisplayLabel(value.Value);
        }
        return definition.Kind == ConditionParameterKind.RelationshipRank
            ? ConditionRelationshipRanks.Format(value.Value)
            : value.Value;
    }

    private static string Summary(
        ConditionDefinition definition,
        ConditionInstance instance,
        IReadOnlyDictionary<string, string> values)
    {
        var comparison = ConditionComparisonSemantics.Phrase(
            instance.ComparisonOperator);
        var required = FormatComparisonValue(
            definition,
            instance.ComparisonValue);
        return definition.Id.Value switch
        {
            "skyrim.alias.speaker-matches" =>
                $"The condition's run-on actor must fill the "
                + $"{values["alias"]} quest role.",
            "skyrim.identity.actor" =>
                $"The condition's run-on reference must match "
                + $"{values["actor"]}.",
            "skyrim.inventory.item-count" =>
                $"The run-on reference's count of {values["item"]} "
                + $"{comparison} {required}.",
            "skyrim.quest.stage" =>
                $"{values["quest"]}'s stage {comparison} {required}.",
            "skyrim.quest.stage-done" =>
                $"Stage {values["stage"]} of {values["quest"]} must be "
                + $"{BooleanState(instance)}.",
            "skyrim.quest.running" =>
                $"{values["quest"]} must be {BooleanState(instance)}.",
            "skyrim.quest.variable" =>
                $"{values["variable"]} on {values["quest"]} "
                + $"{comparison} {required}.",
            "skyrim.faction.membership" =>
                $"The run-on actor must "
                + $"{(BooleanExpected(instance) ? "belong to" : "not belong to")} "
                + $"{values["faction"]}.",
            "skyrim.relationship.rank" =>
                $"The run-on actor's relationship with "
                + $"{values["otherActor"]} {comparison} {required}.",
            "skyrim.location.current" or "skyrim.location.in-current" =>
                $"The run-on reference must "
                + $"{(BooleanExpected(instance) ? "be in" : "not be in")} "
                + $"{values["location"]}.",
            "skyrim.location.alias"
                or "skyrim.location.in-current-alias" =>
                $"The current location must fill the {values["alias"]} role.",
            "skyrim.global.value" =>
                $"{values["global"]} {comparison} {required}.",
            _ => definition.SummaryTemplate,
        };
    }

    private static string Expand(
        string template,
        IReadOnlyDictionary<string, string> values)
    {
        var result = template;
        foreach (var value in values)
        {
            result = result.Replace(
                $"{{{value.Key}}}",
                value.Value,
                StringComparison.Ordinal);
        }
        return result;
    }

    private static string FormatComparisonValue(
        ConditionDefinition definition,
        string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "[Missing comparison value]";
        }
        if (definition.Id.Value == "skyrim.relationship.rank")
        {
            return ConditionRelationshipRanks.Format(value);
        }
        if (definition.ResultType == ConditionResultType.Boolean
            && value is "0" or "1" or "false" or "true")
        {
            return value is "1" or "true" ? "True" : "False";
        }
        return value;
    }

    private static string FormatEngineValue(
        ConditionDefinition definition,
        string? value) =>
        definition.ResultType == ConditionResultType.Boolean
        && value is "0" or "1" or "false" or "true"
            ? value is "1" or "true" ? "true" : "false"
            : value ?? "[Missing value]";

    private static string BooleanState(ConditionInstance instance) =>
        BooleanExpected(instance) ? "true" : "false";

    private static bool BooleanExpected(ConditionInstance instance)
    {
        var value = instance.ComparisonValue is "1" or "true";
        return instance.ComparisonOperator == AuthoringComparisonOperator.NotEqual
            ? !value
            : value;
    }

    private static string RunOnLabel(ConditionRunOnTargetKind value) =>
        value switch
        {
            ConditionRunOnTargetKind.Subject => "Subject",
            ConditionRunOnTargetKind.Target => "Target",
            ConditionRunOnTargetKind.Reference => "Explicit reference",
            ConditionRunOnTargetKind.CombatTarget => "Combat target",
            ConditionRunOnTargetKind.LinkedReference => "Linked reference",
            ConditionRunOnTargetKind.QuestAlias => "Quest alias",
            ConditionRunOnTargetKind.PackageData => "Package data",
            ConditionRunOnTargetKind.EventData => "Event data",
            _ => "Unknown source-defined run-on target",
        };

    private static bool IsIdentity(ConditionParameterKind kind) =>
        kind is ConditionParameterKind.ActorOrReferenceIdentity
            or ConditionParameterKind.QuestIdentity
            or ConditionParameterKind.ItemIdentity
            or ConditionParameterKind.FactionIdentity
            or ConditionParameterKind.LocationIdentity
            or ConditionParameterKind.GlobalIdentity;
}
