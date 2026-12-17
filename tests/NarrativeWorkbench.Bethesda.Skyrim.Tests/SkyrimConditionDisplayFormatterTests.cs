namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimConditionDisplayFormatterTests
{
    [Theory]
    [InlineData(
        "GetIsID",
        "Brynjolf",
        "==",
        "1",
        "GetIsID(Brynjolf) == true")]
    [InlineData(
        "GetStage",
        "MQ101",
        ">=",
        "50",
        "GetStage(MQ101) >= 50")]
    [InlineData(
        "GetInFaction",
        "ThievesGuildFaction",
        "==",
        "1",
        "GetInFaction(ThievesGuildFaction) == true")]
    [InlineData(
        "GetIsID",
        "[Unresolved 0001B07D:Skyrim.esm]",
        "==",
        "1",
        "GetIsID([Unresolved 0001B07D:Skyrim.esm]) == true")]
    public void FormatsResolvedAndUnresolvedConditions(
        string function,
        string parameter,
        string comparisonOperator,
        string comparisonValue,
        string expected)
    {
        var result = SkyrimConditionDisplayFormatter.Format(
            function,
            [parameter],
            comparisonOperator,
            comparisonValue);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void DoesNotInterpretUnknownNumericFunctionAsBoolean()
    {
        var result = SkyrimConditionDisplayFormatter.Format(
            "GetStageDone",
            ["MQ101", "10"],
            "==",
            "1");

        Assert.Equal("GetStageDone(MQ101, 10) == 1", result);
    }
}
