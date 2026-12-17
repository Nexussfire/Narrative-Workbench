using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimNarrativeExplanationTests
{
    [Fact]
    public void KnownConditionProducesDeterministicTitleSummaryAndRawExpression()
    {
        var condition = Condition(
            "GetItemCount",
            "Gold",
            ">=",
            "100",
            "GetItemCount(Gold) >= 100");
        var service = new SkyrimConditionExplanationService();

        var first = service.Explain(condition);
        var second = service.Explain(condition);

        Assert.Equal("Condition: Gold Requirement", first.Title);
        Assert.Contains("count of Gold", first.Summary, StringComparison.Ordinal);
        Assert.Equal(
            NarrativeExplanationCategory.InventoryCheck,
            first.Category);
        Assert.Equal(
            NarrativeExplanationConfidence.Resolved,
            first.Confidence);
        Assert.Equal("GetItemCount(Gold) >= 100", first.EngineExpression);
        Assert.Equal(first.Title, second.Title);
        Assert.Equal(first.Summary, second.Summary);
        Assert.Equal(first.EngineExpression, second.EngineExpression);
        Assert.Equal(first.RawSourceContext, second.RawSourceContext);
        Assert.Contains(
            first.Sections.SelectMany(section => section.Details),
            detail => detail.Label == "Comparison"
                && detail.Value == "Greater than or equal to");
    }

    [Theory]
    [InlineData("==", "Equal to")]
    [InlineData("!=", "Not equal to")]
    [InlineData(">", "Greater than")]
    [InlineData(">=", "Greater than or equal to")]
    [InlineData("<", "Less than")]
    [InlineData("<=", "Less than or equal to")]
    public void ComparisonOperatorsHavePlainLanguage(
        string symbol,
        string expected)
    {
        Assert.Equal(
            expected,
            SkyrimConditionExplanationService.ComparisonWording(symbol));
    }

    [Theory]
    [InlineData("GetQuestRunning", "1", "True")]
    [InlineData("GetQuestRunning", "0", "False")]
    [InlineData("GetStage", "50.000", "50")]
    [InlineData("GetGlobalValue", "12.5", "12.5")]
    public void ValuesUseBooleanOrNumericWording(
        string function,
        string value,
        string expected)
    {
        Assert.Equal(
            expected,
            SkyrimConditionExplanationService.ValueWording(function, value));
    }

    [Fact]
    public void AliasAndQuestStageExplanationsUseResolvedParameters()
    {
        var service = new SkyrimConditionExplanationService();
        var alias = service.Explain(Condition(
            "GetIsAliasRef",
            "Alias 1: Steward",
            "==",
            "1",
            "GetIsAliasRef(Alias 1: Steward) == true"));
        var stage = service.Explain(Condition(
            "GetStage",
            "MQ101",
            ">=",
            "50",
            "GetStage(MQ101) >= 50"));

        Assert.Equal(
            "Condition: Must Match Alias 1: Steward",
            alias.Title);
        Assert.Contains(
            "match alias Alias 1: Steward",
            alias.Summary,
            StringComparison.Ordinal);
        Assert.Equal(
            "Condition: MQ101 Stage 50 Required",
            stage.Title);
        Assert.Contains(
            "Quest MQ101",
            stage.Summary,
            StringComparison.Ordinal);
    }

    [Fact]
    public void UnresolvedIdentityRemainsVisibleAndLowersConfidence()
    {
        const string raw = "0001B07D:Skyrim.esm";
        var explanation = new SkyrimConditionExplanationService().Explain(
            Condition(
                "GetIsID",
                $"[Unresolved {raw}]",
                "==",
                "1",
                $"GetIsID([Unresolved {raw}]) == true",
                parameterIdentity: raw));

        Assert.Contains(raw, explanation.Summary, StringComparison.Ordinal);
        Assert.Equal(
            NarrativeExplanationConfidence.PartiallyResolved,
            explanation.Confidence);
        Assert.Contains(
            explanation.Warnings,
            warning => warning.Contains(
                "could not be resolved",
                StringComparison.Ordinal));
    }

    [Fact]
    public void UnsupportedFunctionUsesSafeFallback()
    {
        var explanation = new SkyrimConditionExplanationService().Explain(
            Condition(
                "UnknownBethesdaFunction",
                "Parameter",
                "==",
                "7",
                "UnknownBethesdaFunction(Parameter) == 7"));

        Assert.Equal(
            NarrativeExplanationCategory.UnknownOrUnsupported,
            explanation.Category);
        Assert.Equal(
            NarrativeExplanationConfidence.Unknown,
            explanation.Confidence);
        Assert.Contains(
            "does not yet translate",
            explanation.Summary,
            StringComparison.Ordinal);
        Assert.Equal(
            "UnknownBethesdaFunction(Parameter) == 7",
            explanation.EngineExpression);
    }

    [Theory]
    [InlineData("OnBegin fragment", "Runs an OnBegin dialogue fragment.")]
    [InlineData("OnEnd fragment", "Runs an OnEnd dialogue fragment.")]
    [InlineData("BYOH_TIF_0100BE03", "Attached script or fragment")]
    public void ScriptSummaryIsCautious(string label, string expected)
    {
        var element = Element(
            "script",
            SkyrimTopologyElementKind.ScriptOrFragment,
            label);

        var explanation = new SkyrimScriptExplanationService().Explain(element);

        Assert.Contains(expected, explanation.Summary, StringComparison.Ordinal);
        Assert.Equal(
            NarrativeExplanationConfidence.PartiallyResolved,
            explanation.Confidence);
        Assert.Contains(
            explanation.Warnings,
            warning => warning.Contains(
                "does not interpret arbitrary Papyrus",
                StringComparison.Ordinal));
    }

    [Fact]
    public void NodeTitleAndExplanationUseConditionPurpose()
    {
        var info = Element(
            "info",
            SkyrimTopologyElementKind.DialogueInfo,
            "House purchase response");
        var condition = Condition(
            "GetStage",
            "BYOHHouseFalkreath",
            ">=",
            "50",
            "GetStage(BYOHHouseFalkreath) >= 50");
        var quest = Element(
            "quest",
            SkyrimTopologyElementKind.Quest,
            "Example Quest");
        var topology = Topology(
            [quest, info, condition],
            [
                new SkyrimTopologyRelationship(
                    info.SourceIdentifier,
                    SkyrimTopologyRelationshipKind.GatedBy,
                    condition.SourceIdentifier),
            ]);
        var node = new SkyrimNarrativeNode(
            "condition-gate:info",
            SkyrimNarrativeNodeKind.ConditionGate,
            "Conditions for House purchase response",
            [info.SourceIdentity, condition.SourceIdentity],
            SkyrimNarrativeSourceState.Resolved);

        var explanation = new SkyrimNarrativeExplanationService().Explain(
            node,
            topology);

        Assert.Equal(
            "Condition: BYOHHouseFalkreath Stage 50 Required",
            explanation.Title);
        Assert.Equal(
            "GetStage(BYOHHouseFalkreath) >= 50",
            explanation.EngineExpression);
    }

    [Fact]
    public void DiagnosticPresentationTreatsScopeAsContext()
    {
        var presentation = SkyrimDiagnosticPresentationService.Present(
            new SkyrimNarrativeProjectionDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                "The narrative projection is incomplete because its source "
                    + "topology does not traverse winning overrides or "
                    + "master-only records."));

        Assert.StartsWith(
            "Informational context: Selected-plugin view",
            presentation,
            StringComparison.Ordinal);
        Assert.DoesNotContain("failure", presentation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExplanationAssemblyDoesNotReferenceWpf()
    {
        var references = typeof(SkyrimNarrativeExplanationService)
            .Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToArray();

        Assert.DoesNotContain("PresentationFramework", references);
        Assert.DoesNotContain("PresentationCore", references);
        Assert.DoesNotContain("WindowsBase", references);
    }

    [Fact]
    public void NarrativeDictionaryContainsEverySupportedFunctionForThisPass()
    {
        var expected = new[]
        {
            "GetDead",
            "GetDisabled",
            "GetGlobalValue",
            "GetInCell",
            "GetInCurrentLoc",
            "GetInCurrentLocAlias",
            "GetInFaction",
            "GetIsAliasRef",
            "GetIsEditorLocAlias",
            "GetIsEditorLocation",
            "GetIsID",
            "GetIsReference",
            "GetItemCount",
            "GetQuestRunning",
            "GetRelationshipRank",
            "GetStage",
            "GetStageDone",
            "GetVMQuestVariable",
        };

        Assert.Equal(expected, SkyrimNarrativeDictionary.SupportedFunctions);
    }

    private static SkyrimTopologyElement Condition(
        string function,
        string parameter,
        string comparisonOperator,
        string comparisonValue,
        string expression,
        string? parameterIdentity = null)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Function"] = function,
            ["Parameter1Display"] = parameter,
            ["ComparisonOperatorSymbol"] = comparisonOperator,
            ["ComparisonValue"] = comparisonValue,
            ["EngineExpression"] = expression,
            ["RunOnType"] = "Subject",
        };
        if (parameterIdentity is not null)
        {
            metadata["Parameter1Identity"] = parameterIdentity;
        }

        return Element(
            "condition",
            SkyrimTopologyElementKind.Condition,
            $"Condition 1: {expression}",
            metadata);
    }

    private static SkyrimTopologyElement Element(
        string id,
        SkyrimTopologyElementKind kind,
        string label,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        return new SkyrimTopologyElement(
            new SkyrimTopologySourceIdentity(
                id,
                "Example.esp",
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            kind,
            label,
            metadata);
    }

    private static SkyrimQuestTopology Topology(
        IEnumerable<SkyrimTopologyElement> elements,
        IEnumerable<SkyrimTopologyRelationship> relationships)
    {
        return new SkyrimQuestTopology(
            "quest",
            elements,
            relationships,
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                ["Master-only records are unavailable."]),
            []);
    }
}
