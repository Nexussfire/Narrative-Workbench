using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimConditionLibraryTests
{
    [Fact]
    public void RegistryHasStableUniqueOrderedIdsAndCategorySearch()
    {
        var library = SkyrimConditionLibrary.Default;

        Assert.Equal(
            library.Definitions.Count,
            library.Definitions.Select(definition => definition.Id)
                .Distinct().Count());
        Assert.Contains(
            library.Search("GetItemCount"),
            definition =>
                definition.Id.Value == "skyrim.inventory.item-count");
        Assert.Contains(
            library.Search("gold"),
            definition =>
                definition.Id.Value == "skyrim.inventory.item-count");
        Assert.All(
            library.Definitions,
            definition => Assert.NotEmpty(definition.Parameters));
    }

    [Fact]
    public void DuplicateDefinitionIdsAreRejected()
    {
        var definition = SkyrimConditionLibrary.Default.Definitions[0];

        var exception = Assert.Throws<ArgumentException>(() =>
            new SkyrimConditionLibrary([definition, definition]));

        Assert.Contains("Duplicate", exception.Message);
    }

    [Fact]
    public void FullyRecognizedDecodePreservesRawRunOnAndComparison()
    {
        var element = Condition(
            "GetRelationshipRank",
            "000014:Skyrim.esm",
            ">=",
            "1",
            runOn: "Reference",
            parameterDisplay: "Player");

        var result = new SkyrimConditionDecoder().Decode(element);

        Assert.Equal(ConditionSupportLevel.FullyRecognized, result.Outcome);
        Assert.True(result.IsEditable);
        Assert.Equal(
            "skyrim.relationship.rank",
            result.Instance?.DefinitionId.Value);
        Assert.Equal(
            ConditionRunOnTargetKind.Reference,
            result.Instance?.RunOnTarget);
        Assert.Equal(
            AuthoringComparisonOperator.GreaterThanOrEqual,
            result.Instance?.ComparisonOperator);
        Assert.Equal("1", result.Instance?.ComparisonValue);
        Assert.Equal(
            "GetRelationshipRank",
            result.Instance?.RawSource?.FunctionName);
        Assert.Equal(
            "000014:Skyrim.esm",
            result.Instance?.RawSource?.Fields["Parameter1Identity"]);
        Assert.Equal(ConditionCapabilitySupport.Full,
            result.Capability?.DecodeSupport);
        Assert.Equal(ConditionCapabilitySupport.Full,
            result.Capability?.ExplanationSupport);
        Assert.Equal(ConditionCapabilitySupport.Full,
            result.Capability?.AuthoringSupport);
    }

    [Fact]
    public void PartialUnsupportedAndInvalidOutcomesRemainReadOnly()
    {
        var partial = new SkyrimConditionDecoder().Decode(new SkyrimTopologyElement(
            Identity("partial"),
            SkyrimTopologyElementKind.Condition,
            "Partial",
            new Dictionary<string, string>
            {
                ["Function"] = "GetStage",
                ["ComparisonOperatorSymbol"] = ">=",
            }));
        var unsupported = new SkyrimConditionDecoder().Decode(
            Condition("UnknownFunction", "raw", "==", "1"));
        var invalid = new SkyrimConditionDecoder().Decode(
            new SkyrimTopologyElement(
                Identity("invalid"),
                SkyrimTopologyElementKind.Condition,
                "Invalid"));

        Assert.Equal(
            ConditionSupportLevel.PartiallyRecognized,
            partial.Outcome);
        Assert.False(partial.IsEditable);
        Assert.Equal(ConditionSupportLevel.Unsupported, unsupported.Outcome);
        Assert.NotNull(unsupported.Instance?.RawSource);
        Assert.Equal(
            ConditionSupportLevel.InvalidSourceData,
            invalid.Outcome);
        Assert.Null(invalid.Instance);
        Assert.Equal(ConditionSupportReasonCode.UnknownFunction,
            unsupported.Capability?.PrimaryBlockingReasonCode);
        Assert.Equal(ConditionCapabilitySupport.Partial,
            unsupported.Capability?.DecodeSupport);
        Assert.Equal(ConditionCapabilitySupport.Partial,
            unsupported.Capability?.ExplanationSupport);
        Assert.Equal(ConditionCapabilitySupport.None,
            unsupported.Capability?.AuthoringSupport);
        Assert.Equal(ConditionSupportReasonCode.DecodeFailure,
            invalid.Capability?.PrimaryBlockingReasonCode);
    }

    [Fact]
    public void UnresolvedIdentityIsReadableButNotAuthorable()
    {
        var result = new SkyrimConditionDecoder().Decode(Condition(
            "GetRelationshipRank",
            "000123:Example.esm",
            ">=",
            "1"));

        Assert.Equal(ConditionSupportLevel.FullyRecognized, result.Outcome);
        Assert.Equal(ConditionCapabilitySupport.Full,
            result.Capability?.DecodeSupport);
        Assert.Equal(ConditionCapabilitySupport.Partial,
            result.Capability?.ExplanationSupport);
        Assert.Equal(ConditionCapabilitySupport.None,
            result.Capability?.AuthoringSupport);
        Assert.Equal(ConditionSupportReasonCode.UnresolvedIdentity,
            result.Capability?.PrimaryBlockingReasonCode);
        Assert.False(result.IsEditable);
    }

    [Fact]
    public void LegacyNullRunOnReferenceDoesNotBecomeUnresolvedIdentity()
    {
        var element = Condition(
            "GetRelationshipRank",
            "000014:Skyrim.esm",
            ">=",
            "1",
            parameterDisplay: "Player");
        var metadata = element.Metadata.ToDictionary(pair => pair.Key, pair => pair.Value);
        metadata["RunOnReference"] = "Null";
        var legacy = new SkyrimTopologyElement(
            element.SourceIdentity,
            element.Kind,
            element.DisplayLabel,
            metadata);

        var decoded = new SkyrimConditionDecoder().Decode(legacy);

        Assert.True(decoded.Capability!.AreIdentitiesResolved);
        Assert.DoesNotContain(
            decoded.Capability.BlockingReasons,
            reason => reason.Code == ConditionSupportReasonCode.UnresolvedIdentity);
        Assert.Equal(
            "Absent",
            decoded.Instance!.RawSource!.Fields["RunOnReferenceResolutionState"]);
        Assert.False(decoded.Instance.RawSource.Fields.ContainsKey("RunOnReference"));
    }

    [Fact]
    public void MissingReferenceContextHasDistinctBlockingReason()
    {
        var element = Condition(
            "GetRelationshipRank",
            "000123:Missing.esm",
            ">=",
            "1");
        var metadata = element.Metadata.ToDictionary(pair => pair.Key, pair => pair.Value);
        metadata["Parameter1ResolutionState"] = "MissingReferenceContext";
        metadata["Parameter1ResolutionDiagnostic"] =
            "Missing.esm.nwref is missing.";
        var contextual = new SkyrimTopologyElement(
            element.SourceIdentity,
            element.Kind,
            element.DisplayLabel,
            metadata);

        var decoded = new SkyrimConditionDecoder().Decode(contextual);

        Assert.Equal(
            ConditionSupportReasonCode.CacheMissing,
            decoded.Capability!.PrimaryBlockingReasonCode);
        Assert.DoesNotContain(
            decoded.Capability.BlockingReasons,
            reason => reason.Code == ConditionSupportReasonCode.UnknownFunction);
    }

    [Fact]
    public void UnsupportedRunOnHasSpecificReasonWithoutLosingFunctionDecode()
    {
        var result = new SkyrimConditionDecoder().Decode(Condition(
            "GetRelationshipRank",
            "000014:Skyrim.esm",
            ">=",
            "1",
            runOn: "UnknownForm",
            parameterDisplay: "Player"));

        Assert.True(result.Capability?.IsFunctionRecognized);
        Assert.False(result.Capability?.IsRunOnDecoded);
        Assert.Equal(ConditionSupportReasonCode.UnsupportedRunOn,
            result.Capability?.PrimaryBlockingReasonCode);
        Assert.Equal(ConditionCapabilitySupport.Partial,
            result.Capability?.ExplanationSupport);
    }

    [Fact]
    public void PresentationUsesDefinitionForTitleDetailsAndRankWording()
    {
        var decoded = new SkyrimConditionDecoder().Decode(Condition(
            "GetRelationshipRank",
            "000014:Skyrim.esm",
            ">=",
            "1",
            parameterDisplay: "Player"));

        var result = new SkyrimConditionExpressionFormatter().Present(
            decoded.Instance!);

        Assert.Equal(
            "Condition: Relationship with Player",
            result.Title);
        Assert.Contains("Friend (1)", result.Summary);
        Assert.Contains(
            result.Details,
            detail => detail.Label == "Other actor"
                && detail.Value == "Player");
        Assert.Equal(
            "GetRelationshipRank(Player) >= 1",
            result.EngineExpression);
    }

    [Fact]
    public void ValidationRejectsWrongTypeAndMissingRequiredValue()
    {
        var instance = new ConditionInstance(
            new ConditionDefinitionId("skyrim.quest.stage"),
            [
                new ConditionParameterValue(
                    "quest",
                    ConditionParameterKind.NumericLiteral,
                    "12"),
            ],
            ConditionRunOnTargetKind.Subject,
            AuthoringComparisonOperator.GreaterThanOrEqual,
            null);

        var result = SkyrimConditionLibrary.Default.Validate(
            instance,
            "condition-node");

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Issues,
            issue => issue.Code == "CONDITION_PARAMETER_TYPE");
        Assert.Contains(
            result.Issues,
            issue => issue.Code == "CONDITION_COMPARISON_VALUE_REQUIRED");
        Assert.All(
            result.Issues,
            issue => Assert.Equal("condition-node", issue.ElementId));
    }

    [Fact]
    public void FullyRecognizedImportedConditionCanModifyAndRevertInDraft()
    {
        var quest = new SkyrimTopologyElement(
            Identity("quest"),
            SkyrimTopologyElementKind.Quest,
            "Quest");
        var condition = Condition(
            "GetInFaction",
            "000123:Skyrim.esm",
            "==",
            "1",
            parameterDisplay: "Thieves Guild");
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [quest, condition],
            [],
            new SkyrimQuestTopologyCompleteness(
                true,
                "Selected plugin",
                []),
            []);
        var projection = new SkyrimNarrativeProjection(
            quest.SourceIdentifier,
            [
                new SkyrimNarrativeNode(
                    "gate",
                    SkyrimNarrativeNodeKind.ConditionGate,
                    "Faction condition",
                    [condition.SourceIdentity],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [],
            [],
            true);
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection,
            "Example.esp",
            null,
            null,
            new Dictionary<string, AuthoringPoint>
            {
                ["gate"] = new(0, 0),
            },
            topology: topology);

        var node = Assert.Single(document.Nodes);
        Assert.False(node.IsEditableInDraft);
        Assert.Equal(
            ConditionSupportLevel.FullyRecognized,
            node.Condition?.Instance.SupportLevel);

        Assert.True(document.ModifySourceBackedNode("gate"));
        Assert.True(node.IsEditableInDraft);
        Assert.True(document.RevertSourceBackedNode("gate"));
        Assert.Equal(
            "000123:Skyrim.esm",
            node.Condition?.Instance.GetParameter("faction")?.Value);
        Assert.Equal(
            AuthoringChangeState.Unchanged,
            node.Condition?.Instance.ChangeState);
    }

    [Fact]
    public void ResolvedGetInCellDoesNotLockItsConditionGroup()
    {
        var node = CreateConditionNode(Condition(
            "GetInCell",
            "000A26F:Skyrim.esm",
            "==",
            "1",
            parameterDisplay: "The Bannered Mare"));

        var group = Assert.IsType<AuthoringImportedConditionGroup>(
            node.ImportedConditionGroup);
        Assert.True(group.IsEditable);
        Assert.Equal(ConditionCapabilitySupport.Full,
            group.AuthoringSupport);
        Assert.Equal(ConditionSupportReasonCode.None,
            group.UnsupportedReasonCode);
    }

    [Theory]
    [InlineData("Subject")]
    [InlineData("Target")]
    [InlineData("Reference")]
    [InlineData("CombatTarget")]
    [InlineData("LinkedReference")]
    [InlineData("QuestAlias")]
    public void GetInCellSupportsVerifiedReferenceRunOnForms(string runOn)
    {
        var decoded = new SkyrimConditionDecoder().Decode(Condition(
            "GetInCell",
            "000A26F:Skyrim.esm",
            "==",
            "1",
            runOn,
            "The Bannered Mare"));

        Assert.True(decoded.IsEditable);
        Assert.DoesNotContain(decoded.Capability!.BlockingReasons,
            reason => reason.Code
                == ConditionSupportReasonCode.UnsupportedRunOn);
    }

    [Fact]
    public void UnresolvedGetInCellLocksForIdentityRatherThanFunction()
    {
        var node = CreateConditionNode(Condition(
            "GetInCell",
            "000A26F:Skyrim.esm",
            "==",
            "1"));

        var group = Assert.IsType<AuthoringImportedConditionGroup>(
            node.ImportedConditionGroup);
        Assert.False(group.IsEditable);
        Assert.Equal(ConditionSupportReasonCode.UnresolvedIdentity,
            group.UnsupportedReasonCode);
        Assert.DoesNotContain("UnknownFunction", group.EditLockReason,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TypedButUnverifiedGetInCellParamLocksAsDefinitionReadOnly()
    {
        var node = CreateConditionNode(Condition(
            "GetInCellParam",
            "000A26F:Skyrim.esm",
            "==",
            "1",
            parameterDisplay: "The Bannered Mare"));

        var group = Assert.IsType<AuthoringImportedConditionGroup>(
            node.ImportedConditionGroup);
        Assert.False(group.IsEditable);
        Assert.Equal(ConditionSupportReasonCode.DefinitionReadOnly,
            group.UnsupportedReasonCode);
        Assert.Contains("recognized Skyrim CTDA", group.EditLockReason,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UntypedConditionDataRemainsUnknownEvenForAKnownFunctionName()
    {
        var source = Condition("GetDead", "0", "==", "1");
        var metadata = source.Metadata.ToDictionary(
            pair => pair.Key,
            pair => pair.Value,
            StringComparer.Ordinal);
        metadata["FunctionRecognition"] = "Unknown";
        var untyped = new SkyrimTopologyElement(
            source.SourceIdentity,
            source.Kind,
            source.DisplayLabel,
            metadata);

        var decoded = new SkyrimConditionDecoder().Decode(untyped);

        Assert.False(decoded.Capability?.IsFunctionRecognized);
        Assert.Equal(ConditionSupportReasonCode.UnknownFunction,
            decoded.Capability?.PrimaryBlockingReasonCode);
    }

    [Theory]
    [InlineData("-4", "Archnemesis")]
    [InlineData("-3", "Enemy")]
    [InlineData("-2", "Foe")]
    [InlineData("-1", "Rival")]
    [InlineData("0", "Acquaintance")]
    [InlineData("1", "Friend")]
    [InlineData("2", "Confidant")]
    [InlineData("3", "Ally")]
    [InlineData("4", "Lover")]
    [InlineData("7", "7")]
    public void RelationshipRankLabelsAreDeterministic(
        string rank,
        string expected)
    {
        Assert.Contains(expected, ConditionRelationshipRanks.Format(rank));
    }

    private static SkyrimTopologyElement Condition(
        string function,
        string parameter,
        string comparison,
        string value,
        string runOn = "Subject",
        string? parameterDisplay = null) =>
        new(
            Identity("condition"),
            SkyrimTopologyElementKind.Condition,
            function,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Function"] = function,
                ["Parameter1Identity"] = parameter,
                ["Parameter1Display"] =
                    parameterDisplay ?? $"[Unresolved {parameter}]",
                ["ComparisonOperatorSymbol"] = comparison,
                ["ComparisonValue"] = value,
                ["ComparisonValueRaw"] = value,
                ["RunOnType"] = runOn,
                ["IsOrCondition"] = bool.FalseString,
                ["EngineExpression"] =
                    $"{function}({parameter}) {comparison} {value}",
            });

    private static NarrativeAuthoringNode CreateConditionNode(
        SkyrimTopologyElement condition)
    {
        var quest = new SkyrimTopologyElement(
            Identity("quest"),
            SkyrimTopologyElementKind.Quest,
            "Quest");
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [quest, condition],
            [],
            new SkyrimQuestTopologyCompleteness(
                true,
                "Selected plugin",
                []),
            []);
        var projection = new SkyrimNarrativeProjection(
            quest.SourceIdentifier,
            [
                new SkyrimNarrativeNode(
                    "gate",
                    SkyrimNarrativeNodeKind.ConditionGate,
                    "Condition",
                    [condition.SourceIdentity],
                    SkyrimNarrativeSourceState.Resolved),
            ],
            [],
            [],
            true);
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            projection,
            "Example.esp",
            null,
            null,
            new Dictionary<string, AuthoringPoint>
            {
                ["gate"] = new(0, 0),
            },
            topology: topology);
        return Assert.Single(document.Nodes);
    }

    private static SkyrimTopologySourceIdentity Identity(string id) =>
        new(
            id,
            "Example.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
}
