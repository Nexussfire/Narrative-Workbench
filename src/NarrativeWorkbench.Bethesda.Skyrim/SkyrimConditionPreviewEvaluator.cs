using System.Collections.ObjectModel;
using System.Globalization;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim;

/// <summary>
/// Explicit, session-only hypothetical facts used by deterministic Skyrim
/// CTDA preview. The adapter never populates this from the live game.
/// </summary>
public sealed record SkyrimPreviewState
{
    public SkyrimPreviewState(
        string? currentReferenceIdentity = null,
        string? currentLocationIdentity = null,
        IEnumerable<string>? currentLocationIdentities = null,
        IReadOnlyDictionary<string, int>? questStages = null,
        IReadOnlyDictionary<string, bool>? questRunning = null,
        IReadOnlyDictionary<string, double>? globals = null,
        IReadOnlyDictionary<string, double>? questVariables = null,
        IReadOnlyDictionary<string, bool>? completedQuestStages = null,
        IReadOnlyDictionary<string, int>? itemCounts = null,
        IReadOnlyDictionary<string, bool>? factionMembership = null,
        IReadOnlyDictionary<string, int>? relationshipRanks = null,
        IReadOnlyDictionary<string, string>? aliasBindings = null)
    {
        CurrentReferenceIdentity = Normalize(currentReferenceIdentity);
        CurrentLocationIdentity = Normalize(currentLocationIdentity);
        CurrentLocationIdentities = Set(
            (currentLocationIdentities ?? [])
                .Concat(CurrentLocationIdentity is null
                    ? []
                    : [CurrentLocationIdentity]));
        QuestStages = Map(questStages);
        QuestRunning = Map(questRunning);
        Globals = Map(globals);
        QuestVariables = Map(questVariables);
        CompletedQuestStages = Map(completedQuestStages);
        ItemCounts = Map(itemCounts);
        FactionMembership = Map(factionMembership);
        RelationshipRanks = Map(relationshipRanks);
        AliasBindings = Map(aliasBindings);
    }

    public static SkyrimPreviewState Empty { get; } = new();

    public string? CurrentReferenceIdentity { get; }

    public string? CurrentLocationIdentity { get; }

    public IReadOnlySet<string> CurrentLocationIdentities { get; }

    public IReadOnlyDictionary<string, int> QuestStages { get; }

    public IReadOnlyDictionary<string, bool> QuestRunning { get; }

    public IReadOnlyDictionary<string, double> Globals { get; }

    public IReadOnlyDictionary<string, double> QuestVariables { get; }

    public IReadOnlyDictionary<string, bool> CompletedQuestStages { get; }

    public IReadOnlyDictionary<string, int> ItemCounts { get; }

    public IReadOnlyDictionary<string, bool> FactionMembership { get; }

    public IReadOnlyDictionary<string, int> RelationshipRanks { get; }

    public IReadOnlyDictionary<string, string> AliasBindings { get; }

    public static string PairKey(string left, string right) =>
        $"{left.Trim()}\n{right.Trim()}";

    public static string QuestVariableKey(string quest, string variable) =>
        PairKey(quest, variable);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static IReadOnlySet<string> Set(IEnumerable<string> values) =>
        new HashSet<string>(
            values.Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim()),
            StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<string, T> Map<T>(
        IReadOnlyDictionary<string, T>? values) =>
        new ReadOnlyDictionary<string, T>(
            (values ?? new Dictionary<string, T>())
                .Where(pair => !string.IsNullOrWhiteSpace(pair.Key))
                .ToDictionary(
                    pair => pair.Key.Trim(),
                    pair => pair.Value,
                    StringComparer.OrdinalIgnoreCase));
}

/// <summary>
/// Evaluates only condition definitions owned by the Skyrim CTDA adapter.
/// Papyrus names and VMAD evidence are intentionally not consulted.
/// </summary>
public sealed class SkyrimConditionPreviewEvaluator : IConditionPreviewEvaluator
{
    private readonly SkyrimPreviewState _state;
    private readonly SkyrimConditionLibrary _library;

    public SkyrimConditionPreviewEvaluator(
        SkyrimPreviewState? state = null,
        SkyrimConditionLibrary? library = null)
    {
        _state = state ?? SkyrimPreviewState.Empty;
        _library = library ?? SkyrimConditionLibrary.Default;
    }

    public SkyrimPreviewState State => _state;

