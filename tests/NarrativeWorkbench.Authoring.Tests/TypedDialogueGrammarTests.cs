using System.Text;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class TypedDialogueGrammarTests
{
    [Fact]
    public void GrammarAcceptsTypedPathsAndRejectsFlowIntoEntry()
    {
        var document = Document();
        var grammar = AuthoringGraphGrammar.Default;

        Assert.True(grammar.Validate(document, "root", "start", "response",
            "flow-in", ConditionConnectionKind.Flow).IsValid);
        var returnResult = grammar.Validate(document, "choice", "selected-path",
            "continuation", "continue-into-topic",
            ConditionConnectionKind.ReturnOrLink);
        Assert.True(returnResult.IsValid, returnResult.Message);
        Assert.False(grammar.Validate(document, "choice", "selected-path",
            "root", "conditions", ConditionConnectionKind.Flow).IsValid);
        Assert.True(grammar.Validate(document, "condition", "applies-to",
            "response", "conditions", ConditionConnectionKind.Gate).IsValid);
        Assert.False(grammar.Validate(document, "condition", "applies-to",
            "response", "flow-in", ConditionConnectionKind.Gate).IsValid);
    }

    [Fact]
    public void ConditionExposesOnlyTruthNeutralAttachmentPin()
    {
        var pins = AuthoringPinRegistry.Default.GetPins(
            AuthoringNodeKind.Condition, false, false);

        var pin = Assert.Single(pins);
        Assert.Equal(AuthoringPinSemantic.AppliesTo, pin.Semantic);
        Assert.DoesNotContain(pins, candidate =>
            candidate.Label.Contains("Pass", StringComparison.OrdinalIgnoreCase)
            || candidate.Label.Contains("Fail", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void VersionEightRoundTripPreservesTypedEvidence()
    {
        var group = new AuthoringImportedConditionGroup(
            [new AuthoringConditionGroupMember(0, "condition-source",
                ConditionSupportLevel.PartiallyRecognized, true, null,
                "InventedCondition() == 1")],
            ConditionLogicOperator.AnyOf,
            ConditionSupportLevel.PartiallyRecognized,
            false,
            "Synthetic condition is not editable.");
        var speaker = new AuthoringSpeakerOwnership(
            AuthoringSpeakerResolutionStatus.Resolved,
            [new AuthoringSpeakerCandidate("npc", "Example NPC",
                evidence: "Synthetic explicit speaker")]);
        var document = Document(group, speaker);
        var serializer = new NarrativeAuthoringDocumentSerializer();

        var first = serializer.Serialize(document);
        var restored = serializer.Deserialize(first, "memory");
        var second = serializer.Serialize(restored);
        var response = restored.FindNode("response")!;

        Assert.Equal(first, second);
        Assert.Equal(NarrativeAuthoringFormatVersion.Current,
            restored.FormatVersion);
        Assert.False(response.ImportedConditionGroup?.IsEditable);
        Assert.Equal(AuthoringSpeakerResolutionStatus.Resolved,
            response.SpeakerOwnership?.Status);
        Assert.True(response.EndsConversation);
        Assert.True(response.HasContinuation);
        Assert.Equal(AuthoringSourcePatternKind.Shared,
            response.SourcePattern);
        Assert.Equal(ConditionCapabilitySupport.Partial,
            response.ImportedConditionGroup?.DecodeSupport);
        Assert.Equal(
            ConditionSupportReasonCode.LegacyAssessmentUnavailable,
            response.ImportedConditionGroup?.UnsupportedReasonCode);
    }

    [Fact]
    public void CapabilityAggregateCountsPrimaryReasonsAndDimensions()
    {
        var unknown = Member(
            ConditionSupportReasonCode.UnknownFunction,
            ConditionCapabilitySupport.Partial,
            ConditionCapabilitySupport.Partial);
        var unresolved = Member(
            ConditionSupportReasonCode.UnresolvedIdentity,
            ConditionCapabilitySupport.Full,
            ConditionCapabilitySupport.Partial);
        var aggregate = ConditionSupportAggregate.Create(
            [unknown, unresolved]);

        Assert.Equal(2, aggregate.TotalMembers);
        Assert.Equal(1,
            aggregate.ByPrimaryReason[ConditionSupportReasonCode.UnknownFunction]);
        Assert.Equal(1,
            aggregate.ByPrimaryReason[ConditionSupportReasonCode.UnresolvedIdentity]);
        Assert.Equal(1,
            aggregate.DecodeSupport[ConditionCapabilitySupport.Full]);
        Assert.Equal(1,
            aggregate.DecodeSupport[ConditionCapabilitySupport.Partial]);
        Assert.Equal(2,
            aggregate.ExplanationSupport[ConditionCapabilitySupport.Partial]);
        Assert.Equal(2,
            aggregate.AuthoringSupport[ConditionCapabilitySupport.None]);
    }

    [Fact]
    public void GroupingBlockerDoesNotMakeDecodedMemberUnreadable()
    {
        var member = new AuthoringConditionGroupMember(
            0, "member", ConditionSupportLevel.FullyRecognized, false, null,
            "Known() == 1",
            new ConditionMemberCapabilityAssessment(
                "Known", true, true, [ConditionParameterKind.Boolean],
                true, true, true, true, true,
                ConditionCapabilitySupport.Full,
                ConditionCapabilitySupport.Full,
                ConditionCapabilitySupport.Full));
        var group = new AuthoringImportedConditionGroup(
            [member], ConditionLogicOperator.AllOf,
            ConditionSupportLevel.PartiallyRecognized, false,
            "Mixed boundary", ConditionCapabilitySupport.Full,
            ConditionCapabilitySupport.Full, ConditionCapabilitySupport.None,
            ConditionSupportReasonCode.BooleanGrouping);

        var aggregate = ConditionSupportAggregate.Create([group]);

        Assert.Equal(1,
            aggregate.ByPrimaryReason[ConditionSupportReasonCode.BooleanGrouping]);
        Assert.Equal(1,
            aggregate.DecodeSupport[ConditionCapabilitySupport.Full]);
        Assert.Equal(1,
            aggregate.ExplanationSupport[ConditionCapabilitySupport.Full]);
        Assert.Equal(1,
            aggregate.AuthoringSupport[ConditionCapabilitySupport.None]);
    }

    [Fact]
    public void VersionSixEntryMigratesAsConservativeBranchRoot()
    {
        var serializer = new NarrativeAuthoringDocumentSerializer();
        var json = Encoding.UTF8.GetString(serializer.Serialize(Document()))
            .Replace($"\"formatVersion\": {NarrativeAuthoringFormatVersion.Current}", "\"formatVersion\": 6",
                StringComparison.Ordinal)
            .Replace("\"entryRoles\": \"BranchRoot\"",
                "\"entryRoles\": \"Unknown\"", StringComparison.Ordinal);

        var restored = serializer.Deserialize(Encoding.UTF8.GetBytes(json),
            "v6");

        Assert.Equal(DialogueEntryRole.BranchRoot,
            restored.FindNode("root")?.EntryRoles);
    }

    private static NarrativeAuthoringDocument Document(
        AuthoringImportedConditionGroup? group = null,
        AuthoringSpeakerOwnership? speaker = null)
    {
        var pins = AuthoringPinRegistry.Default;
        NarrativeAuthoringNode Node(string id, AuthoringNodeKind kind,
            DialogueEntryRole roles = DialogueEntryRole.BranchRoot,
            AuthoringImportedConditionGroup? importedGroup = null,
            AuthoringSpeakerOwnership? ownership = null) => new(
                id, null, kind, id, new AuthoringPoint(0, 0), false,
                AuthoringChangeState.New, [],
                pins.GetPins(kind, false, false, entryRoles: roles),
                entryRoles: roles,
                importedConditionGroup: importedGroup,
                speakerOwnership: ownership,
                endsConversation: id == "response",
                hasContinuation: id == "response",
                sourcePattern: id == "response"
                    ? AuthoringSourcePatternKind.Shared
                    : AuthoringSourcePatternKind.Ordinary);
        return new NarrativeAuthoringDocument(
            "typed", "test", "Test.esp", null, null, "quest",
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            [
                Node("root", AuthoringNodeKind.DialogueEntry),
                Node("continuation", AuthoringNodeKind.DialogueEntry,
                    DialogueEntryRole.ContinuationEntry),
                Node("response", AuthoringNodeKind.NpcResponse,
                    importedGroup: group, ownership: speaker),
                Node("choice", AuthoringNodeKind.PlayerChoice),
                Node("condition", AuthoringNodeKind.Condition),
            ], []);
    }

    private static AuthoringConditionGroupMember Member(
        ConditionSupportReasonCode reason,
        ConditionCapabilitySupport decode,
        ConditionCapabilitySupport explanation) => new(
            0,
            Guid.NewGuid().ToString("N"),
            ConditionSupportLevel.Unsupported,
            false,
            null,
            "SyntheticCondition() == 1",
            new ConditionMemberCapabilityAssessment(
                "SyntheticCondition",
                reason != ConditionSupportReasonCode.UnknownFunction,
                false,
                [],
                true,
                true,
                reason != ConditionSupportReasonCode.UnresolvedIdentity,
                true,
                false,
                decode,
                explanation,
                ConditionCapabilitySupport.None,
                [new ConditionSupportReason(reason, "Synthetic blocker.")]));
}
