using System.Text;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class ConditionGateAndDraftTests
{
    [Fact]
    public void GateGrammarSeparatesGateAndFlowPins()
    {
        var document = CreateDocument();
        var grammar = AuthoringGraphGrammar.Default;

        Assert.True(grammar.Validate(
            document,
            "condition",
            "applies-to",
            "response",
            "conditions",
            ConditionConnectionKind.Gate).IsValid);
        Assert.False(grammar.Validate(
            document,
            "condition",
            "applies-to",
            "response",
            "flow-in",
            ConditionConnectionKind.Gate).IsValid);
        Assert.False(grammar.Validate(
            document,
            "condition",
            "applies-to",
            "response",
            "conditions",
            ConditionConnectionKind.Flow).IsValid);
    }

    [Fact]
    public void GateAttachmentCreatesOrderedAllOfGroupAndRejectsDuplicate()
    {
        var document = CreateDocument();
        var session = new AuthoringSession(document);
        session.EnterEditMode();

        var connection = session.CreateConnection(
            "condition",
            "applies-to",
            "response",
            "conditions");

        Assert.Equal(ConditionConnectionKind.Gate, connection.Kind);
        var group = Assert.Single(session.Document.ConditionGroups);
        Assert.Equal(ConditionLogicOperator.AllOf, group.Operator);
        Assert.Equal(["condition"], group.OrderedConditionNodeIds);
        Assert.Throws<InvalidOperationException>(() =>
            session.CreateConnection(
                "condition",
                "applies-to",
                "response",
                "conditions"));

        Assert.True(session.SetConditionGroupOperator(
            "response",
            ConditionLogicOperator.AnyOf));
        Assert.Equal(
            ConditionLogicOperator.AnyOf,
            Assert.Single(session.Document.ConditionGroups).Operator);
        Assert.True(session.DeleteDraftConnection(
            connection.AuthoringConnectionId));
        Assert.Empty(session.Document.ConditionGroups);
    }

    [Fact]
    public void ImportedGateAttachmentCannotBeDeleted()
    {
        var document = CreateDocument(
            new NarrativeAuthoringConnection(
                "imported-gate",
                "projection-gate",
                "condition",
                "applies-to",
                "response",
                "conditions",
                null,
                true,
                AuthoringChangeState.Unchanged,
                [],
                ConditionConnectionKind.Gate));

        Assert.Throws<InvalidOperationException>(() =>
            document.DeleteDraftConnection("imported-gate"));
    }

    [Fact]
    public void VersionFourRoundTripPreservesStructuredConditionGateAndGroup()
    {
        var document = CreateDocument();
        document.AddConnection(new NarrativeAuthoringConnection(
                "applies-to",
            null,
            "condition",
            "applies-to",
            "response",
            "conditions",
            null,
            false,
            AuthoringChangeState.New,
            [],
            ConditionConnectionKind.Gate));
        document.SetConditionGroupOperator(
            "response",
            ConditionLogicOperator.AnyOf);
        var serializer = new NarrativeAuthoringDocumentSerializer();

        var first = serializer.Serialize(document);
        var restored = serializer.Deserialize(first, "memory");
        var second = serializer.Serialize(restored);

        Assert.Equal(first, second);
        Assert.Equal(
            NarrativeAuthoringFormatVersion.Current,
            restored.FormatVersion);
        Assert.Equal(
            ConditionConnectionKind.Gate,
            Assert.Single(restored.Connections).Kind);
        Assert.Equal(
            ConditionLogicOperator.AnyOf,
            Assert.Single(restored.ConditionGroups).Operator);
        Assert.Equal(
            "skyrim.relationship.rank",
            restored.FindNode("condition")?.Condition?.Instance
                .DefinitionId.Value);
    }

    [Fact]
    public void LegacyVersionThreeConditionMigratesToCurrentFormat()
    {
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var current = Encoding.UTF8.GetString(serializer.Serialize(
            CreateDocument()));
        var legacy = current
            .Replace(
                "\"formatVersion\": 7",
                "\"formatVersion\": 3",
                StringComparison.Ordinal)
            .Replace(
                "\"definitionId\": \"skyrim.relationship.rank\",",
                "\"definitionId\": null,",
                StringComparison.Ordinal);

        var restored = serializer.Deserialize(
            Encoding.UTF8.GetBytes(legacy),
            "legacy");

        Assert.Equal(NarrativeAuthoringFormatVersion.Current, restored.FormatVersion);
        Assert.Equal(
            AuthoringConditionPreset.RelationshipRank,
            restored.FindNode("condition")?.Condition?.Preset);
    }

    private static NarrativeAuthoringDocument CreateDocument(
        NarrativeAuthoringConnection? connection = null)
    {
        var pins = AuthoringPinRegistry.Default;
        var condition = new ConditionInstance(
            new ConditionDefinitionId("skyrim.relationship.rank"),
            [
                new ConditionParameterValue(
                    "otherActor",
                    ConditionParameterKind.ActorOrReferenceIdentity,
                    "000014:Skyrim.esm",
                    "Player"),
            ],
            ConditionRunOnTargetKind.Subject,
            AuthoringComparisonOperator.GreaterThanOrEqual,
            "1");
        return new NarrativeAuthoringDocument(
            "condition-test",
            "test.adapter",
            "Test.esp",
            null,
            null,
            "quest",
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            [
                new NarrativeAuthoringNode(
                    "condition",
                    null,
                    AuthoringNodeKind.Condition,
                    "Condition",
                    new AuthoringPoint(0, 0),
                    false,
                    AuthoringChangeState.New,
                    [],
                    pins.GetPins(
                        AuthoringNodeKind.Condition,
                        false,
                        false),
                    condition: new AuthoringCondition(condition),
                    isEditableInDraft: true),
                new NarrativeAuthoringNode(
                    "response",
                    null,
                    AuthoringNodeKind.NpcResponse,
                    "Response",
                    new AuthoringPoint(100, 0),
                    false,
                    AuthoringChangeState.New,
                    [],
                    pins.GetPins(
                        AuthoringNodeKind.NpcResponse,
                        false,
                        false),
                    dialogueText: "Hello",
                    isEditableInDraft: true),
            ],
            connection is null ? [] : [connection]);
    }
}