    public ConditionPreviewEvaluation Evaluate(
        AuthoringConditionGroupMember condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var instance = condition.Condition;
        if (instance is null)
        {
            return Unsupported(
                "Unsupported because the source condition has no decoded CTDA instance.");
        }

        if (instance.SupportLevel is ConditionSupportLevel.Unsupported
            or ConditionSupportLevel.InvalidSourceData)
        {
            return Unsupported(
                $"Unsupported because '{condition.RawExpression}' has no safe CTDA interpretation.");
        }
        if (instance.SupportLevel == ConditionSupportLevel.PartiallyRecognized)
        {
            return Unknown(
                $"Unknown because '{condition.RawExpression}' is only partially decoded.");
        }

        var definition = _library.Find(instance.DefinitionId);
        if (definition is null)
        {
            return Unsupported(
                $"Unsupported because CTDA function '{condition.RawExpression}' has no verified definition.");
        }

        if (instance.RawSource?.FunctionName is { } function
            && !function.Equals(
                definition.EngineFunctionName,
                StringComparison.OrdinalIgnoreCase))
        {
            return Unsupported(
                $"Unsupported because source function '{function}' does not match the Skyrim CTDA definition.");
        }

        if (instance.ParameterValues.Values.Any(value =>
            IsIdentity(value.Kind) && !value.IsResolved))
        {
            return Unknown(
                $"Unknown because '{condition.RawExpression}' contains an unresolved identity.");
        }

        return definition.Id.Value switch
        {
            "skyrim.identity.actor" => EvaluateActorIdentity(instance),
            "skyrim.alias.speaker-matches" => EvaluateAlias(instance),
            "skyrim.inventory.item-count" => EvaluateItemCount(instance),
            "skyrim.quest.stage" => EvaluateQuestStage(instance),
            "skyrim.quest.stage-done" => EvaluateQuestStageDone(instance),
            "skyrim.quest.running" => EvaluateQuestRunning(instance),
            "skyrim.quest.variable" => EvaluateQuestVariable(instance),
            "skyrim.faction.membership" => EvaluateFaction(instance),
            "skyrim.relationship.rank" => EvaluateRelationship(instance),
            "skyrim.location.distance" => RuntimeDependent(
                "Runtime-dependent because GetDistance requires live spatial state."),
            "skyrim.location.current" => EvaluateCurrentLocation(instance),
            "skyrim.location.in-current" => EvaluateInCurrentLocation(instance),
            "skyrim.location.alias" or "skyrim.location.in-current-alias" =>
                EvaluateLocationAlias(instance),
            "skyrim.global.value" => EvaluateGlobal(instance),
            _ => Unsupported(
                $"Unsupported because CTDA function '{definition.EngineFunctionName}' has no preview evaluator."),
        };
    }

    private ConditionPreviewEvaluation EvaluateActorIdentity(
        ConditionInstance instance)
    {
        var expected = Parameter(instance, "actor");
        if (expected is null || _state.CurrentReferenceIdentity is null)
        {
            return Unknown("Unknown because the current actor/reference was not supplied.");
        }
        return Boolean(
            _state.CurrentReferenceIdentity.Equals(
                expected,
                StringComparison.OrdinalIgnoreCase),
            instance,
            "Actor identity");
    }

    private ConditionPreviewEvaluation EvaluateAlias(ConditionInstance instance)
    {
        var alias = instance.GetParameter("alias");
        if (alias is null || _state.CurrentReferenceIdentity is null)
        {
            return Unknown("Unknown because the current actor and alias fill were not supplied.");
        }
        if (!TryAliasBinding(alias, out var binding))
        {
            return Unknown($"Unknown because alias '{alias.EffectiveDisplay}' was not supplied.");
        }
        return Boolean(
            _state.CurrentReferenceIdentity.Equals(
                binding,
                StringComparison.OrdinalIgnoreCase),
            instance,
            "Quest alias identity");
    }

    private ConditionPreviewEvaluation EvaluateItemCount(ConditionInstance instance)
    {
        var item = Parameter(instance, "item");
        if (item is null || _state.CurrentReferenceIdentity is null)
        {
            return Unknown("Unknown because the current reference or item count was not supplied.");
        }
        if (!_state.ItemCounts.TryGetValue(
                SkyrimPreviewState.PairKey(_state.CurrentReferenceIdentity, item),
                out var actual))
        {
            return Unknown($"Unknown because item count for '{item}' was not supplied.");
        }
        return Number(actual, instance, "Item count");
    }

