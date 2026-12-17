using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.Bethesda.Skyrim;
using System.Diagnostics.CodeAnalysis;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimQuestTopologyMapperTests
{
    [Fact]
    public void MapsDialogueHierarchyInfoOrderingAndTopicLinks()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        quest.EditorID = "TopologyQuest";
        quest.Stages.Add(new Mutagen.Bethesda.Skyrim.QuestStage { Index = 10 });

        var firstTopic = mod.DialogTopics.AddNew();
        firstTopic.EditorID = "FirstTopic";
        firstTopic.Quest.SetTo(quest.FormKey);
        var secondTopic = mod.DialogTopics.AddNew();
        secondTopic.EditorID = "SecondTopic";
        secondTopic.Name = "What happens next?";
        secondTopic.Quest.SetTo(quest.FormKey);
        var branch = mod.DialogBranches.AddNew();
        branch.EditorID = "QuestBranch";
        branch.Quest.SetTo(quest.FormKey);
        branch.StartingTopic.SetTo(firstTopic.FormKey);
        firstTopic.Branch.SetTo(branch.FormKey);

        var firstInfo = new DialogResponses(mod)
        {
            EditorID = "FirstInfo",
            Flags = new DialogResponseFlags
            {
                Flags = DialogResponses.Flag.Goodbye,
            },
        };
        firstInfo.LinkTo.Add(
            new FormLink<IDialogTopicGetter>(secondTopic.FormKey));
        var externalTopic = new FormKey(
            ModKey.FromNameAndExtension("Master.esm"),
            0x456);
        firstInfo.LinkTo.Add(
            new FormLink<IDialogTopicGetter>(externalTopic));
        firstTopic.Responses.Add(firstInfo);

        var secondInfo = new DialogResponses(mod)
        {
            EditorID = "SecondInfo",
        };
        secondInfo.PreviousDialog.SetTo(firstInfo.FormKey);
        firstTopic.Responses.Add(secondInfo);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String);

        Assert.Contains(
            topology.Relationships,
            relationship =>
                relationship.SourceIdentifier == branch.FormKey.ToString()
                && relationship.Kind == SkyrimTopologyRelationshipKind.LinksTo
                && relationship.TargetIdentifier
                    == firstTopic.FormKey.ToString());
        Assert.Contains(
            topology.Relationships,
            relationship =>
                relationship.SourceIdentifier == firstTopic.FormKey.ToString()
                && relationship.Kind
                    == SkyrimTopologyRelationshipKind.Contains
                && relationship.TargetIdentifier
                    == firstInfo.FormKey.ToString());
        var mappedStage = Assert.Single(
            topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Stage);
        Assert.Equal("10", mappedStage.Metadata["StageNumber"]);
        Assert.Contains(
            topology.Relationships,
            relationship =>
                relationship.SourceIdentifier == firstInfo.FormKey.ToString()
                && relationship.Kind == SkyrimTopologyRelationshipKind.LinksTo
                && relationship.TargetIdentifier
                    == secondTopic.FormKey.ToString());
        Assert.Contains(
            topology.Relationships,
            relationship =>
                relationship.SourceIdentifier == firstTopic.FormKey.ToString()
                && relationship.Kind == SkyrimTopologyRelationshipKind.LinksTo
                && relationship.TargetIdentifier
                    == secondTopic.FormKey.ToString());
        Assert.Contains(
            topology.Relationships,
            relationship =>
                relationship.SourceIdentifier == firstInfo.FormKey.ToString()
                && relationship.Kind == SkyrimTopologyRelationshipKind.LinksTo
                && relationship.TargetIdentifier
                    == secondInfo.FormKey.ToString());
        Assert.Equal(
            bool.TrueString,
            topology.FindElement(firstInfo.FormKey.ToString())
                ?.Metadata["Goodbye"]);
        Assert.Equal(
            "What happens next?",
            topology.FindElement(secondTopic.FormKey.ToString())
                ?.Metadata["TopicText"]);
        Assert.Equal(
            SkyrimTopologySourceScope.ExternalReferenceUnresolved,
            topology.FindElement(externalTopic.ToString())
                ?.SourceIdentity.Scope);
        Assert.Contains(
            topology.Diagnostics,
            diagnostic => diagnostic.Message.Contains(
                externalTopic.ToString(),
                StringComparison.Ordinal));
    }

    [Fact]
    public void MissingOptionalRecordsProduceAnExplicitlyIncompleteTopology()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String);

        Assert.False(topology.Completeness.IsComplete);
        Assert.Single(topology.Elements);
        Assert.Empty(topology.Relationships);
        Assert.Contains(
            topology.Diagnostics,
            diagnostic => diagnostic.Message.Contains(
                "incomplete by design",
                StringComparison.Ordinal));
        Assert.Contains(
            topology.Completeness.Limitations,
            limitation => limitation.Contains(
                "masters",
                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void MapsStageJournalAndObjectiveEvidenceWithoutInventingStageLinks()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        quest.Aliases.Add(new QuestAlias
        {
            ID = 1,
            Name = "Target",
            Type = QuestAlias.TypeEnum.Reference,
        });
        var stage = new Mutagen.Bethesda.Skyrim.QuestStage { Index = 10 };
        var entry = new QuestLogEntry { Entry = "Started" };
        entry.Conditions.Add(new ConditionFloat
        {
            Data = new GetQuestRunningConditionData(),
            ComparisonValue = 1,
        });
        stage.LogEntries.Add(entry);
        quest.Stages.Add(stage);
        var objective = new QuestObjective
        {
            Index = 20,
            DisplayText = "Find the target",
        };
        var target = new QuestObjectiveTarget { AliasID = 1 };
        target.Conditions.Add(new ConditionFloat
        {
            Data = new GetQuestRunningConditionData(),
            ComparisonValue = 1,
        });
        objective.Targets.Add(target);
        quest.Objectives.Add(objective);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String);

        var mappedStage = Assert.Single(topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Stage);
        var log = Assert.Single(topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.StageLogEntry);
        var mappedObjective = Assert.Single(topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.QuestObjective);
        var mappedTarget = Assert.Single(topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.ObjectiveTarget);
        var alias = Assert.Single(topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Alias);

        Assert.Contains(topology.Relationships, relationship =>
            relationship.SourceIdentifier == mappedStage.SourceIdentifier
            && relationship.Kind == SkyrimTopologyRelationshipKind.Contains
            && relationship.TargetIdentifier == log.SourceIdentifier);
        Assert.Contains(topology.Relationships, relationship =>
            relationship.SourceIdentifier == mappedObjective.SourceIdentifier
            && relationship.Kind == SkyrimTopologyRelationshipKind.Contains
            && relationship.TargetIdentifier == mappedTarget.SourceIdentifier);
        Assert.Contains(topology.Relationships, relationship =>
            relationship.SourceIdentifier == mappedTarget.SourceIdentifier
            && relationship.Kind == SkyrimTopologyRelationshipKind.UsesAlias
            && relationship.TargetIdentifier == alias.SourceIdentifier);
        Assert.Equal(2, topology.Relationships.Count(relationship =>
            relationship.Kind == SkyrimTopologyRelationshipKind.GatedBy));
        Assert.DoesNotContain(topology.Relationships, relationship =>
            relationship.SourceIdentifier == mappedStage.SourceIdentifier
            && relationship.TargetIdentifier == mappedObjective.SourceIdentifier);
    }

    [Fact]
    public void MapsQuestAliasRoleAndExplicitReferenceIdentities()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        quest.EditorID = "AliasQuest";
        var fixedActor = new FormKey(
            ModKey.FromNameAndExtension("Skyrim.esm"),
            0xA2C94);
        var forcedReference = new FormKey(
            ModKey.FromNameAndExtension("Skyrim.esm"),
            0x1A67D);
        var alias = new QuestAlias
        {
            ID = 1,
            Name = "Steward",
            Type = QuestAlias.TypeEnum.Reference,
        };
        alias.UniqueActor.SetTo(fixedActor);
        alias.ForcedReference.SetTo(forcedReference);
        quest.Aliases.Add(alias);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String);

        var mapped = Assert.Single(
            topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Alias);
        Assert.Equal("1", mapped.Metadata["AliasId"]);
        Assert.Equal("Steward", mapped.Metadata["AliasName"]);
        Assert.Equal("Reference", mapped.Metadata["AliasRoleType"]);
        Assert.Equal("AliasQuest", mapped.Metadata["OwningQuest"]);
        Assert.Equal(
            fixedActor.ToString(),
            mapped.Metadata["FixedReferenceIdentity"]);
        Assert.Equal(
            forcedReference.ToString(),
            mapped.Metadata["ForcedReferenceIdentity"]);
    }

    [Fact]
    public void MapsSelectedPluginNpcSpeakerNameAndIdentity()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var npc = mod.Npcs.AddNew();
        npc.EditorID = "TestSpeaker";
        npc.Name = "Test Speaker";
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        info.Speaker.SetTo(npc.FormKey);
        topic.Responses.Add(info);
        var resolver = new SkyrimSelectedPluginIdentityResolver(
            mod,
            NarrativeWorkbench.ReferenceFormat.NwrefIdentityResolver.Empty);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            resolver);

        var mapped = Assert.Single(
            topology.Elements,
            element =>
                element.Kind == SkyrimTopologyElementKind.DialogueInfo);
        Assert.Equal(
            npc.FormKey.ToString(),
            mapped.Metadata["SpeakerIdentity"]);
        Assert.Equal("Test Speaker", mapped.Metadata["SpeakerDisplay"]);
        Assert.Contains(
            "NPC_ / TestSpeaker",
            mapped.Metadata["SpeakerTechnical"],
            StringComparison.Ordinal);
    }

    [Fact]
    public void SubjectConditionWithNullReferenceIsAbsentNotUnresolved()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var global = new FormKey(
            ModKey.FromNameAndExtension("Skyrim.esm"),
            0x123);
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        var data = new GetGlobalValueConditionData();
        data.Global.Link.SetTo(global);
        info.Conditions.Add(new ConditionFloat
        {
            Data = data,
            ComparisonValue = 1,
            CompareOperator = CompareOperator.GreaterThanOrEqualTo,
        });
        topic.Responses.Add(info);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String);
        var condition = Assert.Single(
            topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Condition);
        var decoded = new SkyrimConditionDecoder().Decode(condition);

        Assert.False(condition.Metadata.ContainsKey("RunOnReference"));
        Assert.Equal(
            "Absent",
            condition.Metadata["RunOnReferenceResolutionState"]);
        Assert.DoesNotContain(
            decoded.Capability!.BlockingReasons,
            reason => reason.Code
                is NarrativeWorkbench.Authoring.ConditionSupportReasonCode.UnresolvedIdentity
                or NarrativeWorkbench.Authoring.ConditionSupportReasonCode.IdentityNotFoundInValidCache);
    }

    [Fact]
    public void FormLinkOrIndexConditionParameterUsesResolvedDisplayAndRawIdentity()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        var target = new FormKey(
            ModKey.FromNameAndExtension("Skyrim.esm"),
            0x14);
        var data = new GetDistanceConditionData();
        data.Target.Link.SetTo(target);
        info.Conditions.Add(new ConditionFloat
        {
            Data = data,
            CompareOperator = CompareOperator.LessThan,
            ComparisonValue = 350,
        });
        topic.Responses.Add(info);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            NarrativeWorkbench.ReferenceFormat.NwrefIdentityResolver.Empty);
        var condition = Assert.Single(
            topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Condition);

        Assert.Equal(
            "Condition 1: GetDistance(Player) < 350",
            condition.DisplayLabel);
        Assert.Equal(
            target.ToString(),
            condition.Metadata["Parameter1Identity"]);
        Assert.Equal(
            target.ToString(),
            condition.Metadata["Parameter1Raw"]);
        var decoded = new SkyrimConditionDecoder().Decode(condition);
        Assert.Equal(
            "skyrim.location.distance",
            decoded.Instance?.DefinitionId.Value);
        Assert.DoesNotContain(
            "Mutagen.",
            condition.DisplayLabel,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            condition.Metadata.Values,
            value => value.Contains("Mutagen.", StringComparison.Ordinal));

        var explanation = new SkyrimConditionExplanationService().Explain(
            condition,
            topology);
        Assert.DoesNotContain(
            "Mutagen.",
            explanation.EngineExpression ?? string.Empty,
            StringComparison.Ordinal);
    }

    [Fact]
    public void FormLinkOrIndexConditionParameterPreservesUnresolvedReference()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        var target = new FormKey(
            ModKey.FromNameAndExtension("Missing.esp"),
            0x123);
        var data = new GetDistanceConditionData();
        data.Target.Link.SetTo(target);
        info.Conditions.Add(new ConditionFloat
        {
            Data = data,
            CompareOperator = CompareOperator.LessThan,
            ComparisonValue = 350,
        });
        topic.Responses.Add(info);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            NarrativeWorkbench.ReferenceFormat.NwrefIdentityResolver.Empty);
        var condition = Assert.Single(
            topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Condition);

        Assert.Equal(
            $"Condition 1: GetDistance([Unresolved {target}]) < 350",
            condition.DisplayLabel);
        Assert.Equal(target.ToString(), condition.Metadata["Parameter1Raw"]);
        Assert.DoesNotContain(
            "Mutagen.",
            condition.DisplayLabel,
            StringComparison.Ordinal);
    }

    [Fact]
    public void FormLinkOrIndexConditionParameterPreservesUnresolvedIndex()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        var data = new GetDistanceConditionData();
        data.Target.Index = 7;
        info.Conditions.Add(new ConditionFloat
        {
            Data = data,
            CompareOperator = CompareOperator.LessThan,
            ComparisonValue = 350,
        });
        topic.Responses.Add(info);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            NarrativeWorkbench.ReferenceFormat.NwrefIdentityResolver.Empty);
        var condition = Assert.Single(
            topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Condition);

        Assert.Equal(
            "Condition 1: GetDistance([Unresolved reference index 7]) < 350",
            condition.DisplayLabel);
        Assert.Equal("Index:7", condition.Metadata["Parameter1Raw"]);
        Assert.Equal("7", condition.Metadata["Parameter1Index"]);
        Assert.DoesNotContain(
            "Mutagen.",
            condition.DisplayLabel,
            StringComparison.Ordinal);
    }

    [Fact]
    public void GetInCellUsesTypedCellEvidenceAndBecomesAuthorableWhenResolved()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        var cell = new FormKey(
            ModKey.FromNameAndExtension("Skyrim.esm"),
            0xA26F);
        var data = new GetInCellConditionData();
        data.Cell.Link.SetTo(cell);
        info.Conditions.Add(new ConditionFloat
        {
            Data = data,
            CompareOperator = CompareOperator.EqualTo,
            ComparisonValue = 1,
        });
        topic.Responses.Add(info);
        var resolver = new SingleIdentityResolver(new(
            cell.ToString(),
            "Skyrim.esm",
            "CELL",
            "WhiterunBanneredMare",
            "The Bannered Mare",
            NarrativeWorkbench.ReferenceFormat.NwrefLocalizationState.Resolved,
            false));

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            resolver);
        var condition = Assert.Single(
            topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Condition);
        var decoded = new SkyrimConditionDecoder().Decode(condition);

        Assert.Equal("GetInCell", condition.Metadata["Function"]);
        Assert.Equal("TypedMutagen",
            condition.Metadata["FunctionRecognition"]);
        Assert.Equal("FormLinkOrIndex",
            condition.Metadata["Parameter1StructureStorage"]);
        Assert.Equal("Cell",
            condition.Metadata["Parameter1StructureValueKind"]);
        Assert.Equal(cell.ToString(),
            condition.Metadata["Parameter1Identity"]);
        Assert.Equal("The Bannered Mare",
            condition.Metadata["Parameter1Display"]);
        Assert.Equal("skyrim.location.cell",
            decoded.Instance?.DefinitionId.Value);
        Assert.True(decoded.IsEditable);
        Assert.Equal(
            NarrativeWorkbench.Authoring.ConditionCapabilitySupport.Full,
            decoded.Capability?.AuthoringSupport);
        Assert.DoesNotContain("Mutagen.", condition.DisplayLabel,
            StringComparison.Ordinal);
        Assert.DoesNotContain(condition.Metadata.Values,
            value => value.Contains("Mutagen.", StringComparison.Ordinal));
    }

    [Fact]
    public void GetInCellReferenceIndexRemainsExplicitAndNonAuthorable()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        var data = new GetInCellConditionData();
        data.Cell.Index = 7;
        info.Conditions.Add(new ConditionFloat
        {
            Data = data,
            ComparisonValue = 1,
        });
        topic.Responses.Add(info);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            NarrativeWorkbench.ReferenceFormat.NwrefIdentityResolver.Empty);
        var condition = Assert.Single(topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Condition);
        var decoded = new SkyrimConditionDecoder().Decode(condition);

        Assert.Equal("Index:7", condition.Metadata["Parameter1Raw"]);
        Assert.Equal("[Unresolved reference index 7]",
            condition.Metadata["Parameter1Display"]);
        Assert.False(decoded.IsEditable);
        Assert.Equal(
            NarrativeWorkbench.Authoring.ConditionSupportReasonCode.UnresolvedIdentity,
            decoded.Capability?.PrimaryBlockingReasonCode);
    }

    [Fact]
    public void GetInCellParamIsStructurallyKnownButRemainsReadOnly()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        var data = new GetInCellParamConditionData();
        data.Cell.Index = 2;
        data.Target.Index = 3;
        info.Conditions.Add(new ConditionFloat
        {
            Data = data,
            ComparisonValue = 1,
        });
        topic.Responses.Add(info);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            NarrativeWorkbench.ReferenceFormat.NwrefIdentityResolver.Empty);
        var condition = Assert.Single(topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Condition);
        var decoded = new SkyrimConditionDecoder().Decode(condition);

        Assert.Equal("TypedMutagen",
            condition.Metadata["FunctionRecognition"]);
        Assert.Equal("Index:2", condition.Metadata["Parameter1Raw"]);
        Assert.Equal("Index:3", condition.Metadata["Parameter2Raw"]);
        Assert.False(decoded.IsEditable);
        Assert.True(decoded.Capability?.IsFunctionRecognized);
        Assert.Equal(
            NarrativeWorkbench.Authoring.ConditionSupportReasonCode.DefinitionReadOnly,
            decoded.Capability?.PrimaryBlockingReasonCode);
        Assert.Contains("authoring definition is not verified",
            decoded.Diagnostics.Single().Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void QuestVariableStringParameterIsPreservedAndAuthorable()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        var data = new GetVMQuestVariableConditionData
        {
            VariableName = "DialogueEnabled_var",
        };
        data.Quest.Link.SetTo(quest.FormKey);
        info.Conditions.Add(new ConditionFloat
        {
            Data = data,
            CompareOperator = CompareOperator.EqualTo,
            ComparisonValue = 1,
        });
        topic.Responses.Add(info);
        var resolver = new SingleIdentityResolver(new(
            quest.FormKey.ToString(),
            mod.ModKey.FileName.String,
            "QUST",
            "VariableQuest",
            null,
            NarrativeWorkbench.ReferenceFormat.NwrefLocalizationState.Absent,
            false));

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            resolver);
        var condition = Assert.Single(topology.Elements,
            element => element.Kind == SkyrimTopologyElementKind.Condition);
        var decoded = new SkyrimConditionDecoder().Decode(condition);

        Assert.Equal("DialogueEnabled_var",
            condition.Metadata["Parameter2Raw"]);
        Assert.Equal("DialogueEnabled_var",
            condition.Metadata["Parameter2Display"]);
        Assert.Equal("VariableName",
            condition.Metadata["Parameter2StructureValueKind"]);
        Assert.Equal("DialogueEnabled_var",
            decoded.Instance?.GetParameter("variable")?.Value);
        Assert.True(decoded.IsEditable);
    }

    private static SkyrimMod CreateMod()
    {
        return new SkyrimMod(
            ModKey.FromNameAndExtension("Topology.esp"),
            SkyrimRelease.SkyrimSE);
    }

    private sealed class SingleIdentityResolver(
        NarrativeWorkbench.ReferenceFormat.NwrefIdentityRecord record)
        : NarrativeWorkbench.ReferenceFormat.IIdentityResolver
    {
        public bool HasPlugin(string sourcePluginName) =>
            sourcePluginName.Equals(record.SourcePluginName,
                StringComparison.OrdinalIgnoreCase);

        public bool TryResolve(
            string sourceIdentity,
            [NotNullWhen(true)]
            out NarrativeWorkbench.ReferenceFormat.ResolvedReferenceIdentity?
                identity)
        {
            if (sourceIdentity.Equals(record.SourceIdentity,
                    StringComparison.OrdinalIgnoreCase))
            {
                identity = new(record);
                return true;
            }

            identity = null;
            return false;
        }

        public string ResolveDisplayLabel(string sourceIdentity) =>
            TryResolve(sourceIdentity, out var identity)
                ? identity!.HumanReadableLabel
                : $"[Unresolved {sourceIdentity}]";
    }
}
