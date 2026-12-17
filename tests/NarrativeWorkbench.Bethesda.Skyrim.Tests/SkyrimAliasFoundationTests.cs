using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimAliasFoundationTests
{
    [Fact]
    public void SourceProjectionPreservesNumericIdentityAndPurpose()
    {
        var topology = Topology();
        var questId = AuthoringQuestId.FromSource(
            "bethesda.skyrim.se",
            "Example.esp",
            topology.QuestSourceIdentifier);

        var projection = Assert.Single(
            SkyrimSourceAliasProjector.Project(topology, questId));

        Assert.Equal(4, projection.Reference.NumericAliasId);
        Assert.Equal("04", projection.Reference.RawValue);
        Assert.Equal("QuestGiver", projection.AliasName);
        Assert.Equal(NarrativeBindingTargetKind.Actor, projection.TargetKind);
        Assert.Contains(
            NarrativeAliasPurpose.DialogueSpeaker,
            projection.Purposes);
        Assert.Equal(
            NarrativeBindingIntent.ExistingActorIdentity,
            projection.BindingIntent);
        Assert.Equal(
            "000123:Example.esp",
            projection.BoundIdentity?.SourceIdentity);
    }

    [Fact]
    public void SourcePlanIsDistinctFromAuthoredAliasPlan()
    {
        var topology = Topology();
        var questId = AuthoringQuestId.FromSource(
            "bethesda.skyrim.se",
            "Example.esp",
            topology.QuestSourceIdentifier);

        var plan = Assert.Single(
            SkyrimSourceAliasProjector.CreatePlans(topology, questId));

        Assert.True(plan.IsSourceBacked);
        Assert.Equal(
            NarrativeBindingOwnership.SourceBacked,
            plan.BindingSlot.Ownership);
        Assert.NotNull(plan.BindingSlot.SourceAlias);
        Assert.Contains("immutable", plan.ExportState);
    }

    [Fact]
    public void DraftAliasConditionIsPresentedAsPlan()
    {
        var questId = AuthoringQuestId.Create();
        var alias = new NarrativeBindingSlot(
            AuthoringAliasId.Create(),
            questId,
            "Quest Giver",
            NarrativeBindingTargetKind.Actor,
            NarrativeBindingIntent.RuntimeAssigned,
            [NarrativeAliasPurpose.ConditionSubject],
            NarrativeBindingOwnership.DraftOwned);
        var condition = AuthoringAliasConditionService.BindDraftAlias(
            new AuthoringCondition(new ConditionInstance(
                new ConditionDefinitionId("skyrim.alias.speaker-matches"),
                [
                    new ConditionParameterValue(
                        "alias",
                        ConditionParameterKind.QuestAlias,
                        null),
                ],
                ConditionRunOnTargetKind.Subject,
                AuthoringComparisonOperator.Equal,
                "true")),
            "alias",
            alias);

        var presentation = new SkyrimConditionExpressionFormatter()
            .Present(condition.Instance);

        Assert.Contains("Planned condition", presentation.Title);
        Assert.Contains("Quest Giver", presentation.EngineExpression);
        Assert.Contains(
            presentation.Details,
            detail => detail.Label == "Export state"
                && detail.Value.Contains("No Skyrim Alias"));
        Assert.DoesNotContain(
            "GetIsAliasRef",
            presentation.EngineExpression);
    }

    private static SkyrimQuestTopology Topology()
    {
        var quest = Element(
            "000001:Example.esp",
            SkyrimTopologyElementKind.Quest,
            "ExampleQuest");
        var alias = Element(
            "000001:Example.esp/alias/4",
            SkyrimTopologyElementKind.Alias,
            "QuestGiver",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["AliasId"] = "04",
                ["AliasName"] = "QuestGiver",
                ["AliasRoleType"] = "Reference",
                ["OwningQuestIdentity"] = quest.SourceIdentifier,
                ["FixedReferenceIdentity"] = "000123:Example.esp",
                ["FixedReferenceDisplay"] = "Cayne",
            });
        var info = Element(
            "000456:Example.esp",
            SkyrimTopologyElementKind.DialogueInfo,
            "Greeting");
        return new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [quest, alias, info],
            [
                new SkyrimTopologyRelationship(
                    quest.SourceIdentifier,
                    SkyrimTopologyRelationshipKind.Owns,
                    alias.SourceIdentifier),
                new SkyrimTopologyRelationship(
                    info.SourceIdentifier,
                    SkyrimTopologyRelationshipKind.UsesAlias,
                    alias.SourceIdentifier),
            ],
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin",
                ["Masters are not traversed."]),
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
                "Example.esp",
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            kind,
            label,
            metadata);
}