    private ConditionPreviewEvaluation EvaluateQuestStage(ConditionInstance instance)
    {
        var quest = Parameter(instance, "quest");
        if (quest is null || !_state.QuestStages.TryGetValue(quest, out var actual))
        {
            return Unknown("Unknown because the required quest stage was not supplied.");
        }
        return Number(actual, instance, $"Quest stage for {quest}");
    }

    private ConditionPreviewEvaluation EvaluateQuestStageDone(ConditionInstance instance)
    {
        var quest = Parameter(instance, "quest");
        var stage = Parameter(instance, "stage");
        if (quest is null
            || !int.TryParse(
                stage,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var stageNumber))
        {
            return Unknown("Unknown because the quest stage-completion input is incomplete.");
        }
        var key = SkyrimPreviewState.PairKey(
            quest,
            stageNumber.ToString(CultureInfo.InvariantCulture));
        if (!_state.CompletedQuestStages.TryGetValue(key, out var actual))
        {
            return Unknown(
                $"Unknown because completion state for {quest} stage {stageNumber} was not supplied.");
        }
        return Boolean(actual, instance, "Quest stage completion");
    }

    private ConditionPreviewEvaluation EvaluateQuestRunning(ConditionInstance instance)
    {
        var quest = Parameter(instance, "quest");
        if (quest is null || !_state.QuestRunning.TryGetValue(quest, out var actual))
        {
            return Unknown("Unknown because the required quest-running state was not supplied.");
        }
        return Boolean(actual, instance, "Quest running state");
    }

    private ConditionPreviewEvaluation EvaluateQuestVariable(ConditionInstance instance)
    {
        var quest = Parameter(instance, "quest");
        var variable = Parameter(instance, "variable");
        if (quest is null
            || variable is null
            || !_state.QuestVariables.TryGetValue(
                SkyrimPreviewState.QuestVariableKey(quest, variable),
                out var actual))
        {
            return Unknown("Unknown because the required quest variable was not supplied.");
        }
        return Number(actual, instance, $"Quest variable {variable}");
    }

    private ConditionPreviewEvaluation EvaluateFaction(ConditionInstance instance)
    {
        var faction = Parameter(instance, "faction");
        if (faction is null || _state.CurrentReferenceIdentity is null)
        {
            return Unknown("Unknown because the current actor or faction state was not supplied.");
        }
        var key = SkyrimPreviewState.PairKey(_state.CurrentReferenceIdentity, faction);
        return _state.FactionMembership.TryGetValue(key, out var actual)
            ? Boolean(actual, instance, "Faction membership")
            : Unknown($"Unknown because faction membership for '{faction}' was not supplied.");
    }

    private ConditionPreviewEvaluation EvaluateRelationship(ConditionInstance instance)
    {
        var other = Parameter(instance, "otherActor");
        if (other is null || _state.CurrentReferenceIdentity is null)
        {
            return Unknown("Unknown because the current actor or relationship state was not supplied.");
        }
        var key = SkyrimPreviewState.PairKey(_state.CurrentReferenceIdentity, other);
        return _state.RelationshipRanks.TryGetValue(key, out var actual)
            ? Number(actual, instance, "Relationship rank")
            : Unknown($"Unknown because relationship rank with '{other}' was not supplied.");
    }

    private ConditionPreviewEvaluation EvaluateCurrentLocation(ConditionInstance instance)
    {
        var location = Parameter(instance, "location");
        if (location is null || _state.CurrentLocationIdentity is null)
        {
            return Unknown("Unknown because the current location was not supplied.");
        }
        return Boolean(
            _state.CurrentLocationIdentity.Equals(
                location,
                StringComparison.OrdinalIgnoreCase),
            instance,
            "Current location");
    }

    private ConditionPreviewEvaluation EvaluateInCurrentLocation(ConditionInstance instance)
    {
        var location = Parameter(instance, "location");
        if (location is null || _state.CurrentLocationIdentities.Count == 0)
        {
            return Unknown("Unknown because the current location context was not supplied.");
        }
        return Boolean(
            _state.CurrentLocationIdentities.Contains(location),
            instance,
            "Location membership");
    }

    private ConditionPreviewEvaluation EvaluateLocationAlias(ConditionInstance instance)
    {
        var alias = instance.GetParameter("alias");
        if (alias is null || _state.CurrentLocationIdentity is null)
        {
            return Unknown("Unknown because the current location and alias fill were not supplied.");
        }
        if (!TryAliasBinding(alias, out var binding))
        {
            return Unknown(
                $"Unknown because location alias '{alias.EffectiveDisplay}' was not supplied.");
        }
        return Boolean(
            _state.CurrentLocationIdentity.Equals(
                binding,
                StringComparison.OrdinalIgnoreCase),
            instance,
            "Location alias");
    }

