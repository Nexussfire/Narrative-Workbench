using System.Globalization;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimConditionExplanationService
{
    private readonly SkyrimConditionLibrary _library =
        SkyrimConditionLibrary.Default;
    private readonly SkyrimConditionDecoder _decoder = new();
    private readonly SkyrimConditionExpressionFormatter _formatter = new();

    public NarrativeExplanation Explain(
        SkyrimTopologyElement condition,
        SkyrimQuestTopology? topology = null)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (condition.Kind != SkyrimTopologyElementKind.Condition)
        {
            throw new ArgumentException(
                "Only condition topology elements can be explained.",
                nameof(condition));
        }

        var metadata = condition.Metadata;
        var decoded = _decoder.Decode(condition);
        var instance = decoded.Instance;
        var definition = instance is null
            ? null
            : _library.Find(instance.DefinitionId);
        var function = definition?.EngineFunctionName
            ?? instance?.RawSource?.FunctionName
            ?? Value(metadata, "Function", "Unknown");
        var sourceExpression = instance is not null
            ? instance.RawSource?.Fields.GetValueOrDefault(
                "EngineExpression")
                ?? _formatter.Present(instance, topology).EngineExpression
            : Value(
                metadata,
                "EngineExpression",
                StripConditionPrefix(condition.DisplayLabel));
        var comparisonOperator = instance is null
            ? Value(
                metadata,
                "ComparisonOperatorSymbol",
                Value(metadata, "ComparisonOperator", "unknown operator"))
            : ConditionComparisonSemantics.Symbol(
                instance.ComparisonOperator);
        var comparisonValue = instance?.ComparisonValue
            ?? Value(metadata, "ComparisonValue", "unknown");
        var parameters = definition is null || instance is null
            ? Enumerable.Range(1, 2)
                .Select(index => Parameter(metadata, index))
                .Where(parameter => parameter is not null)
                .Cast<ConditionParameter>()
                .ToArray()
            : definition.Parameters
                .Select((parameter, index) =>
                    StructuredParameter(
                        parameter,
                        instance.GetParameter(parameter.ParameterId),
                        metadata.GetValueOrDefault(
                            $"Parameter{index + 1}Technical")))
                .Where(parameter => parameter is not null)
                .Cast<ConditionParameter>()
                .ToArray();
        SkyrimQuestAliasResolution? alias = null;
        if (function == "GetIsAliasRef"
            && topology is not null
            && parameters.FirstOrDefault()?.Raw is { } rawAlias
            && SkyrimQuestAliasResolver.TryResolve(
                topology,
                rawAlias,
                out var resolvedAlias))
        {
            alias = resolvedAlias;
            parameters[0] = parameters[0] with
            {
                Display = alias!.EngineLabel,
                IsUnresolved = !alias.IsDefined,
            };
        }

        var expression = alias is null
            ? sourceExpression
            : SkyrimConditionDisplayFormatter.Format(
                function,
                parameters.Select(parameter => parameter.Display),
                comparisonOperator,
                comparisonValue);
        var unresolved = decoded.Outcome
                != ConditionSupportLevel.FullyRecognized
            || parameters.Any(parameter => parameter.IsUnresolved)
            || comparisonValue.Contains(
                "[Unresolved ",
                StringComparison.Ordinal);

        if (!SkyrimNarrativeDictionary.TryGet(function, out var entry)
            || entry is null)
        {
            return new NarrativeExplanation(
                $"Condition: {function}",
                "This condition uses a Bethesda function that Narrative "
                    + "Workbench does not yet translate into plain language.",
                NarrativeExplanationCategory.UnknownOrUnsupported,
                NarrativeExplanationConfidence.Unknown,
                engineExpression: expression,
                rawSourceContext: RawContext(metadata),
                warnings:
                [
                    $"Unsupported condition function: {function}. "
                        + "No narrative meaning has been inferred.",
                ]);
        }

        if (function == "GetRelationshipRank")
        {
            return ExplainRelationshipRank(
                metadata,
                parameters,
                comparisonOperator,
                comparisonValue,
                expression);
        }

        var details = alias?.CreateDetails().ToList()
            ?? parameters.Select((parameter, index) =>
                    new NarrativeExplanationDetail(
                        index < entry.ParameterRoles.Count
                            ? entry.ParameterRoles[index]
                            : $"Parameter {index + 1}",
                        parameter.Display))
                .ToList();
        details.Add(new NarrativeExplanationDetail(
            "Comparison",
            ComparisonWording(comparisonOperator)));
        details.Add(new NarrativeExplanationDetail(
            "Required value",
            ValueWording(function, comparisonValue)));

        return new NarrativeExplanation(
            $"Condition: {DynamicPurpose(
                entry,
                parameters,
                comparisonValue,
                alias,
                topology is not null
                    && IsDialogueCondition(condition, topology))}",
            Summary(
                function,
                parameters,
                comparisonOperator,
                comparisonValue,
                alias,
                topology is not null
                    && IsDialogueCondition(condition, topology)),
            entry.Category,
            unresolved
                ? NarrativeExplanationConfidence.PartiallyResolved
                : NarrativeExplanationConfidence.Resolved,
            [
                new NarrativeExplanationSection(
                    entry.DetailSection,
                    details),
            ],
            engineExpression: expression,
            rawSourceContext: RawContext(metadata).Concat(
                alias?.CreateRawContext() ?? []),
            warnings: AliasWarnings(alias, unresolved));
    }

    public static string ComparisonWording(string comparisonOperator) =>
        comparisonOperator switch
        {
            "==" => "Equal to",
            "!=" => "Not equal to",
            ">" => "Greater than",
            ">=" => "Greater than or equal to",
            "<" => "Less than",
            "<=" => "Less than or equal to",
            _ => comparisonOperator,
        };

    public static string ValueWording(string function, string value)
    {
        if (IsBooleanFunction(function) && value is "0" or "false")
        {
            return "False";
        }

        if (IsBooleanFunction(function) && value is "1" or "true")
        {
            return "True";
        }

        return double.TryParse(
            value,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var number)
            ? number.ToString("G9", CultureInfo.InvariantCulture)
            : value;
    }

    private static NarrativeExplanation ExplainRelationshipRank(
        IReadOnlyDictionary<string, string> metadata,
        IReadOnlyList<ConditionParameter> parameters,
        string comparisonOperator,
        string comparisonValue,
        string expression)
    {
        var actor = parameters.FirstOrDefault();
        var actorIsUnresolved = actor is null
            || actor.IsUnresolved;
        var actorIsPlayer = !actorIsUnresolved
            && (actor!.Technical?.Contains(
                    "PlayerRef",
                    StringComparison.OrdinalIgnoreCase)
                ?? false);
        var actorDisplay = actorIsPlayer
            ? "Player"
            : actor?.Display ?? "[Unresolved actor]";
        var actorPhrase = actorIsPlayer
            ? "the player"
            : actorIsUnresolved
                ? "an unresolved actor"
                : actorDisplay;

        var hasIntegerRank = int.TryParse(
            comparisonValue,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var rank);
        string? rankLabel = null;
        var hasKnownRank = hasIntegerRank
            && SkyrimRelationshipRank.TryGetLabel(rank, out rankLabel);
        var displayedRank = hasKnownRank
            ? rankLabel!
            : hasIntegerRank
                ? rank.ToString(CultureInfo.InvariantCulture)
                : comparisonValue;
        var runOnTarget = RunOnTarget(metadata);
        var runOnUnresolved = runOnTarget.StartsWith(
            "[Unresolved ",
            StringComparison.Ordinal);

        var details = new List<NarrativeExplanationDetail>
        {
            new("Other actor", actorDisplay),
            new(
                RelationshipDetailLabel(comparisonOperator),
                displayedRank),
            new(
                "Rank",
                hasIntegerRank
                    ? rank.ToString(CultureInfo.InvariantCulture)
                    : comparisonValue),
            new("Comparison", ComparisonWording(comparisonOperator)),
            new("Run-on target", runOnTarget),
        };
        var warnings = new List<string>();
        if (actorIsUnresolved)
        {
            warnings.Add(
                "The other actor identity could not be resolved.");
        }
        if (runOnUnresolved)
        {
            warnings.Add(
                "The condition's run-on reference could not be resolved.");
        }
        if (!hasIntegerRank)
        {
            warnings.Add(
                "The relationship comparison value is not an integer rank.");
        }

        var titleRequirement = hasKnownRank
            ? RelationshipTitleRequirement(
                comparisonOperator,
                rankLabel!)
            : $"{comparisonOperator} {displayedRank}";
        var summary = actorIsUnresolved
            ? "The run-on actor's relationship with an unresolved actor "
                + "must meet the required rank."
            : $"The run-on actor's relationship with {actorPhrase} must be "
                + $"{RelationshipSummaryRequirement(
                    comparisonOperator,
                    displayedRank,
                    hasKnownRank)}.";

        return new NarrativeExplanation(
            $"Condition: Relationship Must Be {titleRequirement}",
            summary,
            NarrativeExplanationCategory.StateCheck,
            actorIsUnresolved || runOnUnresolved || !hasIntegerRank
                ? NarrativeExplanationConfidence.PartiallyResolved
                : NarrativeExplanationConfidence.Resolved,
            [
                new NarrativeExplanationSection(
                    "What this requires",
                    details),
            ],
            engineExpression: expression,
            rawSourceContext: RawContext(metadata),
            warnings: warnings);
    }

    private static string RelationshipDetailLabel(string comparisonOperator) =>
        comparisonOperator switch
        {
            ">" or ">=" => "Minimum relationship",
            "<" or "<=" => "Maximum relationship",
            _ => "Required relationship",
        };

    private static string RelationshipTitleRequirement(
        string comparisonOperator,
        string rankLabel) =>
        comparisonOperator switch
        {
            ">" => $"Higher Than {rankLabel}",
            ">=" => $"{rankLabel} or Better",
            "==" => rankLabel,
            "<" => $"Lower Than {rankLabel}",
            "<=" => $"{rankLabel} or Lower",
            _ => $"{comparisonOperator} {rankLabel}",
        };

    private static string RelationshipSummaryRequirement(
        string comparisonOperator,
        string displayedRank,
        bool hasKnownRank) =>
        comparisonOperator switch
        {
            ">" => $"higher than {displayedRank}",
            ">=" => hasKnownRank
                ? $"{displayedRank} or higher"
                : $"rank {displayedRank} or higher",
            "==" => hasKnownRank
                ? $"exactly {displayedRank}"
                : $"exactly rank {displayedRank}",
            "<" => $"lower than {displayedRank}",
            "<=" => hasKnownRank
                ? $"{displayedRank} or lower"
                : $"rank {displayedRank} or lower",
            _ => $"a relationship rank {comparisonOperator} {displayedRank}",
        };

    private static string RunOnTarget(
        IReadOnlyDictionary<string, string> metadata)
    {
        if (metadata.GetValueOrDefault("RunOnReferenceDisplay") is { Length: > 0 }
            display)
        {
            return display;
        }

        if (metadata.GetValueOrDefault("RunOnReference") is { Length: > 0 } raw)
        {
            return $"[Unresolved {raw}]";
        }

        var runOnType = metadata.GetValueOrDefault("RunOnType")
            ?? "Unknown";
        var runOnIndex = metadata.GetValueOrDefault("RunOnTypeIndex");
        return string.IsNullOrWhiteSpace(runOnIndex)
            || runOnIndex == "0"
                ? $"{runOnType} (source-defined run-on actor)"
                : $"{runOnType} {runOnIndex} "
                    + "(source-defined run-on actor)";
    }

    private static string Summary(
        string function,
        IReadOnlyList<ConditionParameter> parameters,
        string comparisonOperator,
        string comparisonValue,
        SkyrimQuestAliasResolution? alias,
        bool isDialogueCondition)
    {
        var first = parameters.FirstOrDefault()?.Display
            ?? "the recorded value";
        var second = parameters.Skip(1).FirstOrDefault()?.Display;
        var comparison = $"{ComparisonPhrase(comparisonOperator)} "
            + ValueWording(function, comparisonValue).ToLowerInvariant();

        return function switch
        {
            "GetItemCount" =>
                $"The count of {first} on the condition's run-on target "
                + $"must be {comparison}.",
            "GetIsID" or "GetIsReference" =>
                $"The condition's run-on reference must evaluate as "
                + $"{comparison} for {first}.",
            "GetIsAliasRef" when alias is not null
                && isDialogueCondition =>
                $"This dialogue is available only when the current speaker "
                + $"fills the {alias.RoleLabel} role.",
            "GetIsAliasRef" when alias is not null =>
                $"The condition's run-on reference must fill the "
                + $"{alias.RoleLabel} role.",
            "GetIsAliasRef" =>
                $"The condition's run-on reference must match alias {first} "
                + $"with a result {comparison}.",
            "GetStage" =>
                $"Quest {first} must have a stage {comparison}.",
            "GetStageDone" =>
                $"Stage {second ?? "the recorded stage"} of quest {first} "
                + $"must evaluate as {comparison}.",
            "GetQuestRunning" =>
                $"Quest {first} must have a running state {comparison}.",
            "GetVMQuestVariable" =>
                $"Variable {second ?? "the recorded variable"} on quest "
                + $"{first} must be {comparison}.",
            "GetInFaction" =>
                $"The condition's run-on reference must have faction "
                + $"membership in {first} evaluated as {comparison}.",
            "GetDead" =>
                $"The condition's run-on reference must have a dead state "
                + $"{comparison}.",
            "GetDisabled" =>
                $"The condition's run-on reference must have a disabled state "
                + $"{comparison}.",
            "GetGlobalValue" =>
                $"Global {first} must have a value {comparison}.",
            "GetInCell" =>
                $"The condition's run-on reference must be in cell {first} "
                + $"with a result {comparison}.",
            "GetIsEditorLocation" or "GetInCurrentLoc" =>
                $"The condition's run-on reference must match location "
                + $"{first} with a result {comparison}.",
            "GetIsEditorLocAlias" or "GetInCurrentLocAlias" =>
                $"The condition's run-on reference must match location alias "
                + $"{first} with a result {comparison}.",
            _ =>
                $"The recorded {function} result must be {comparison}.",
        };
    }

    private static string DynamicPurpose(
        SkyrimNarrativeDictionaryEntry entry,
        IReadOnlyList<ConditionParameter> parameters,
        string comparisonValue,
        SkyrimQuestAliasResolution? alias,
        bool isDialogueCondition)
    {
        var subject = parameters.FirstOrDefault()?.Display;
        return entry.Function switch
        {
            "GetItemCount" when subject is not null =>
                $"{subject} Requirement",
            "GetIsAliasRef" when alias is not null
                && isDialogueCondition
                && alias.IsDefined
                && !alias.RoleLabel.StartsWith(
                    "Alias ",
                    StringComparison.Ordinal) =>
                $"Speaker Must Be {alias.RoleLabel}",
            "GetIsAliasRef" when alias is not null
                && isDialogueCondition =>
                $"Speaker Must Fill {alias.RoleLabel}",
            "GetIsAliasRef" when alias is not null =>
                $"Must Fill {alias.RoleLabel} Role",
            "GetIsAliasRef" when subject is not null =>
                $"Must Match {subject}",
            "GetStage" when subject is not null =>
                $"{subject} Stage {comparisonValue} Required",
            "GetInFaction" when subject is not null =>
                $"{subject} Membership",
            "GetVMQuestVariable" when subject is not null =>
                $"{subject} Variable State",
            _ => entry.Title,
        };
    }

    private static string ComparisonPhrase(string comparisonOperator) =>
        ComparisonWording(comparisonOperator).ToLowerInvariant();

    private static bool IsBooleanFunction(string function) =>
        function is "GetIsID"
            or "GetIsAliasRef"
            or "GetStageDone"
            or "GetQuestRunning"
            or "GetInFaction"
            or "GetDead"
            or "GetDisabled"
            or "GetIsReference"
            or "GetInCell"
            or "GetIsEditorLocation"
            or "GetIsEditorLocAlias"
            or "GetInCurrentLoc"
            or "GetInCurrentLocAlias";

    private static ConditionParameter? Parameter(
        IReadOnlyDictionary<string, string> metadata,
        int index)
    {
        var prefix = $"Parameter{index}";
        var display = metadata.GetValueOrDefault($"{prefix}Display")
            ?? metadata.GetValueOrDefault($"{prefix}Raw")
            ?? metadata.GetValueOrDefault($"{prefix}Identity");
        if (string.IsNullOrWhiteSpace(display))
        {
            return null;
        }

        return new ConditionParameter(
            display,
            metadata.GetValueOrDefault($"{prefix}Raw") ?? display,
            metadata.GetValueOrDefault($"{prefix}Identity"),
            metadata.GetValueOrDefault($"{prefix}Technical"),
            display.Contains("[Unresolved ", StringComparison.Ordinal));
    }

    private static ConditionParameter? StructuredParameter(
        ConditionParameterDefinition definition,
        ConditionParameterValue? value,
        string? technical)
    {
        if (value is null || string.IsNullOrWhiteSpace(value.Value))
        {
            return null;
        }

        return new ConditionParameter(
            value.EffectiveDisplay,
            value.Value,
            IsIdentity(definition.Kind) ? value.Value : null,
            technical ?? value.DisplayValue,
            !value.IsResolved);
    }

    private static bool IsIdentity(ConditionParameterKind kind) =>
        kind is ConditionParameterKind.ActorOrReferenceIdentity
            or ConditionParameterKind.QuestIdentity
            or ConditionParameterKind.QuestAlias
            or ConditionParameterKind.ItemIdentity
            or ConditionParameterKind.FactionIdentity
            or ConditionParameterKind.LocationIdentity
            or ConditionParameterKind.GlobalIdentity;

    private static bool IsDialogueCondition(
        SkyrimTopologyElement condition,
        SkyrimQuestTopology topology)
    {
        return topology.GetIncoming(condition.SourceIdentifier)
            .Select(relationship =>
                topology.FindElement(relationship.SourceIdentifier))
            .Any(owner => owner?.Kind
                == SkyrimTopologyElementKind.DialogueInfo);
    }

    private static IEnumerable<string> AliasWarnings(
        SkyrimQuestAliasResolution? alias,
        bool unresolved)
    {
        if (alias is { IsDefined: false })
        {
            yield return $"Quest alias ID {alias.AliasId} is not defined by "
                + $"quest {alias.OwningQuest}.";
        }
        else if (unresolved)
        {
            yield return "One or more referenced identities could not be "
                + "resolved.";
        }
    }

    private static IEnumerable<string> RawContext(
        IReadOnlyDictionary<string, string> metadata)
    {
        return metadata
            .Where(pair => pair.Key != "EngineExpression")
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}: {pair.Value}");
    }

    private static string StripConditionPrefix(string displayLabel)
    {
        var separator = displayLabel.IndexOf(": ", StringComparison.Ordinal);
        return separator < 0
            ? displayLabel
            : displayLabel[(separator + 2)..];
    }

    private static string Value(
        IReadOnlyDictionary<string, string> metadata,
        string key,
        string fallback)
    {
        return metadata.TryGetValue(key, out var value)
            && !string.IsNullOrWhiteSpace(value)
                ? value
                : fallback;
    }

    private sealed record ConditionParameter(
        string Display,
        string Raw,
        string? Identity,
        string? Technical,
        bool IsUnresolved);
}
