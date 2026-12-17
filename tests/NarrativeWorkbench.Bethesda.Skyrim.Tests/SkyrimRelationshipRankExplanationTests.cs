using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimRelationshipRankExplanationTests
{
    [Fact]
    public void PlayerRefUsesPlayerSpecificWordingOnlyWhenResolved()
    {
        var explanation = Explain(
            rank: 1,
            actorDisplay: "Player",
            actorTechnical:
                "ACHR / PlayerRef / 00000014:Skyrim.esm");

        Assert.Equal(
            "Condition: Relationship Must Be Friend or Better",
            explanation.Title);
        Assert.Equal(
            "The run-on actor's relationship with the player must be "
                + "Friend or higher.",
            explanation.Summary);
        AssertDetail(explanation, "Other actor", "Player");
        AssertDetail(explanation, "Minimum relationship", "Friend");
        AssertDetail(explanation, "Rank", "1");
        Assert.Equal(
            "GetRelationshipRank(PlayerRef) >= 1",
            explanation.EngineExpression);
    }

    [Fact]
    public void NamedNpcUsesResolvedNameWithoutCallingItPlayer()
    {
        var explanation = Explain(
            rank: 3,
            actorDisplay: "Brynjolf",
            actorTechnical:
                "NPC_ / Brynjolf / 0001B07D:Skyrim.esm");

        Assert.Contains(
            "relationship with Brynjolf",
            explanation.Summary,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "the player",
            explanation.Summary,
            StringComparison.OrdinalIgnoreCase);
        AssertDetail(explanation, "Other actor", "Brynjolf");
    }

    [Fact]
    public void UnresolvedActorRemainsExplicit()
    {
        var explanation = Explain(
            rank: 0,
            actorDisplay: "[Unresolved 0001B07D:Skyrim.esm]",
            actorTechnical: null);

        Assert.Equal(
            "The run-on actor's relationship with an unresolved actor must "
                + "meet the required rank.",
            explanation.Summary);
        Assert.Equal(
            NarrativeExplanationConfidence.PartiallyResolved,
            explanation.Confidence);
        AssertDetail(
            explanation,
            "Other actor",
            "[Unresolved 0001B07D:Skyrim.esm]");
    }

    [Theory]
    [InlineData(-4, "Archnemesis")]
    [InlineData(-3, "Enemy")]
    [InlineData(-2, "Foe")]
    [InlineData(-1, "Rival")]
    [InlineData(0, "Acquaintance")]
    [InlineData(1, "Friend")]
    [InlineData(2, "Confidant")]
    [InlineData(3, "Ally")]
    [InlineData(4, "Lover")]
    public void MapsEveryKnownRank(int rank, string label)
    {
        var explanation = Explain(rank);

        AssertDetail(explanation, "Minimum relationship", label);
        AssertDetail(
            explanation,
            "Rank",
            rank.ToString(
                System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(">", "Higher Than Friend", "higher than Friend")]
    [InlineData(">=", "Friend or Better", "Friend or higher")]
    [InlineData("==", "Friend", "exactly Friend")]
    [InlineData("<", "Lower Than Friend", "lower than Friend")]
    [InlineData("<=", "Friend or Lower", "Friend or lower")]
    public void UsesComparisonSpecificWording(
        string comparisonOperator,
        string titleRequirement,
        string summaryRequirement)
    {
        var explanation = Explain(
            rank: 1,
            comparisonOperator: comparisonOperator);

        Assert.Equal(
            $"Condition: Relationship Must Be {titleRequirement}",
            explanation.Title);
        Assert.Contains(
            summaryRequirement,
            explanation.Summary,
            StringComparison.Ordinal);
        AssertDetail(
            explanation,
            "Comparison",
            SkyrimConditionExplanationService.ComparisonWording(
                comparisonOperator));
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(5)]
    public void OutOfRangeRankStaysNumeric(int rank)
    {
        var explanation = Explain(rank);

        Assert.Equal(
            $"Condition: Relationship Must Be >= {rank}",
            explanation.Title);
        AssertDetail(
            explanation,
            "Minimum relationship",
            rank.ToString(
                System.Globalization.CultureInfo.InvariantCulture));
        Assert.DoesNotContain(
            SkyrimRelationshipRank.KnownRanks.Values,
            label => explanation.Title.Contains(
                label,
                StringComparison.Ordinal));
    }

    [Fact]
    public void PreservesResolvedRunOnTargetWithoutAssumingSpeaker()
    {
        var explanation = Explain(
            rank: 2,
            runOnDisplay: "Jarl Balgruuf",
            runOnTechnical:
                "NPC_ / BalgruufTheGreater / 00013BBD:Skyrim.esm");

        AssertDetail(explanation, "Run-on target", "Jarl Balgruuf");
        Assert.Contains(
            "RunOnReferenceTechnical: NPC_ / BalgruufTheGreater",
            explanation.RawSourceContext.Single(value =>
                value.StartsWith(
                    "RunOnReferenceTechnical:",
                    StringComparison.Ordinal)));
        Assert.DoesNotContain(
            "speaker",
            explanation.Summary,
            StringComparison.OrdinalIgnoreCase);
    }

    private static NarrativeExplanation Explain(
        int rank,
        string comparisonOperator = ">=",
        string actorDisplay = "Brynjolf",
        string? actorTechnical =
            "NPC_ / Brynjolf / 0001B07D:Skyrim.esm",
        string? runOnDisplay = null,
        string? runOnTechnical = null)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Function"] = "GetRelationshipRank",
            ["Parameter1Display"] = actorDisplay,
            ["Parameter1Raw"] = actorDisplay.Contains(
                "Unresolved",
                StringComparison.Ordinal)
                    ? "0001B07D:Skyrim.esm"
                    : actorDisplay,
            ["ComparisonOperatorSymbol"] = comparisonOperator,
            ["ComparisonValue"] = rank.ToString(
                System.Globalization.CultureInfo.InvariantCulture),
            ["RunOnType"] = "Subject",
            ["RunOnTypeIndex"] = "0",
            ["EngineExpression"] =
                $"GetRelationshipRank({(
                    actorTechnical?.Contains(
                        "PlayerRef",
                        StringComparison.Ordinal) == true
                            ? "PlayerRef"
                            : actorDisplay)}) {comparisonOperator} {rank}",
        };
        if (actorTechnical is not null)
        {
            metadata["Parameter1Technical"] = actorTechnical;
        }
        if (runOnDisplay is not null)
        {
            metadata["RunOnReferenceDisplay"] = runOnDisplay;
            metadata["RunOnReference"] = "00013BBD:Skyrim.esm";
        }
        if (runOnTechnical is not null)
        {
            metadata["RunOnReferenceTechnical"] = runOnTechnical;
        }

        var condition = new SkyrimTopologyElement(
            new SkyrimTopologySourceIdentity(
                "info/condition/0",
                "Example.esp",
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            SkyrimTopologyElementKind.Condition,
            "Relationship condition",
            metadata);
        return new SkyrimConditionExplanationService().Explain(condition);
    }

    private static void AssertDetail(
        NarrativeExplanation explanation,
        string label,
        string value)
    {
        Assert.Contains(
            explanation.Sections.SelectMany(section => section.Details),
            detail => detail.Label == label && detail.Value == value);
    }
}