    private ConditionPreviewEvaluation EvaluateGlobal(ConditionInstance instance)
    {
        var global = Parameter(instance, "global");
        if (global is null || !_state.Globals.TryGetValue(global, out var actual))
        {
            return Unknown("Unknown because the required global value was not supplied.");
        }
        return Number(actual, instance, $"Global value for {global}");
    }

    private bool TryAliasBinding(
        ConditionParameterValue alias,
        out string binding)
    {
        if (alias.AliasReference is SourceAliasReference source)
        {
            if (_state.AliasBindings.TryGetValue(
                    source.SourceQuestIdentity,
                    out binding!))
            {
                return true;
            }
            if (_state.AliasBindings.TryGetValue(
                    source.NumericAliasId.ToString(CultureInfo.InvariantCulture),
                    out binding!))
            {
                return true;
            }
        }
        if (alias.AliasReference is DraftAliasReference draft
            && _state.AliasBindings.TryGetValue(
                draft.AliasId.Value,
                out binding!))
        {
            return true;
        }
        return _state.AliasBindings.TryGetValue(
            alias.Value ?? string.Empty,
            out binding!);
    }

    private static string? Parameter(ConditionInstance instance, string id) =>
        instance.GetParameter(id)?.Value;

    private static ConditionPreviewEvaluation Number(
        double actual,
        ConditionInstance instance,
        string label)
    {
        if (!double.TryParse(
                instance.ComparisonValue,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var expected))
        {
            return Unknown(
                $"Unknown because {label} has no numeric comparison value.");
        }
        var result = Compare(actual, expected, instance.ComparisonOperator);
        return new(
            result
                ? ConditionPreviewResultKind.True
                : ConditionPreviewResultKind.False,
            result
                ? $"True because {label} satisfies the supplied comparison."
                : $"False because {label} does not satisfy the supplied comparison.");
    }

    private static ConditionPreviewEvaluation Boolean(
        bool actual,
        ConditionInstance instance,
        string label)
    {
        var expected = instance.ComparisonValue is "1" or "true";
        if (instance.ComparisonOperator is not
            (AuthoringComparisonOperator.Equal
                or AuthoringComparisonOperator.NotEqual))
        {
            return Unsupported(
                $"Unsupported because {label} uses a non-boolean comparison.");
        }
        var result = instance.ComparisonOperator switch
        {
            AuthoringComparisonOperator.Equal => actual == expected,
            AuthoringComparisonOperator.NotEqual => actual != expected,
            _ => false,
        };
        return new(
            result
                ? ConditionPreviewResultKind.True
                : ConditionPreviewResultKind.False,
            result
                ? $"True because {label} matches the supplied state."
                : $"False because {label} does not match the supplied state.");
    }

    private static bool Compare(
        double actual,
        double expected,
        AuthoringComparisonOperator comparison) => comparison switch
        {
            AuthoringComparisonOperator.Equal => actual == expected,
            AuthoringComparisonOperator.NotEqual => actual != expected,
            AuthoringComparisonOperator.GreaterThan => actual > expected,
            AuthoringComparisonOperator.GreaterThanOrEqual => actual >= expected,
            AuthoringComparisonOperator.LessThan => actual < expected,
            AuthoringComparisonOperator.LessThanOrEqual => actual <= expected,
            _ => false,
        };

    private static bool IsIdentity(ConditionParameterKind kind) => kind is
        ConditionParameterKind.ActorOrReferenceIdentity
            or ConditionParameterKind.QuestIdentity
            or ConditionParameterKind.QuestAlias
            or ConditionParameterKind.ItemIdentity
            or ConditionParameterKind.FactionIdentity
            or ConditionParameterKind.LocationIdentity
            or ConditionParameterKind.GlobalIdentity;

    private static ConditionPreviewEvaluation Unknown(string message) =>
        new(ConditionPreviewResultKind.Unknown, message);

    private static ConditionPreviewEvaluation Unsupported(string message) =>
        new(ConditionPreviewResultKind.Unsupported, message);

    private static ConditionPreviewEvaluation RuntimeDependent(string message) =>
        new(ConditionPreviewResultKind.RuntimeDependent, message);
}
