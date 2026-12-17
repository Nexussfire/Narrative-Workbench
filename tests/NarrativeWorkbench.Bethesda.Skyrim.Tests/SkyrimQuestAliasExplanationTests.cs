using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimQuestAliasExplanationTests
{
    [Fact]
    public void ResolvesNamedAliasForDialogueCondition()
    {
        var fixture = CreateFixture(aliasName: "Steward");

        var explanation = Explain(fixture);

        Assert.Equal(
            "Condition: Speaker Must Be Steward",
            explanation.Title);
        Assert.Equal(
            "This dialogue is available only when the current speaker fills "
                + "the Steward role.",
            explanation.Summary);
        Assert.Equal(
            "GetIsAliasRef(Steward) == true",
            explanation.EngineExpression);
        AssertDetail(explanation, "Alias", "Steward");
        AssertDetail(explanation, "Alias ID", "1");
        AssertDetail(
            explanation,
            "Owning quest",
            "BYOHHouseFalkreath");
        AssertDetail(explanation, "Alias role/type", "Reference role");
        Assert.Contains(
            "Raw alias reference: 1",
            explanation.RawSourceContext);
    }

    [Fact]
    public void UsesUnnamedAliasFallbackWithoutFabricatingRoleName()
    {
        var fixture = CreateFixture(aliasName: null);

        var explanation = Explain(fixture);

        Assert.Equal(
            "Condition: Speaker Must Fill Alias 1",
            explanation.Title);
        Assert.Contains(
            "fills the Alias 1 role",
            explanation.Summary,
            StringComparison.Ordinal);
        AssertDetail(explanation, "Alias", "Alias 1");
        AssertDetail(
            explanation,
            "Owning quest",
            "BYOHHouseFalkreath");
        Assert.Equal(
            "GetIsAliasRef(Alias 1) == true",
            explanation.EngineExpression);
    }

    [Fact]
    public void MissingAliasIdRemainsExplicit()
    {
        var fixture = CreateFixture(
            aliasName: "Steward",
            conditionAliasId: 99);

        var explanation = Explain(fixture);

        Assert.Equal(
            NarrativeExplanationConfidence.PartiallyResolved,
            explanation.Confidence);
        AssertDetail(explanation, "Alias", "Alias 99");
        AssertDetail(explanation, "Alias ID", "99");
        Assert.Contains(
            explanation.Warnings,
            warning => warning.Contains(
                "alias ID 99 is not defined",
                StringComparison.Ordinal));
        Assert.Contains(
            "Raw alias reference: 99",
            explanation.RawSourceContext);
    }

    [Fact]
    public void FixedReferenceIsAdditionalToAliasRole()
    {
        var fixture = CreateFixture(
            aliasName: "Steward",
            fixedReference: "Lydia",
            fixedReferenceIdentity: "000A2C94:Skyrim.esm");

        var explanation = Explain(fixture);

        AssertDetail(explanation, "Alias", "Steward");
        AssertDetail(explanation, "Fixed reference", "Lydia");
        Assert.Contains("Steward role", explanation.Summary);
        Assert.DoesNotContain("Lydia role", explanation.Summary);
        Assert.Contains(
            "Fixed reference identity: 000A2C94:Skyrim.esm",
            explanation.RawSourceContext);
    }

    [Fact]
    public void ForcedReferenceIsAdditionalToAliasRole()
    {
        var fixture = CreateFixture(
            aliasName: "Steward",
            forcedReference: "WhiterunStewardRef",
            forcedReferenceIdentity: "0001A67D:Skyrim.esm");

        var explanation = Explain(fixture);

        AssertDetail(explanation, "Alias", "Steward");
        AssertDetail(
            explanation,
            "Forced reference",
            "WhiterunStewardRef");
        Assert.Contains("Steward role", explanation.Summary);
        Assert.DoesNotContain(
            "WhiterunStewardRef role",
            explanation.Summary);
        Assert.Contains(
            "Forced reference identity: 0001A67D:Skyrim.esm",
            explanation.RawSourceContext);
    }

    [Fact]
    public void GraphNodeAliasRelationshipExplainsRoleAndPossibleFiller()
    {
        var fixture = CreateFixture(
            aliasName: "Steward",
            forcedReference: "WhiterunStewardRef",
            forcedReferenceIdentity: "0001A67D:Skyrim.esm");
        var scene = Element(
            "scene",
            SkyrimTopologyElementKind.Scene,
            "Purchase scene");
        var topology = new SkyrimQuestTopology(
            fixture.Topology.QuestSourceIdentifier,
            fixture.Topology.Elements.Concat([scene]),
            fixture.Topology.Relationships.Concat(
            [
                new SkyrimTopologyRelationship(
                    scene.SourceIdentifier,
                    SkyrimTopologyRelationshipKind.UsesAlias,
                    fixture.Alias.SourceIdentifier),
            ]),
            fixture.Topology.Completeness,
            []);
        var node = new SkyrimNarrativeNode(
            "scene-transition",
            SkyrimNarrativeNodeKind.SceneTransition,
            "Purchase scene",
            [scene.SourceIdentity],
            SkyrimNarrativeSourceState.Resolved);

        var explanation = new SkyrimNarrativeExplanationService().Explain(
            node,
            topology);

        Assert.Contains(
            "quest alias role: Steward",
            explanation.Summary,
            StringComparison.Ordinal);
        Assert.Contains(
            "does not replace the role",
            explanation.Summary,
            StringComparison.Ordinal);
        Assert.Contains(
            explanation.Sections.SelectMany(section => section.Details),
            detail => detail.Label == "Forced reference"
                && detail.Value == "WhiterunStewardRef");
    }

    private static NarrativeExplanation Explain(AliasFixture fixture)
    {
        return new SkyrimConditionExplanationService().Explain(
            fixture.Condition,
            fixture.Topology);
    }

    private static AliasFixture CreateFixture(
        string? aliasName,
        int conditionAliasId = 1,
        string? fixedReference = null,
        string? fixedReferenceIdentity = null,
        string? forcedReference = null,
        string? forcedReferenceIdentity = null)
    {
        var quest = Element(
            "quest",
            SkyrimTopologyElementKind.Quest,
            "BYOHHouseFalkreath");
        var aliasMetadata = new Dictionary<string, string>(
            StringComparer.Ordinal)
        {
            ["AliasId"] = "1",
            ["AliasRoleType"] = "Reference",
            ["OwningQuest"] = "BYOHHouseFalkreath",
            ["OwningQuestIdentity"] = "quest",
        };
        if (aliasName is not null)
        {
            aliasMetadata["AliasName"] = aliasName;
        }
        AddOptional(
            aliasMetadata,
            "FixedReference",
            fixedReference,
            fixedReferenceIdentity);
        AddOptional(
            aliasMetadata,
            "ForcedReference",
            forcedReference,
            forcedReferenceIdentity);
        var alias = Element(
            "quest/alias/1",
            SkyrimTopologyElementKind.Alias,
            aliasName is null ? "Alias 1" : $"Alias 1: {aliasName}",
            aliasMetadata);
        var info = Element(
            "info",
            SkyrimTopologyElementKind.DialogueInfo,
            "House purchase response");
        var rawAlias = conditionAliasId.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        var condition = Element(
            "info/condition/0",
            SkyrimTopologyElementKind.Condition,
            $"Condition 1: GetIsAliasRef({rawAlias}) == true",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Function"] = "GetIsAliasRef",
                ["Parameter1Raw"] = rawAlias,
                ["Parameter1Display"] = rawAlias,
                ["ComparisonOperatorSymbol"] = "==",
                ["ComparisonValue"] = "1",
                ["EngineExpression"] =
                    $"GetIsAliasRef({rawAlias}) == true",
                ["RunOnType"] = "Subject",
            });
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [quest, alias, info, condition],
            [
                new SkyrimTopologyRelationship(
                    quest.SourceIdentifier,
                    SkyrimTopologyRelationshipKind.Owns,
                    alias.SourceIdentifier),
                new SkyrimTopologyRelationship(
                    info.SourceIdentifier,
                    SkyrimTopologyRelationshipKind.GatedBy,
                    condition.SourceIdentifier),
            ],
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                []),
            []);
        return new AliasFixture(topology, alias, condition);
    }

    private static void AddOptional(
        IDictionary<string, string> metadata,
        string prefix,
        string? display,
        string? identity)
    {
        if (display is not null)
        {
            metadata[$"{prefix}Display"] = display;
        }
        if (identity is not null)
        {
            metadata[$"{prefix}Identity"] = identity;
        }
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

    private static SkyrimTopologyElement Element(
        string id,
        SkyrimTopologyElementKind kind,
        string label,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        return new SkyrimTopologyElement(
            new SkyrimTopologySourceIdentity(
                id,
                "HearthFires.esm",
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            kind,
            label,
            metadata);
    }

    private sealed record AliasFixture(
        SkyrimQuestTopology Topology,
        SkyrimTopologyElement Alias,
        SkyrimTopologyElement Condition);
}
