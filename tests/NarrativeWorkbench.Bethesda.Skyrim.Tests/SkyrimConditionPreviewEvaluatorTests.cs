using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimConditionPreviewEvaluatorTests
{
    [Fact]
    public void QuestStageReturnsTrueAndFalseFromExplicitState()
    {
        var condition = Member(
            "skyrim.quest.stage",
            "GetStage",
            [Parameter("quest", ConditionParameterKind.QuestIdentity, "QuestA")],
            AuthoringComparisonOperator.GreaterThanOrEqual,
            "20");

        var trueResult = new SkyrimConditionPreviewEvaluator(
            new SkyrimPreviewState(
                questStages: new Dictionary<string, int>
                {
                    ["QuestA"] = 25,
                }))
            .Evaluate(condition);
        var falseResult = new SkyrimConditionPreviewEvaluator(
            new SkyrimPreviewState(
                questStages: new Dictionary<string, int>
                {
                    ["QuestA"] = 10,
                }))
            .Evaluate(condition);

        Assert.Equal(ConditionPreviewResultKind.True, trueResult.Result);
        Assert.Equal(ConditionPreviewResultKind.False, falseResult.Result);
    }

    [Fact]
    public void MissingStateReturnsUnknownInsteadOfFalse()
    {
        var condition = Member(
            "skyrim.global.value",
            "GetGlobalValue",
            [Parameter("global", ConditionParameterKind.GlobalIdentity, "GlobalA")],
            AuthoringComparisonOperator.Equal,
            "1");

        var result = new SkyrimConditionPreviewEvaluator().Evaluate(condition);

        Assert.Equal(ConditionPreviewResultKind.Unknown, result.Result);
        Assert.Contains("global", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnsupportedConditionRemainsUnsupported()
    {
        var instance = new ConditionInstance(
            new ConditionDefinitionId("skyrim.unsupported.GetRandomPercent"),
            [],
            ConditionRunOnTargetKind.Subject,
            AuthoringComparisonOperator.LessThan,
            "60",
            supportLevel: ConditionSupportLevel.Unsupported,
            rawSource: new ConditionRawSource("GetRandomPercent", new Dictionary<string, string>()));
        var condition = new AuthoringConditionGroupMember(
            0,
            "condition:random",
            ConditionSupportLevel.Unsupported,
            false,
            instance,
            "GetRandomPercent() < 60");

        var result = new SkyrimConditionPreviewEvaluator().Evaluate(condition);

        Assert.Equal(ConditionPreviewResultKind.Unsupported, result.Result);
    }

    [Fact]
    public void DistanceIsRuntimeDependentEvenWhenFunctionIsRecognized()
    {
        var condition = Member(
            "skyrim.location.distance",
            "GetDistance",
            [Parameter("target", ConditionParameterKind.ActorOrReferenceIdentity, "000001:Example.esp")],
            AuthoringComparisonOperator.LessThan,
            "350");

        var result = new SkyrimConditionPreviewEvaluator(
            new SkyrimPreviewState(
                currentReferenceIdentity: "000014:Skyrim.esm"))
            .Evaluate(condition);

        Assert.Equal(ConditionPreviewResultKind.RuntimeDependent, result.Result);
        Assert.Contains("GetDistance", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FunctionNameOverlapDoesNotRouteThroughPapyrus()
    {
        var condition = Member(
            "skyrim.location.distance",
            "GetDistance",
            [Parameter("target", ConditionParameterKind.ActorOrReferenceIdentity, "000001:Example.esp")],
            AuthoringComparisonOperator.LessThan,
            "350");

        var result = new SkyrimConditionPreviewEvaluator().Evaluate(condition);

        Assert.Equal(ConditionPreviewResultKind.RuntimeDependent, result.Result);
        Assert.DoesNotContain("Papyrus", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static AuthoringConditionGroupMember Member(
        string definitionId,
        string function,
        IReadOnlyList<ConditionParameterValue> parameters,
        AuthoringComparisonOperator comparison,
        string comparisonValue) =>
        new(
            0,
            $"condition:{definitionId}",
            ConditionSupportLevel.FullyRecognized,
            false,
            new ConditionInstance(
                new ConditionDefinitionId(definitionId),
                parameters,
                ConditionRunOnTargetKind.Subject,
                comparison,
                comparisonValue,
                rawSource: new ConditionRawSource(
                    function,
                    new Dictionary<string, string>
                    {
                        ["Function"] = function,
                    })),
            $"{function}(...)");

    private static ConditionParameterValue Parameter(
        string id,
        ConditionParameterKind kind,
        string value) =>
        new(id, kind, value, value);
}
