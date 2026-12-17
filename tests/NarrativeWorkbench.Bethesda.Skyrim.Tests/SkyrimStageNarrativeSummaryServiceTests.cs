namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimStageNarrativeSummaryServiceTests
{
    [Fact]
    public void HonorsCancellationBeforeSummaryTraversal()
    {
        var fixture = CreateFixture(10, Condition("quest", "==", "10"));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            new SkyrimStageNarrativeSummaryService().Build(
                10,
                fixture.Topology,
                fixture.Projection,
                SkyrimNarrativePathContextMapper.Map(
                    fixture.Projection,
                    fixture.Topology),
                cancellationToken: cancellation.Token));
    }

    [Fact]
    public void StageZeroDoesNotInventQuestStart()
    {
        var fixture = CreateFixture(0, conditionMetadata: null);

        var summary = Build(fixture, 0);

        var entry = Assert.Single(summary.Entries);
        Assert.Contains("does not prove", entry.Summary);
        Assert.Equal(
            StageNarrativeAssociationKind.Unresolved,
            entry.AssociationKind);
        Assert.DoesNotContain(summary.Entries, item =>
            item.AssociationKind == StageNarrativeAssociationKind.EntersStage);
    }

    [Theory]
    [InlineData("==", 10, true, StageNarrativeAssociationKind.RequiresExactStage)]
    [InlineData(">=", 10, true, StageNarrativeAssociationKind.RequiresStageRange)]
    [InlineData(">=", 20, true, StageNarrativeAssociationKind.RequiresStageRange)]
    [InlineData("<", 20, false, StageNarrativeAssociationKind.RequiresStageRange)]
    public void MapsExactAndRangeStageConditions(
        string comparison,
        int selectedStage,
        bool expected,
        StageNarrativeAssociationKind expectedKind)
    {
        var fixture = CreateFixture(
            selectedStage,
            Condition("quest", comparison, "10"));

        var summary = Build(fixture, selectedStage);

        if (!expected)
        {
            Assert.Empty(summary.ActiveContent);
            return;
        }

        var active = Assert.Single(summary.ActiveContent);
        Assert.Equal(expectedKind, active.AssociationKind);
        Assert.Equal(StageRelationshipConfidence.Proven, active.Confidence);
        Assert.Single(active.Conditions);
        Assert.Contains(
            "stage",
            active.Conditions[0].Meaning,
            StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(20, true)]
    [InlineData(30, false)]
    [InlineData(100, false)]
    public void EvaluatesSameOwnerStageRangeAsOneGate(
        int selectedStage,
        bool expectedActive)
    {
        var quest = Element(Source("quest"), SkyrimTopologyElementKind.Quest);
        var stage = Element(
            Source($"stage-{selectedStage}"),
            SkyrimTopologyElementKind.Stage,
            new Dictionary<string, string>
            {
                ["StageNumber"] = selectedStage.ToString(),
            });
        var info = Element(Source("info"), SkyrimTopologyElementKind.DialogueInfo);
        var minimum = Element(
            Source("condition-min"),
            SkyrimTopologyElementKind.Condition,
            Condition("quest", ">=", "10"));
        var maximum = Element(
            Source("condition-max"),
            SkyrimTopologyElementKind.Condition,
            Condition("quest", "<", "30"));
        var topology = Topology(
            [quest, stage, info, minimum, maximum],
            [
                new SkyrimTopologyRelationship(
                    info.SourceIdentifier,
                    SkyrimTopologyRelationshipKind.GatedBy,
                    minimum.SourceIdentifier),
                new SkyrimTopologyRelationship(
                    info.SourceIdentifier,
                    SkyrimTopologyRelationshipKind.GatedBy,
                    maximum.SourceIdentifier),
            ]);
        var projection = new SkyrimNarrativeProjection(
            quest.SourceIdentifier,
            [new SkyrimNarrativeNode(
                "gate",
                SkyrimNarrativeNodeKind.ConditionGate,
                "Range gate",
                [info.SourceIdentity, minimum.SourceIdentity, maximum.SourceIdentity],
                SkyrimNarrativeSourceState.Resolved)],
            [],
            [],
            true);

        var summary = new SkyrimStageNarrativeSummaryService().Build(
            selectedStage,
            topology,
            projection,
            SkyrimNarrativePathContextMapper.Map(projection, topology));
        var associated = SkyrimStageNarrativeSummaryService
            .GetAssociatedConditionSourceIdentifiers(selectedStage, topology);

        Assert.Equal(expectedActive, summary.ActiveContent.Count > 0);
        Assert.Equal(expectedActive, associated.Count > 0);
        if (expectedActive)
        {
            Assert.Equal(2, Assert.Single(summary.ActiveContent).Conditions.Count);
        }
    }

    [Fact]
    public void ExternalQuestStageCheckIsNotClaimedAsCurrentStageOwnership()
    {
        var metadata = Condition("other-quest", "==", "10");
        var fixture = CreateFixture(10, metadata);

        var summary = Build(fixture, 10);

        var reference = Assert.Single(summary.ActiveContent);
        Assert.Equal(
            StageNarrativeAssociationKind.ReferencesStage,
            reference.AssociationKind);
        Assert.Contains(summary.Diagnostics, diagnostic =>
            diagnostic.Message.Contains("another or unresolved quest", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("Hello", null, null, SkyrimDialoguePurpose.Greeting)]
    [InlineData(null, "Player", null, SkyrimDialoguePurpose.PlayerInitiatedTopic)]
    [InlineData(null, null, "Blocking", SkyrimDialoguePurpose.BlockingTopic)]
    [InlineData(null, null, null, SkyrimDialoguePurpose.UnknownOrUnclassified)]
    public void ClassifiesPurposeOnlyFromStructuredEvidence(
        string? subtype,
        string? branchCategory,
        string? branchFlags,
        SkyrimDialoguePurpose expected)
    {
        var quest = Source("quest");
        var branch = Element(
            Source("branch"),
            SkyrimTopologyElementKind.DialogueBranch,
            Metadata(("BranchCategory", branchCategory), ("BranchFlags", branchFlags)));
        var topic = Element(
            Source("topic"),
            SkyrimTopologyElementKind.DialogueTopic,
            Metadata(("TopicSubtype", subtype)));
        var topology = Topology(
            [Element(quest, SkyrimTopologyElementKind.Quest), branch, topic],
            [new SkyrimTopologyRelationship(
                branch.SourceIdentifier,
                SkyrimTopologyRelationshipKind.LinksTo,
                topic.SourceIdentifier)]);
        var node = new SkyrimNarrativeNode(
            "entry",
            SkyrimNarrativeNodeKind.DialogueEntry,
            "Entry",
            [topic.SourceIdentity],
            SkyrimNarrativeSourceState.Resolved);
        var projection = new SkyrimNarrativeProjection(
            quest.Identifier,
            [node],
            [],
            [],
            true);

        var result = SkyrimStageNarrativeSummaryService
            .ClassifyDialoguePurpose(node, topology, projection);

        Assert.Equal(expected, result.Purpose);
        Assert.Contains("source", result.Evidence, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PreservesPathAndReportsConversationOutcomeWithoutInventingStageChange()
    {
        var fixture = CreateFixture(10, Condition("quest", "==", "10"));

        var summary = Build(fixture, 10);

        var active = Assert.Single(summary.ActiveContent);
        Assert.NotNull(active.PathLabel);
        Assert.Contains(summary.Outcomes, item =>
            item.Kind == StageNarrativeItemKind.ContinueDialogue);
        Assert.DoesNotContain(summary.Outcomes, item =>
            item.Kind == StageNarrativeItemKind.StageTransition);
        Assert.Contains(summary.Diagnostics, diagnostic =>
            diagnostic.Message.Contains("not treated as a stage change"));
    }

    private static StageNarrativeSummary Build(Fixture fixture, int stage) =>
        new SkyrimStageNarrativeSummaryService().Build(
            stage,
            fixture.Topology,
            fixture.Projection,
            SkyrimNarrativePathContextMapper.Map(
                fixture.Projection,
                fixture.Topology));

    private static Fixture CreateFixture(
        int stageNumber,
        IReadOnlyDictionary<string, string>? conditionMetadata)
    {
        var quest = Source("quest");
        var stage = Element(
            Source($"stage-{stageNumber}"),
            SkyrimTopologyElementKind.Stage,
            new Dictionary<string, string>
            {
                ["StageNumber"] = stageNumber.ToString(),
            });
        var elements = new List<SkyrimTopologyElement>
        {
            Element(quest, SkyrimTopologyElementKind.Quest),
            stage,
        };
        var relationships = new List<SkyrimTopologyRelationship>
        {
            new(quest.Identifier, SkyrimTopologyRelationshipKind.Owns, stage.SourceIdentifier),
        };
        var nodes = new List<SkyrimNarrativeNode>();
        var connections = new List<SkyrimNarrativeConnection>();
        if (conditionMetadata is not null)
        {
            var info = Element(
                Source("info"),
                SkyrimTopologyElementKind.DialogueInfo);
            var condition = Element(
                Source("condition"),
                SkyrimTopologyElementKind.Condition,
                conditionMetadata);
            elements.AddRange([info, condition]);
            relationships.Add(new(
                info.SourceIdentifier,
                SkyrimTopologyRelationshipKind.GatedBy,
                condition.SourceIdentifier));
            nodes.Add(new SkyrimNarrativeNode(
                "gate",
                SkyrimNarrativeNodeKind.ConditionGate,
                "Stage gate",
                [info.SourceIdentity, condition.SourceIdentity],
                SkyrimNarrativeSourceState.Resolved));
            nodes.Add(new SkyrimNarrativeNode(
                "response",
                SkyrimNarrativeNodeKind.NpcResponse,
                "Response",
                [info.SourceIdentity],
                SkyrimNarrativeSourceState.Resolved));
            connections.Add(new SkyrimNarrativeConnection(
                "gate-response",
                "gate",
                "response",
                "Pass",
                SkyrimNarrativeConnectionKind.Gate));
        }

        var topology = Topology(elements, relationships);
        return new Fixture(
            topology,
            new SkyrimNarrativeProjection(
                quest.Identifier,
                nodes,
                connections,
                [],
                true));
    }

    private static IReadOnlyDictionary<string, string> Condition(
        string questIdentity,
        string comparison,
        string stage) => new Dictionary<string, string>
    {
        ["Function"] = "GetStage",
        ["Parameter1Identity"] = questIdentity,
        ["Parameter1Display"] = questIdentity,
        ["ComparisonOperatorSymbol"] = comparison,
        ["ComparisonValueRaw"] = stage,
        ["ComparisonValue"] = stage,
        ["RunOnType"] = "Subject",
        ["EngineExpression"] = $"GetStage({questIdentity}) {comparison} {stage}",
    };

    private static IReadOnlyDictionary<string, string> Metadata(
        params (string Key, string? Value)[] values) => values
        .Where(value => value.Value is not null)
        .ToDictionary(value => value.Key, value => value.Value!);

    private static SkyrimQuestTopology Topology(
        IEnumerable<SkyrimTopologyElement> elements,
        IEnumerable<SkyrimTopologyRelationship> relationships) => new(
            "quest",
            elements,
            relationships,
            new SkyrimQuestTopologyCompleteness(true, "Generated fixture", []),
            []);

    private static SkyrimTopologyElement Element(
        SkyrimTopologySourceIdentity source,
        SkyrimTopologyElementKind kind,
        IReadOnlyDictionary<string, string>? metadata = null) =>
        new(source, kind, source.Identifier, metadata);

    private static SkyrimTopologySourceIdentity Source(string id) => new(
        id,
        "Generated.esp",
        SkyrimTopologySourceScope.PresentInSelectedPlugin);

    private sealed record Fixture(
        SkyrimQuestTopology Topology,
        SkyrimNarrativeProjection Projection);
}
