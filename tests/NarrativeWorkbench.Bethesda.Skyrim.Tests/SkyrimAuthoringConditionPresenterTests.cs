using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimAuthoringConditionPresenterTests
{
    [Fact]
    public void AliasPresetUsesQuestRoleWithoutInventingAReference()
    {
        var topology = CreateTopology("Steward");
        var condition = new AuthoringCondition(
            AuthoringConditionPreset.SpeakerMatchesQuestAlias,
            aliasId: 1);

        var result = new SkyrimAuthoringConditionPresenter()
            .Present(condition, topology);

        Assert.True(result.IsComplete);
        Assert.Equal(
            "GetIsAliasRef(Steward) == true",
            result.Expression);
        Assert.Contains("quest role", result.Explanation);
    }

    [Theory]
    [InlineData("-4", "Archnemesis (-4)")]
    [InlineData("-3", "Enemy (-3)")]
    [InlineData("-2", "Foe (-2)")]
    [InlineData("-1", "Rival (-1)")]
    [InlineData("0", "Acquaintance (0)")]
    [InlineData("1", "Friend (1)")]
    [InlineData("2", "Confidant (2)")]
    [InlineData("3", "Ally (3)")]
    [InlineData("4", "Lover (4)")]
    [InlineData("9", "9")]
    public void RelationshipPresetUsesDeterministicRankLabels(
        string value,
        string expected)
    {
        var condition = new AuthoringCondition(
            AuthoringConditionPreset.RelationshipRank,
            "Run-on actor",
            "000014:Skyrim.esm",
            AuthoringComparisonOperator.GreaterThanOrEqual,
            value);

        var result = new SkyrimAuthoringConditionPresenter()
            .Present(condition, CreateTopology(null));

        Assert.Contains(expected, result.Explanation);
        Assert.Contains($">= {value}", result.Expression);
        Assert.Contains("Player", result.Expression);
    }

    [Fact]
    public void IncompletePresetNeverGeneratesAnEngineCondition()
    {
        var condition = new AuthoringCondition(
            AuthoringConditionPreset.ItemCount);

        var result = new SkyrimAuthoringConditionPresenter()
            .Present(condition, CreateTopology(null));

        Assert.False(result.IsComplete);
        Assert.Equal("(Incomplete condition preset)", result.Expression);
    }

    private static SkyrimQuestTopology CreateTopology(string? aliasName)
    {
        var quest = Element(
            "quest",
            SkyrimTopologyElementKind.Quest,
            "BYOHHouseFalkreath");
        var elements = new List<SkyrimTopologyElement> { quest };
        var relationships = new List<SkyrimTopologyRelationship>();
        if (aliasName is not null)
        {
            var alias = Element(
                "quest/alias/1",
                SkyrimTopologyElementKind.Alias,
                aliasName,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["AliasId"] = "1",
                    ["AliasName"] = aliasName,
                    ["AliasRoleType"] = "Reference",
                    ["OwningQuest"] = "BYOHHouseFalkreath",
                });
            elements.Add(alias);
            relationships.Add(new SkyrimTopologyRelationship(
                quest.SourceIdentifier,
                SkyrimTopologyRelationshipKind.Owns,
                alias.SourceIdentifier));
        }

        return new SkyrimQuestTopology(
            quest.SourceIdentifier,
            elements,
            relationships,
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                []),
            []);
    }

    private static SkyrimTopologyElement Element(
        string id,
        SkyrimTopologyElementKind kind,
        string label,
        IReadOnlyDictionary<string, string>? metadata = null) =>
        new(
            new SkyrimTopologySourceIdentity(
                id,
                "HearthFires.esm",
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            kind,
            label,
            metadata);
}
