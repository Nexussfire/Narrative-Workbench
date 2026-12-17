namespace NarrativeWorkbench.Bethesda.Skyrim;

public static class SkyrimConditionDisplayFormatter
{
    private static readonly HashSet<string> BooleanFunctions =
        new(StringComparer.Ordinal)
        {
            "GetIsID",
            "GetIsAliasRef",
            "GetInFaction",
            "HasKeyword",
            "GetQuestRunning",
            "GetQuestCompleted",
            "IsInScene",
        };

    public static string Format(
        string function,
        IEnumerable<string> parameters,
        string comparisonOperator,
        string comparisonValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(function);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentException.ThrowIfNullOrWhiteSpace(comparisonOperator);
        ArgumentException.ThrowIfNullOrWhiteSpace(comparisonValue);

        var displayValue = BooleanFunctions.Contains(function)
            && comparisonValue is "0" or "1"
                ? comparisonValue == "1" ? "true" : "false"
                : comparisonValue;
        return $"{function}({string.Join(", ", parameters)}) "
            + $"{comparisonOperator} {displayValue}";
    }
}
