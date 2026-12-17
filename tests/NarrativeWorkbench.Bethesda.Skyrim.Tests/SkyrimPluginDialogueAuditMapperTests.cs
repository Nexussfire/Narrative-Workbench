using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Strings;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimPluginDialogueAuditMapperTests
{
    [Fact]
    public void AccountsForInfoWithOrderingContinuationAndSpeakerEvidence()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var speaker = mod.Npcs.AddNew();
        speaker.EditorID = "AuditSpeaker";
        speaker.Name = "Audit Speaker";
        var topic = mod.DialogTopics.AddNew();
        topic.EditorID = "AuditTopic";
        topic.Quest.SetTo(quest.FormKey);
        var continuation = mod.DialogTopics.AddNew();
        continuation.EditorID = "Continuation";
        continuation.Quest.SetTo(quest.FormKey);

        var first = new DialogResponses(mod)
        {
            EditorID = "FirstInfo",
            Flags = new DialogResponseFlags
            {
                Flags = DialogResponses.Flag.Goodbye,
            },
        };
        first.Speaker.SetTo(speaker.FormKey);
        first.Responses.Add(new DialogResponse
        {
            ResponseNumber = 2,
            Text = "Second spoken line",
        });
        first.Responses.Add(new DialogResponse
        {
            ResponseNumber = 1,
            Text = "First source-following line",
        });
        first.LinkTo.Add(new FormLink<IDialogTopicGetter>(continuation.FormKey));
        topic.Responses.Add(first);

        var second = new DialogResponses(mod) { EditorID = "SecondInfo" };
        second.PreviousDialog.SetTo(first.FormKey);
        topic.Responses.Add(second);
        var resolver = new SkyrimSelectedPluginIdentityResolver(
            mod,
            NarrativeWorkbench.ReferenceFormat.NwrefIdentityResolver.Empty);

        var audit = SkyrimPluginDialogueAuditMapper.Map(mod, resolver);

        Assert.Equal(2, audit.Infos.Count);
        var mapped = audit.Infos.Single(value => value.EditorId == "FirstInfo");
        Assert.Equal(SkyrimInfoGraphInclusionKind.QuestLocal,
            mapped.GraphInclusion);
        Assert.Contains(SkyrimInfoOwnershipKind.Quest, mapped.Ownership);
        Assert.Equal([2, 1], mapped.ResponseLines
            .Select(value => value.ResponseNumber));
        Assert.Equal(0, mapped.ResponseLines[0].SourceOrder);
        Assert.Equal(continuation.FormKey.ToString(),
            Assert.Single(mapped.OutgoingTopicIdentities));
        Assert.False(mapped.OutgoingTopicOrderIsProven);
        Assert.True(mapped.IsGoodbye);
        Assert.False(mapped.IsProvenTerminal);
        Assert.False(mapped.HasStructuralTerminalShape);
        Assert.Equal(SkyrimInfoSpeakerEvidenceKind.ExplicitNpc,
            mapped.SpeakerEvidence);
        Assert.Equal("Audit Speaker", mapped.SpeakerDisplay);

        var orderedSecond = audit.Infos.Single(value =>
            value.EditorId == "SecondInfo");
        Assert.Equal(1, orderedSecond.DialLocalOrder);
        Assert.Equal(first.FormKey.ToString(),
            orderedSecond.PreviousInfoIdentity);
        Assert.Equal(SkyrimInterpretationStatus.Resolved,
            orderedSecond.PredecessorStatus);
    }

    [Fact]
    public void PreservesSharedAndSceneOwnershipWithoutInventingQuestOwnership()
    {
        var mod = CreateMod();
        var sharedTopic = mod.DialogTopics.AddNew();
        sharedTopic.EditorID = "SharedTopic";
        sharedTopic.Subtype = DialogTopic.SubtypeEnum.SharedInfo;
        var sharedInfo = new DialogResponses(mod) { EditorID = "SharedInfo" };
        sharedTopic.Responses.Add(sharedInfo);

        var sceneTopic = mod.DialogTopics.AddNew();
        sceneTopic.EditorID = "SceneTopic";
        sceneTopic.Category = DialogTopic.CategoryEnum.Scene;
        var sceneInfo = new DialogResponses(mod) { EditorID = "SceneInfo" };
        sceneTopic.Responses.Add(sceneInfo);
        var scene = mod.Scenes.AddNew();
        scene.EditorID = "AuditScene";
        var action = new SceneAction
        {
            Type = SceneAction.TypeEnum.Dialog,
            Name = "Scene dialogue",
        };
        action.Topic.SetTo(sceneTopic.FormKey);
        scene.Actions.Add(action);

        var audit = SkyrimPluginDialogueAuditMapper.Map(mod);

        var shared = audit.Infos.Single(value => value.EditorId == "SharedInfo");
        Assert.Equal(SkyrimInfoGraphInclusionKind.SharedWithoutQuestOwner,
            shared.GraphInclusion);
        Assert.Contains(SkyrimInfoOwnershipKind.Shared, shared.Ownership);
        var sceneOwned = audit.Infos.Single(value => value.EditorId == "SceneInfo");
        Assert.Equal(SkyrimInfoGraphInclusionKind.SceneContainerOnly,
            sceneOwned.GraphInclusion);
        Assert.Contains(SkyrimInfoOwnershipKind.Scene, sceneOwned.Ownership);
        Assert.Equal(scene.FormKey.ToString(),
            Assert.Single(sceneOwned.SceneIdentities));
        Assert.All(audit.Infos, value => Assert.NotEmpty(value.GraphInclusionReason));
    }

    [Fact]
    public void AccountsForOverrideIdentityContainedInSelectedPlugin()
    {
        var mod = CreateMod();
        var master = ModKey.FromNameAndExtension("Master.esm");
        var topic = new DialogTopic(
            new FormKey(master, 0x100),
            SkyrimRelease.SkyrimSE)
        {
            EditorID = "OverriddenTopic",
        };
        var info = new DialogResponses(
            new FormKey(master, 0x101),
            SkyrimRelease.SkyrimSE)
        {
            EditorID = "OverriddenInfo",
        };
        topic.Responses.Add(info);
        mod.DialogTopics.Add(topic);

        var audit = SkyrimPluginDialogueAuditMapper.Map(mod);

        var mapped = Assert.Single(audit.Infos);
        Assert.Equal(info.FormKey.ToString(), mapped.SourceIdentity);
        Assert.Equal(mod.ModKey.FileName.String, mapped.SourcePlugin);
        Assert.Equal(SkyrimInfoGraphInclusionKind.NoQuestEvidence,
            mapped.GraphInclusion);
    }

    [Fact]
    public void PreservesSharedReuseWalkAwayAndCrossDialPredecessorEvidence()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var firstTopic = mod.DialogTopics.AddNew();
        firstTopic.Quest.SetTo(quest.FormKey);
        var sharedSource = new DialogResponses(mod);
        firstTopic.Responses.Add(sharedSource);
        var secondTopic = mod.DialogTopics.AddNew();
        secondTopic.Quest.SetTo(quest.FormKey);
        var walkAwayTopic = mod.DialogTopics.AddNew();
        walkAwayTopic.Quest.SetTo(quest.FormKey);
        var reuse = new DialogResponses(mod);
        reuse.ResponseData.SetTo(sharedSource.FormKey);
        reuse.PreviousDialog.SetTo(sharedSource.FormKey);
        reuse.WalkAwayTopic.SetTo(walkAwayTopic.FormKey);
        secondTopic.Responses.Add(reuse);

        var audit = SkyrimPluginDialogueAuditMapper.Map(mod);
        var mapped = audit.Infos.Single(
            value => value.SourceIdentity == reuse.FormKey.ToString());

        Assert.True(mapped.ReusesSharedResponseData);
        Assert.Equal(sharedSource.FormKey.ToString(),
            mapped.SharedResponseDataIdentity);
        Assert.Contains(SkyrimInfoOwnershipKind.Shared, mapped.Ownership);
        Assert.Equal(SkyrimInterpretationStatus.Partial,
            mapped.PredecessorStatus);
        var continuation = Assert.Single(mapped.TopicContinuations);
        Assert.Equal("WalkAwayTopic", continuation.RelationshipKind);
        Assert.Equal(walkAwayTopic.FormKey.ToString(),
            continuation.TargetIdentity);
        Assert.Contains(mapped.Diagnostics, value => value.Message.Contains(
            "different DIAL",
            StringComparison.Ordinal));

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            dialogueAudit: audit);
        Assert.Contains(topology.Relationships, relationship =>
            relationship.SourceIdentifier == reuse.FormKey.ToString()
            && relationship.Kind == SkyrimTopologyRelationshipKind.References
            && relationship.TargetIdentifier == sharedSource.FormKey.ToString());
        Assert.Contains(topology.Relationships, relationship =>
            relationship.SourceIdentifier == reuse.FormKey.ToString()
            && relationship.Kind == SkyrimTopologyRelationshipKind.References
            && relationship.TargetIdentifier == walkAwayTopic.FormKey.ToString());
    }

    [Fact]
    public void PreservesConditionGroupingAndMissingOptionalStates()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        info.Conditions.Add(new ConditionFloat
        {
            Data = new GetQuestRunningConditionData(),
            Flags = Condition.Flag.OR,
            ComparisonValue = 1,
        });
        topic.Responses.Add(info);

        var mapped = Assert.Single(
            SkyrimPluginDialogueAuditMapper.Map(mod).Infos);

        Assert.Equal("Contains OR grouping markers",
            mapped.ConditionGroupState);
        Assert.Equal(SkyrimInterpretationStatus.Partial,
            mapped.ConditionStatus);
        Assert.Equal(SkyrimInfoSpeakerEvidenceKind.None,
            mapped.SpeakerEvidence);
        Assert.Equal(SkyrimInterpretationStatus.Absent,
            mapped.SpeakerStatus);
        Assert.Equal(SkyrimInterpretationStatus.Absent,
            mapped.LocalizationStatus);
        Assert.Equal(SkyrimInterpretationStatus.Absent,
            mapped.PredecessorStatus);
    }

    [Fact]
    public void PreservesTopicInfoPresentationBehaviorAndResponseMetadata()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.EditorID = "ChoiceTopic";
        topic.Name = "Topic-level choice text";
        topic.Quest.SetTo(quest.FormKey);
        var sound = mod.SoundDescriptors.AddNew();
        var speakerIdle = mod.IdleAnimations.AddNew();
        var listenerIdle = mod.IdleAnimations.AddNew();
        var audioOutput = mod.SoundOutputModels.AddNew();
        var allFlags = DialogResponses.Flag.Goodbye
            | DialogResponses.Flag.Random
            | DialogResponses.Flag.SayOnce
            | DialogResponses.Flag.RandomEnd
            | DialogResponses.Flag.InvisibleContinue
            | DialogResponses.Flag.WalkAway
            | DialogResponses.Flag.WalkAwayInvisibleInMenu
            | DialogResponses.Flag.ForceSubtitle
            | DialogResponses.Flag.CanMoveWhileGreeting
            | DialogResponses.Flag.NoLipFile
            | DialogResponses.Flag.RequiresPostProcessing
            | DialogResponses.Flag.AudioOutputOverride
            | DialogResponses.Flag.SpendsFavorPoints;
        var info = new DialogResponses(mod)
        {
            EditorID = "ChoiceInfo",
            Prompt = "INFO-specific prompt",
            Flags = new DialogResponseFlags
            {
                Flags = allFlags,
                ResetHours = 12.5f,
            },
            FavorLevel = Mutagen.Bethesda.Skyrim.FavorLevel.Medium,
            MajorFlags = DialogResponses.MajorFlag.ActorChanged,
            DATA = new byte[] { 1, 2, 3 },
        };
        info.AudioOutputOverride.SetTo(audioOutput.FormKey);
        info.UnknownData.Add(new DialogResponsesUnknownData { NEXT = true });
        info.Responses.Add(new DialogResponse
        {
            ResponseNumber = 7,
            Text = "Spoken response",
            Flags = DialogResponse.Flag.UseEmotionAnimation,
            ScriptNotes = "Performance note",
            Edits = "Editorial note",
        });
        info.Responses[0].Sound.SetTo(sound.FormKey);
        info.Responses[0].SpeakerIdleAnimation.SetTo(speakerIdle.FormKey);
        info.Responses[0].ListenerIdleAnimation.SetTo(listenerIdle.FormKey);
        topic.Responses.Add(info);

        var mapped = Assert.Single(
            SkyrimPluginDialogueAuditMapper.Map(mod).Infos);

        Assert.Equal("Topic-level choice text", mapped.TopicText);
        Assert.Equal("INFO-specific prompt", mapped.Prompt);
        Assert.Equal(SkyrimLocalizationState.Resolved,
            mapped.TopicTextLocalizationState);
        Assert.Equal(SkyrimLocalizationState.Resolved,
            mapped.PromptLocalizationState);
        Assert.Equal(
            Enum.GetValues<DialogResponses.Flag>()
                .Where(flag => flag != 0 && allFlags.HasFlag(flag))
                .Select(flag => flag.ToString()),
            mapped.BehaviorFlags);
        Assert.Equal(12.5f, mapped.ResetHours);
        Assert.Equal("Medium", mapped.FavorLevel);
        Assert.Contains("ActorChanged", mapped.MajorFlags);
        Assert.Equal(audioOutput.FormKey.ToString(),
            mapped.AudioOutputOverride?.RawIdentity);
        Assert.True(mapped.HasRawData);
        Assert.Equal(1, mapped.UninterpretedDataCount);

        var response = Assert.Single(mapped.ResponseLines);
        Assert.Equal(sound.FormKey.ToString(), response.Sound?.RawIdentity);
        Assert.Equal("UseEmotionAnimation", response.Flags);
        Assert.Equal("Performance note", response.ScriptNotes);
        Assert.Equal("Editorial note", response.Edits);
        Assert.Equal(speakerIdle.FormKey.ToString(),
            response.SpeakerIdleAnimation?.RawIdentity);
        Assert.Equal(listenerIdle.FormKey.ToString(),
            response.ListenerIdleAnimation?.RawIdentity);
    }

    [Fact]
    public void PreservesInfoVmadStructureWithoutInterpretingBehavior()
    {
        var mod = CreateMod();
        var topic = mod.DialogTopics.AddNew();
        var info = new DialogResponses(mod);
        var adapter = new DialogResponsesAdapter
        {
            ScriptFragments = new ScriptFragments
            {
                FileName = "Fragments:Quests:QF_AuditQuest",
                OnBegin = new ScriptFragment
                {
                    ScriptName = "QF_AuditQuest",
                    FragmentName = "Fragment_0",
                },
                OnEnd = new ScriptFragment
                {
                    ScriptName = "QF_AuditQuest",
                    FragmentName = "Fragment_1",
                },
            },
        };
        var script = new ScriptEntry
        {
            Name = "AuditAttachedScript",
            Flags = ScriptEntry.Flag.Local,
        };
        script.Properties.Add(new ScriptStringProperty
        {
            Name = "Purpose",
            Data = "Structural evidence only",
        });
        adapter.Scripts.Add(script);
        info.VirtualMachineAdapter = adapter;
        topic.Responses.Add(info);

        var mapped = Assert.Single(
            SkyrimPluginDialogueAuditMapper.Map(mod).Infos);

        Assert.True(mapped.HasVirtualMachineAdapter);
        Assert.Equal(SkyrimInterpretationStatus.Partial,
            mapped.VmadEvidence.StructuralStatus);
        var mappedScript = Assert.Single(mapped.VmadEvidence.Scripts);
        Assert.Equal("AuditAttachedScript", mappedScript.Name);
        var property = Assert.Single(mappedScript.Properties);
        Assert.Equal("Purpose", property.Name);
        Assert.Equal("String", property.ValueKind);
        Assert.Equal("Structural evidence only", property.ValueDisplay);
        Assert.Equal(["OnBegin", "OnEnd"], mapped.VmadEvidence.Fragments
            .Select(value => value.Slot));
        Assert.All(mapped.VmadEvidence.Fragments, fragment =>
            Assert.Equal("QF_AuditQuest", fragment.ScriptName));
        Assert.Contains(mapped.Diagnostics, diagnostic => diagnostic.Message
            .Contains("without interpreting Papyrus behavior",
                StringComparison.Ordinal));
    }

    [Fact]
    public void KeepsUnresolvedTopicPromptAndResponseLocalizationDistinct()
    {
        var mod = CreateMod();
        var topic = mod.DialogTopics.AddNew();
        topic.Name = MissingEnglish("Sujet localise");
        var info = new DialogResponses(mod)
        {
            Prompt = MissingEnglish("Invite localisee"),
        };
        info.Responses.Add(new DialogResponse
        {
            Text = MissingEnglish("Reponse localisee"),
        });
        topic.Responses.Add(info);

        var mapped = Assert.Single(
            SkyrimPluginDialogueAuditMapper.Map(mod).Infos);

        Assert.Null(mapped.TopicText);
        Assert.Null(mapped.Prompt);
        Assert.Null(Assert.Single(mapped.ResponseLines).Text);
        Assert.Equal(SkyrimLocalizationState.Unresolved,
            mapped.TopicTextLocalizationState);
        Assert.Equal(SkyrimLocalizationState.Unresolved,
            mapped.PromptLocalizationState);
        Assert.Equal(SkyrimLocalizationState.Unresolved,
            mapped.ResponseLines[0].LocalizationState);
        Assert.Equal(SkyrimInterpretationStatus.Unresolved,
            mapped.Completeness.Prompt);
        Assert.Equal(SkyrimInterpretationStatus.Unresolved,
            mapped.Completeness.Responses);
    }

    [Fact]
    public void MissingMasterIdentityRemainsRawAndUnresolved()
    {
        var mod = CreateMod();
        var topic = mod.DialogTopics.AddNew();
        var info = new DialogResponses(mod);
        var externalSound = new FormKey(
            ModKey.FromNameAndExtension("UnavailableMaster.esm"),
            0x1234);
        var response = new DialogResponse { Text = "Line" };
        response.Sound.SetTo(externalSound);
        info.Responses.Add(response);
        topic.Responses.Add(info);

        var mapped = Assert.Single(
            SkyrimPluginDialogueAuditMapper.Map(mod).Infos);
        var sound = Assert.IsType<SkyrimInfoReferencedIdentity>(
            Assert.Single(mapped.ResponseLines).Sound);

        Assert.Equal(externalSound.ToString(), sound.RawIdentity);
        Assert.Equal(SkyrimInterpretationStatus.Unresolved, sound.Status);
        Assert.Equal(SkyrimInterpretationStatus.Unresolved,
            mapped.Completeness.ReferencedIdentities);
        Assert.Contains(mapped.Diagnostics, diagnostic =>
            diagnostic.SourceContext == mapped.SourceIdentity
            && diagnostic.Message.Contains(
                externalSound.ToString(),
                StringComparison.Ordinal));
    }

    [Fact]
    public void MapsSceneAsOrderedReadOnlyContainer()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        var package = mod.Packages.AddNew();
        var scene = mod.Scenes.AddNew();
        scene.EditorID = "ContainerScene";
        scene.Quest.SetTo(quest.FormKey);
        scene.Actors.Add(new SceneActor { ID = 3 });
        scene.Phases.Add(new ScenePhase { Name = "Opening" });
        scene.Phases.Add(new ScenePhase { Name = "Closing" });
        var action = new SceneAction
        {
            Name = "Speak",
            Type = SceneAction.TypeEnum.Dialog,
            ActorID = 3,
            StartPhase = 0,
            EndPhase = 1,
        };
        action.Topic.SetTo(topic.FormKey);
        action.Packages.Add(new FormLink<IPackageGetter>(package.FormKey));
        scene.Actions.Add(action);
        scene.VirtualMachineAdapter = new SceneAdapter();

        var mapped = Assert.Single(
            SkyrimPluginDialogueAuditMapper.Map(mod).Scenes);

        Assert.Equal(quest.FormKey.ToString(), mapped.QuestIdentity);
        Assert.Equal([3], mapped.ActorAliasIds);
        Assert.Equal(["Opening", "Closing"],
            mapped.Phases.Select(value => value.DisplayLabel));
        var mappedAction = Assert.Single(mapped.Actions);
        Assert.Equal(0, mappedAction.SourceOrder);
        Assert.Equal(3, mappedAction.ActorAliasId);
        Assert.Equal(topic.FormKey.ToString(), mappedAction.TopicIdentity);
        Assert.Equal(package.FormKey.ToString(),
            Assert.Single(mappedAction.PackageIdentities));
        Assert.Equal(
            SkyrimSceneSpatialSetupState.PackageOrLocationEvidencePresent,
            mapped.SpatialSetupState);
        Assert.Contains(mapped.SpatialSetupEvidence, value => value.Contains(
            package.FormKey.ToString(),
            StringComparison.Ordinal));
        Assert.True(mapped.HasVirtualMachineAdapter);
        Assert.Contains("Creation Kit", mapped.AuthoringGuidance);
    }

    [Fact]
    public void QuestTopologyUsesThePluginAuditEvidence()
    {
        var mod = CreateMod();
        var quest = mod.Quests.AddNew();
        var topic = mod.DialogTopics.AddNew();
        topic.Quest.SetTo(quest.FormKey);
        var info = new DialogResponses(mod);
        info.Responses.Add(new DialogResponse { Text = "Audited line" });
        topic.Responses.Add(info);
        var scene = mod.Scenes.AddNew();
        scene.Quest.SetTo(quest.FormKey);
        scene.Phases.Add(new ScenePhase { Name = "Opening" });
        var audit = SkyrimPluginDialogueAuditMapper.Map(mod);

        var topology = SkyrimQuestTopologyMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String,
            dialogueAudit: audit);

        var mappedInfo = topology.FindElement(info.FormKey.ToString());
        Assert.Equal("QuestLocal", mappedInfo?.Metadata["GraphInclusion"]);
        Assert.Equal("1", mappedInfo?.Metadata["ResponseLineCount"]);
        Assert.Equal("Resolved", mappedInfo?.Metadata["LocalizationStatus"]);
        var mappedScene = topology.FindElement(scene.FormKey.ToString());
        Assert.Equal("1", mappedScene?.Metadata["PhaseCount"]);
        Assert.Contains("Creation Kit",
            mappedScene?.Metadata["CreationKitGuidance"]);
    }

    private static SkyrimMod CreateMod() => new(
        ModKey.FromNameAndExtension("DialogueAudit.esp"),
        SkyrimRelease.SkyrimSE);

    private static TranslatedString MissingEnglish(string frenchText) => new(
        Language.English,
        new KeyValuePair<Language, string>(Language.French, frenchText));
}
