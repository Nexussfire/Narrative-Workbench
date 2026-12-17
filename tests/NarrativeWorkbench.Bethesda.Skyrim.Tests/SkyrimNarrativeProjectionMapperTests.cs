using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;
using System.Diagnostics.CodeAnalysis;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimNarrativeProjectionMapperTests
{
    [Fact]
    public void MapsBranchEntryInfoOrderingAndTopicLinksWithStableIdentifiers()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var branch = Element("branch", SkyrimTopologyElementKind.DialogueBranch);
        var firstTopic = Element(
            "topic-1",
            SkyrimTopologyElementKind.DialogueTopic);
        var secondTopic = Element(
            "topic-2",
            SkyrimTopologyElementKind.DialogueTopic,
            metadata: new Dictionary<string, string>
            {
                ["TopicText"] = "Tell me more.",
            });
        var firstInfo = Element(
            "info-1",
            SkyrimTopologyElementKind.DialogueInfo);
        var secondInfo = Element(
            "info-2",
            SkyrimTopologyElementKind.DialogueInfo);
        var topology = Topology(
            [quest, branch, firstTopic, secondTopic, firstInfo, secondInfo],
            [
                Link(branch, SkyrimTopologyRelationshipKind.LinksTo, firstTopic),
                Link(firstTopic, SkyrimTopologyRelationshipKind.Contains, firstInfo),
                Link(firstTopic, SkyrimTopologyRelationshipKind.Contains, secondInfo),
                Link(firstInfo, SkyrimTopologyRelationshipKind.LinksTo, secondInfo),
                Link(secondInfo, SkyrimTopologyRelationshipKind.LinksTo, secondTopic),
            ]);

        var first = SkyrimNarrativeProjectionMapper.Map(topology);
        var second = SkyrimNarrativeProjectionMapper.Map(topology);

        Assert.Equal(
            first.Nodes.Select(node => node.ProjectionIdentifier),
            second.Nodes.Select(node => node.ProjectionIdentifier));
        var entry = Assert.IsType<SkyrimNarrativeNode>(
            first.FindNode("dialogue-entry:topic-1"));
        Assert.Equal(SkyrimNarrativeNodeKind.DialogueEntry, entry.Kind);
        Assert.Contains(
            entry.SourceIdentities,
            identity => identity.Identifier == branch.SourceIdentifier);
        Assert.Contains(
            entry.SourceIdentities,
            identity => identity.Identifier == firstTopic.SourceIdentifier);
        Assert.Collection(
            first.Connections.Where(connection => connection.Kind
                == SkyrimNarrativeConnectionKind.EntryCandidate),
            connection =>
            {
                Assert.Equal("dialogue-entry:topic-1",
                    connection.SourceNodeIdentifier);
                Assert.Equal("npc-response:info-1",
                    connection.TargetNodeIdentifier);
                Assert.Equal(
                    0,
                    first.ConversationContext.ConnectionContexts[
                        connection.ProjectionIdentifier].Order);
            },
            connection =>
            {
                Assert.Equal("dialogue-entry:topic-1",
                    connection.SourceNodeIdentifier);
                Assert.Equal("npc-response:info-2",
                    connection.TargetNodeIdentifier);
                Assert.Equal(
                    1,
                    first.ConversationContext.ConnectionContexts[
                        connection.ProjectionIdentifier].Order);
            });
        Assert.DoesNotContain(first.Connections, connection =>
            connection.SourceNodeIdentifier == "npc-response:info-1"
            && connection.TargetNodeIdentifier == "npc-response:info-2");
        Assert.Contains(
            first.Nodes,
            node =>
                node.ProjectionIdentifier
                    == "player-choice:info-2:topic-2"
                && node.Kind == SkyrimNarrativeNodeKind.PlayerChoice
                && node.DisplayLabel == "Tell me more.");
        Assert.Contains(
            first.Connections,
            connection =>
                connection.SourceNodeIdentifier
                    == "player-choice:info-2:topic-2"
                && connection.TargetNodeIdentifier
                    == "dialogue-entry:topic-2"
                && connection.Kind
                    == SkyrimNarrativeConnectionKind.ReturnOrLink);

        var paths = SkyrimNarrativePathContextMapper.Map(first, topology);
        var entryPath = Assert.IsType<SkyrimNarrativeNodePathContext>(
            paths.Find("dialogue-entry:topic-1"));
        var firstResponsePath = Assert.IsType<SkyrimNarrativeNodePathContext>(
            paths.Find("npc-response:info-1"));
        var secondResponsePath = Assert.IsType<SkyrimNarrativeNodePathContext>(
            paths.Find("npc-response:info-2"));
        Assert.Contains("Branch: branch", entryPath.Hierarchy);
        Assert.Contains("Topic: topic-1", entryPath.Hierarchy);
        Assert.Equal("Starting topic", entryPath.LocalOrderLabel);
        Assert.Equal("Response 1 of 2", firstResponsePath.LocalOrderLabel);
        Assert.Equal("Response 2 of 2", secondResponsePath.LocalOrderLabel);
        Assert.True(firstResponsePath.IsLocalOrderSourceProven);
        Assert.EndsWith(".R1", firstResponsePath.PathLabel);
        Assert.EndsWith(".R2", secondResponsePath.PathLabel);
        Assert.Contains(
            first.ConversationContext.Regions,
            region => region.EvidenceKind
                == SkyrimNarrativeRegionEvidenceKind.Branch);
        Assert.Equal(
            SkyrimNarrativeTurnNodeRole.Response,
            first.ConversationContext.NodeContexts["npc-response:info-1"].Role);
        Assert.All(
            first.ConversationContext.ConnectionContexts.Values.Where(value =>
                value.RelationshipKind
                    == SkyrimNarrativeTurnRelationshipKind.EntryCandidate),
            value => Assert.Equal(
                SkyrimNarrativeEvidenceStatus.Proven,
                value.EvidenceStatus));
    }

    [Fact]
    public void PreservesDialogueEntryMetadataAndOrderedInfoResponseRows()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var branch = Element("branch", SkyrimTopologyElementKind.DialogueBranch);
        var topic = Element(
            "topic",
            SkyrimTopologyElementKind.DialogueTopic,
            metadata: new Dictionary<string, string>
            {
                ["TopicEditorId"] = "MQ203EsbernBlockingTopic",
                ["TopicCategory"] = "TopLevel",
                ["TopicSubtype"] = "Custom",
                ["TopicPriority"] = "50",
                ["TopicFlags"] = "DoOnce",
            });
        var info = Element(
            "info",
            SkyrimTopologyElementKind.DialogueInfo,
            metadata: new Dictionary<string, string>
            {
                ["ResponseLineCount"] = "2",
                ["ResponseLine0SourceOrder"] = "1",
                ["ResponseLine0ResponseNumber"] = "7",
                ["ResponseLine0Text"] = "Second line",
                ["ResponseLine0LocalizationState"] = "Resolved",
                ["ResponseLine1SourceOrder"] = "0",
                ["ResponseLine1ResponseNumber"] = "3",
                ["ResponseLine1Text"] = "First line",
                ["ResponseLine1LocalizationState"] = "Resolved",
            });
        var projection = SkyrimNarrativeProjectionMapper.Map(Topology(
            [quest, branch, topic, info],
            [
                Link(branch, SkyrimTopologyRelationshipKind.LinksTo, topic),
                Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
            ]));

        var entry = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("dialogue-entry:topic"));
        Assert.True(entry.EntryRoles.HasFlag(
            SkyrimDialogueEntryRole.BranchRoot));
        Assert.Equal("MQ203EsbernBlockingTopic",
            entry.Metadata["TopicEditorId"]);
        Assert.Equal("TopLevel", entry.Metadata["TopicCategory"]);
        Assert.Equal("Custom", entry.Metadata["TopicSubtype"]);
        Assert.Equal("50", entry.Metadata["TopicPriority"]);
        Assert.Equal("DoOnce", entry.Metadata["TopicFlags"]);

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal([0, 1], response.ResponseLines.Select(line =>
            line.SourceOrder));
        Assert.Equal(["First line", "Second line"],
            response.ResponseLines.Select(line => line.Text));
        Assert.Equal([3, 7], response.ResponseLines.Select(line =>
            line.ResponseNumber));
    }

    [Fact]
    public void DialogueViewTopologyCreatesDeterministicConversationRegion()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var view = Element("view", SkyrimTopologyElementKind.DialogueView);
        var branch = Element("branch", SkyrimTopologyElementKind.DialogueBranch);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var topology = Topology(
            [quest, view, branch, topic, info],
            [
                Link(quest, SkyrimTopologyRelationshipKind.Contains, view),
                Link(view, SkyrimTopologyRelationshipKind.Contains, branch),
                Link(branch, SkyrimTopologyRelationshipKind.LinksTo, topic),
                Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
            ]);

        var projection = SkyrimNarrativeProjectionMapper.Map(topology);

        var region = Assert.Single(
            projection.ConversationContext.Regions,
            value => value.EvidenceKind
                == SkyrimNarrativeRegionEvidenceKind.DialogueView);
        Assert.Contains("npc-response:info", region.MemberNodeIdentifiers);
        Assert.Equal(SkyrimNarrativeEvidenceStatus.Proven, region.EvidenceStatus);
        Assert.Contains(
            "region:branch:branch",
            region.AlternateRegionKeys);
    }

    [Fact]
    public void InfoPromptLabelsChoiceWhilePreservingLinkedTopicText()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var sourceTopic = Element(
            "source-topic",
            SkyrimTopologyElementKind.DialogueTopic);
        var targetTopic = Element(
            "target-topic",
            SkyrimTopologyElementKind.DialogueTopic,
            metadata: new Dictionary<string, string>
            {
                ["TopicText"] = "Topic-level fallback",
            });
        var info = Element(
            "info",
            SkyrimTopologyElementKind.DialogueInfo,
            metadata: new Dictionary<string, string>
            {
                ["InfoPrompt"] = "INFO-specific player prompt",
            });
        var topology = Topology(
            [quest, sourceTopic, targetTopic, info],
            [
                Link(sourceTopic, SkyrimTopologyRelationshipKind.Contains, info),
                Link(info, SkyrimTopologyRelationshipKind.LinksTo, targetTopic),
            ]);

        var projection = SkyrimNarrativeProjectionMapper.Map(topology);

        var choice = Assert.Single(projection.Nodes, node =>
            node.Kind == SkyrimNarrativeNodeKind.PlayerChoice);
        Assert.Equal("INFO-specific player prompt", choice.DisplayLabel);
        Assert.Equal("INFO-specific player prompt",
            choice.Metadata["InfoPrompt"]);
        Assert.Equal("Topic-level fallback",
            choice.Metadata["TargetTopicText"]);
        Assert.Equal("INFO Prompt", choice.Metadata["ChoiceLabelSource"]);
    }

    [Fact]
    public void ConditionPathNamesItsOwnerAndPreservesSourceConditionOrder()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var branch = Element("branch", SkyrimTopologyElementKind.DialogueBranch);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var firstCondition = Element(
            "info/condition/0",
            SkyrimTopologyElementKind.Condition);
        var secondCondition = Element(
            "info/condition/1",
            SkyrimTopologyElementKind.Condition);
        var topology = Topology(
            [quest, branch, topic, info, firstCondition, secondCondition],
            [
                Link(branch, SkyrimTopologyRelationshipKind.LinksTo, topic),
                Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                Link(info, SkyrimTopologyRelationshipKind.GatedBy, firstCondition),
                Link(info, SkyrimTopologyRelationshipKind.GatedBy, secondCondition),
            ]);
        var projection = SkyrimNarrativeProjectionMapper.Map(topology);

        var catalog = SkyrimNarrativePathContextMapper.Map(
            projection,
            topology);
        var response = Assert.IsType<SkyrimNarrativeNodePathContext>(
            catalog.Find("npc-response:info"));
        var gate = Assert.IsType<SkyrimNarrativeNodePathContext>(
            catalog.Find("condition-gate:info"));

        Assert.Equal(response.PathLabel, gate.AppliesToPathLabel);
        Assert.Equal("2 conditions in source order", gate.LocalOrderLabel);
        Assert.Contains("owned by", gate.OrderingEvidence);
        Assert.Contains(projection.Connections, connection =>
            connection.SourceNodeIdentifier == "condition-gate:info"
            && connection.Kind == SkyrimNarrativeConnectionKind.Gate);
    }

    [Fact]
    public void AmbiguousInfoSiblingsDoNotReceiveInventedOrdinals()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var firstInfo = Element(
            "info-1",
            SkyrimTopologyElementKind.DialogueInfo);
        var secondInfo = Element(
            "info-2",
            SkyrimTopologyElementKind.DialogueInfo);
        var topology = Topology(
            [quest, topic, firstInfo, secondInfo],
            [
                Link(topic, SkyrimTopologyRelationshipKind.Contains, firstInfo),
                Link(topic, SkyrimTopologyRelationshipKind.Contains, secondInfo),
            ]);
        var projection = SkyrimNarrativeProjectionMapper.Map(topology);

        var first = SkyrimNarrativePathContextMapper.Map(projection, topology)
            .Find("npc-response:info-1");

        Assert.NotNull(first);
        Assert.False(first.IsLocalOrderSourceProven);
        Assert.Equal("Response order is not proven", first.LocalOrderLabel);
        Assert.DoesNotContain(".R", first.PathLabel);
        Assert.Contains("No ordinal", first.OrderingEvidence);
    }

    [Fact]
    public void PathLabelsAreStableAcrossRepeatedMapping()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var branch = Element("branch", SkyrimTopologyElementKind.DialogueBranch);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var topology = Topology(
            [quest, branch, topic, info],
            [
                Link(branch, SkyrimTopologyRelationshipKind.LinksTo, topic),
                Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
            ]);
        var projection = SkyrimNarrativeProjectionMapper.Map(topology);

        var first = SkyrimNarrativePathContextMapper.Map(projection, topology);
        var second = SkyrimNarrativePathContextMapper.Map(projection, topology);

        Assert.Equal(
            first.Nodes.Select(context =>
                (context.NodeIdentifier, context.PathLabel)),
            second.Nodes.Select(context =>
                (context.NodeIdentifier, context.PathLabel)));
    }

    [Fact]
    public void MissingContinuationRemainsUnknownAndDoesNotCreateTerminal()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info],
                [Link(topic, SkyrimTopologyRelationshipKind.Contains, info)]));

        Assert.DoesNotContain(
            projection.Nodes,
            node => node.Kind == SkyrimNarrativeNodeKind.Terminal);
        Assert.Equal(
            "Unknown",
            projection.FindNode("npc-response:info")?.Metadata
                .GetValueOrDefault("ContinuationStatus"));
        Assert.Contains(
            projection.Diagnostics,
            diagnostic =>
                diagnostic.NodeIdentifier == "npc-response:info"
                && diagnostic.Message.Contains(
                    "remains unknown",
                    StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DetectsExplicitGoodbyeTerminal()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element(
            "info",
            SkyrimTopologyElementKind.DialogueInfo,
            metadata: new Dictionary<string, string>
            {
                ["Goodbye"] = bool.TrueString,
                ["ResponseText"] = "Until next time.",
            });
        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info],
                [Link(topic, SkyrimTopologyRelationshipKind.Contains, info)]));

        Assert.Equal(
            "Until next time.",
            projection.FindNode("npc-response:info")?.DisplayLabel);
        var terminal = Assert.Single(
            projection.Nodes,
            node => node.Kind == SkyrimNarrativeNodeKind.Terminal);
        Assert.Equal("Goodbye", terminal.DisplayLabel);
    }

    [Fact]
    public void PreservesExplicitSpeakerAndUsesSingleActorConditionFallback()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var explicitInfo = Element(
            "info-explicit",
            SkyrimTopologyElementKind.DialogueInfo,
            metadata: new Dictionary<string, string>
            {
                ["SpeakerDisplay"] = "Lydia",
            });
        var inferredInfo = Element(
            "info-inferred",
            SkyrimTopologyElementKind.DialogueInfo);
        var condition = Element(
            "condition",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "npc-a",
                ["Parameter1Display"] = "Aela",
            });
        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, explicitInfo, inferredInfo, condition],
                [
                    Link(
                        topic,
                        SkyrimTopologyRelationshipKind.Contains,
                        explicitInfo),
                    Link(
                        topic,
                        SkyrimTopologyRelationshipKind.Contains,
                        inferredInfo),
                    Link(
                        inferredInfo,
                        SkyrimTopologyRelationshipKind.GatedBy,
                        condition),
                ]));

        Assert.Equal(
            "Lydia",
            projection.FindNode("npc-response:info-explicit")
                ?.SpeakerDisplayName);
        Assert.Equal(
            "Aela",
            projection.FindNode("npc-response:info-inferred")
                ?.SpeakerDisplayName);
    }

    [Fact]
    public void DoesNotGuessSpeakerFromMultipleActorConditions()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var first = Element(
            "condition-1",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "npc-a",
                ["Parameter1Display"] = "Aela",
            });
        var second = Element(
            "condition-2",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "npc-b",
                ["Parameter1Display"] = "Lydia",
            });
        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info, first, second],
                [
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, first),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, second),
                ]));

        Assert.Null(
            projection.FindNode("npc-response:info")?.SpeakerDisplayName);
    }

    [Fact]
    public void UsesNpcConnectionsAsContextualSpeakerEvidence()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var association = new SkyrimNpcQuestAssociation(
            "npc-a",
            "Aela",
            "NPC_ / Aela / npc-a",
            [new SkyrimNpcQuestReference(
                "quest",
                "TestQuest",
                "Test quest",
                ["Dialogue speaker"])]);

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info],
                [Link(topic, SkyrimTopologyRelationshipKind.Contains, info)]),
            [association]);

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal("Aela", response.SpeakerDisplayName);
        Assert.Equal(
            SkyrimSpeakerResolutionStatus.Resolved,
            response.SpeakerResolution?.Status);
        Assert.Contains(
            response.SpeakerResolution!.Candidates,
            candidate => candidate.Evidence.Contains(
                "NPC Connections",
                StringComparison.Ordinal));
    }

    [Fact]
    public void IncompleteNpcContextLeavesSpeakerResolutionPending()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info],
                [Link(topic, SkyrimTopologyRelationshipKind.Contains, info)]),
            npcConnectionsComplete: false);

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal(
            SkyrimSpeakerResolutionStatus.Pending,
            response.SpeakerResolution?.Status);
        Assert.Contains(
            "awaiting",
            response.SpeakerResolution?.Diagnostic ?? string.Empty,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReportsAmbiguousNpcConnectionSpeakerCandidates()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var associations = new[]
        {
            new SkyrimNpcQuestAssociation(
                "npc-a", "Aela", "NPC_ / Aela / npc-a",
                [new SkyrimNpcQuestReference(
                    "quest", "TestQuest", "Test quest", ["Dialogue speaker"])]),
            new SkyrimNpcQuestAssociation(
                "npc-b", "Lydia", "NPC_ / Lydia / npc-b",
                [new SkyrimNpcQuestReference(
                    "quest", "TestQuest", "Test quest", ["Dialogue speaker"])]),
        };

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info],
                [Link(topic, SkyrimTopologyRelationshipKind.Contains, info)]),
            associations);

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Null(response.SpeakerDisplayName);
        Assert.Equal(
            SkyrimSpeakerResolutionStatus.Ambiguous,
            response.SpeakerResolution?.Status);
        Assert.Equal(2, response.SpeakerResolution?.Candidates.Count);
    }

    [Fact]
    public void UsesNwrefWhenNpcConnectionDisplayIsUnresolved()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var association = new SkyrimNpcQuestAssociation(
            "npc-a",
            "[Unresolved npc-a]",
            "npc-a",
            [new SkyrimNpcQuestReference(
                "quest", "TestQuest", "Test quest", ["Dialogue speaker"])]);
        var identity = new NwrefIdentityRecord(
            "npc-a",
            "Actors.esp",
            "NPC_",
            "AelaTheHuntress",
            "Aela",
            NwrefLocalizationState.Resolved,
            false);
        var resolver = new TestIdentityResolver(identity);

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info],
                [Link(topic, SkyrimTopologyRelationshipKind.Contains, info)]),
            [association],
            resolver);

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal("Aela", response.SpeakerDisplayName);
        Assert.Contains(
            response.SpeakerResolution!.Candidates,
            candidate => candidate.Evidence.Contains(
                "NWREF reference context",
                StringComparison.Ordinal));
    }

    [Fact]
    public void DirectInfoSpeakerTakesPrecedenceOverNpcConnectionCandidates()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element(
            "info",
            SkyrimTopologyElementKind.DialogueInfo,
            metadata: new Dictionary<string, string>
            {
                ["SpeakerIdentity"] = "placed-hadvar",
                ["SpeakerDisplay"] = "[Unresolved placed-hadvar]",
            });
        var baseIdentity = Identity(
            "base-hadvar",
            "Hadvar",
            "NPC_");
        var placedIdentity = new ResolvedReferenceIdentity(
            Identity("placed-hadvar", "HadvarREF", "ACHR"),
            baseIdentity);
        var resolver = new MappingIdentityResolver(
            ("placed-hadvar", placedIdentity),
            ("base-hadvar", new ResolvedReferenceIdentity(
                baseIdentity)));
        var associations = new[]
        {
            new SkyrimNpcQuestAssociation(
                "npc-a", "Aela", "NPC_ / Aela / npc-a",
                [new SkyrimNpcQuestReference(
                    "quest", "TestQuest", "Test quest", ["Dialogue speaker"])]),
            new SkyrimNpcQuestAssociation(
                "npc-b", "Lydia", "NPC_ / Lydia / npc-b",
                [new SkyrimNpcQuestReference(
                    "quest", "TestQuest", "Test quest", ["Dialogue speaker"])]),
        };

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info],
                [Link(topic, SkyrimTopologyRelationshipKind.Contains, info)]),
            associations,
            resolver);

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal("Hadvar", response.SpeakerDisplayName);
        Assert.Equal(
            SkyrimSpeakerResolutionStatus.Resolved,
            response.SpeakerResolution?.Status);
        Assert.Equal(
            "base-hadvar",
            response.SpeakerResolution?.ResolvedCandidate?.CanonicalIdentity);
        Assert.DoesNotContain(
            response.SpeakerResolution!.Candidates,
            candidate => candidate.SourceIdentity == "npc-a");
        Assert.DoesNotContain(
            response.SpeakerResolution.Candidates,
            candidate => candidate.SourceIdentity == "npc-b");
    }

    [Fact]
    public void PlacedAndBaseSpeakerEvidenceCollapseToOneCanonicalActor()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element(
            "info",
            SkyrimTopologyElementKind.DialogueInfo,
            metadata: new Dictionary<string, string>
            {
                ["SpeakerIdentity"] = "placed-hadvar",
                ["SpeakerDisplay"] = "Hadvar",
            });
        var condition = Element(
            "condition",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "base-hadvar",
                ["Parameter1Display"] = "Hadvar",
                ["ComparisonOperatorSymbol"] = "==",
                ["ComparisonValueRaw"] = "1",
                ["RunOnType"] = "Subject",
            });
        var baseIdentity = Identity("base-hadvar", "Hadvar", "NPC_");
        var resolver = new MappingIdentityResolver(
            ("placed-hadvar", new ResolvedReferenceIdentity(
                Identity("placed-hadvar", "HadvarREF", "ACHR"),
                baseIdentity)),
            ("base-hadvar", new ResolvedReferenceIdentity(
                baseIdentity)));

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info, condition],
                [
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, condition),
                ]),
            referenceResolver: resolver);

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        var candidate = Assert.Single(response.SpeakerResolution!.Candidates);
        Assert.Equal(SkyrimSpeakerResolutionStatus.Resolved,
            response.SpeakerResolution.Status);
        Assert.Equal("base-hadvar", candidate.CanonicalIdentity);
        Assert.Contains("Explicit INFO speaker", candidate.Evidence);
        Assert.Contains("GetIsID speaker condition", candidate.Evidence);
        Assert.Contains("Source identities:", candidate.Evidence);
    }

    [Fact]
    public void DeterministicAliasReferenceResolvesThroughPlacedActorBase()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var alias = Element(
            "alias",
            SkyrimTopologyElementKind.Alias,
            metadata: new Dictionary<string, string>
            {
                ["AliasId"] = "2",
                ["AliasName"] = "Hadvar",
                ["ForcedReferenceIdentity"] = "placed-hadvar",
                ["ForcedReferenceDisplay"] = "[Unresolved placed-hadvar]",
            });
        var condition = Element(
            "condition",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsAliasRef",
                ["Parameter1Raw"] = "2",
                ["Parameter1Display"] = "2",
                ["ComparisonOperatorSymbol"] = "==",
                ["ComparisonValueRaw"] = "1",
                ["IsOrCondition"] = "False",
                ["RunOnType"] = "Subject",
            });
        var baseIdentity = Identity("base-hadvar", "Hadvar", "NPC_");
        var resolver = new MappingIdentityResolver(
            ("placed-hadvar", new ResolvedReferenceIdentity(
                Identity("placed-hadvar", "HadvarREF", "ACHR"),
                baseIdentity)),
            ("base-hadvar", new ResolvedReferenceIdentity(
                baseIdentity)));

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info, alias, condition],
                [
                    Link(quest, SkyrimTopologyRelationshipKind.Owns, alias),
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, condition),
                    Link(info, SkyrimTopologyRelationshipKind.UsesAlias, alias),
                ]),
            referenceResolver: resolver);

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        var candidate = Assert.Single(response.SpeakerResolution!.Candidates);
        Assert.Equal(SkyrimSpeakerResolutionStatus.Resolved,
            response.SpeakerResolution.Status);
        Assert.Equal("Hadvar", response.SpeakerDisplayName);
        Assert.Equal("base-hadvar", candidate.CanonicalIdentity);
        Assert.Contains("Quest alias speaker condition", candidate.Evidence);
        Assert.Contains("NWREF reference context", candidate.Evidence);
    }

    [Fact]
    public void NegativeAliasConditionDoesNotCreatePositiveSpeakerEvidence()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var alias = Element(
            "alias",
            SkyrimTopologyElementKind.Alias,
            metadata: new Dictionary<string, string>
            {
                ["AliasId"] = "2",
                ["AliasName"] = "Hadvar",
                ["FixedReferenceIdentity"] = "base-hadvar",
                ["FixedReferenceDisplay"] = "Hadvar",
            });
        var condition = Element(
            "condition",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsAliasRef",
                ["Parameter1Raw"] = "2",
                ["Parameter1Display"] = "2",
                ["ComparisonOperatorSymbol"] = "!=",
                ["ComparisonValueRaw"] = "1",
                ["IsOrCondition"] = "False",
                ["RunOnType"] = "Subject",
            });

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info, alias, condition],
                [
                    Link(quest, SkyrimTopologyRelationshipKind.Owns, alias),
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, condition),
                    Link(info, SkyrimTopologyRelationshipKind.UsesAlias, alias),
                ]));

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal(SkyrimSpeakerResolutionStatus.Unresolved,
            response.SpeakerResolution?.Status);
        Assert.Null(response.SpeakerDisplayName);
    }

    [Fact]
    public void RuntimeFilledAliasDoesNotResolveFromBroadNpcContext()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var alias = Element(
            "alias",
            SkyrimTopologyElementKind.Alias,
            metadata: new Dictionary<string, string>
            {
                ["AliasId"] = "2",
                ["AliasName"] = "Speaker",
            });
        var condition = Element(
            "condition",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsAliasRef",
                ["Parameter1Raw"] = "2",
                ["Parameter1Display"] = "2",
                ["ComparisonOperatorSymbol"] = "==",
                ["ComparisonValueRaw"] = "1",
                ["IsOrCondition"] = "False",
                ["RunOnType"] = "Subject",
            });
        var association = new SkyrimNpcQuestAssociation(
            "npc-a",
            "Aela",
            "NPC_ / Aela / npc-a",
            [new SkyrimNpcQuestReference(
                "quest", "TestQuest", "Test quest", ["Dialogue speaker"])]);

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info, alias, condition],
                [
                    Link(quest, SkyrimTopologyRelationshipKind.Owns, alias),
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, condition),
                    Link(info, SkyrimTopologyRelationshipKind.UsesAlias, alias),
                ]),
            [association]);

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal(SkyrimSpeakerResolutionStatus.Unresolved,
            response.SpeakerResolution?.Status);
        Assert.Null(response.SpeakerDisplayName);
        Assert.Contains(
            "no proven actor/reference fill",
            response.SpeakerResolution?.Diagnostic ?? string.Empty,
            StringComparison.Ordinal);
    }

    [Fact]
    public void DistinctCanonicalDirectActorsRemainAmbiguous()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element(
            "info",
            SkyrimTopologyElementKind.DialogueInfo,
            metadata: new Dictionary<string, string>
            {
                ["SpeakerIdentity"] = "actor-a",
                ["SpeakerDisplay"] = "Aela",
            });
        var condition = Element(
            "condition",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "actor-b",
                ["Parameter1Display"] = "Lydia",
                ["ComparisonOperatorSymbol"] = "==",
                ["ComparisonValueRaw"] = "1",
                ["RunOnType"] = "Subject",
            });

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info, condition],
                [
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, condition),
                ]));

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal(SkyrimSpeakerResolutionStatus.Ambiguous,
            response.SpeakerResolution?.Status);
        Assert.Equal(2, response.SpeakerResolution?.Candidates.Count);
    }

    [Fact]
    public void OneResolvedDirectActorWithUnresolvedWeakerEvidenceRemainsResolved()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element(
            "info",
            SkyrimTopologyElementKind.DialogueInfo,
            metadata: new Dictionary<string, string>
            {
                ["SpeakerIdentity"] = "actor-a",
                ["SpeakerDisplay"] = "Aela",
            });
        var condition = Element(
            "condition",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "missing-actor",
                ["Parameter1Display"] = "[Unresolved missing-actor]",
                ["ComparisonOperatorSymbol"] = "==",
                ["ComparisonValueRaw"] = "1",
                ["RunOnType"] = "Subject",
            });

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info, condition],
                [
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, condition),
                ]));

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal(SkyrimSpeakerResolutionStatus.Resolved,
            response.SpeakerResolution?.Status);
        Assert.Equal("Aela", response.SpeakerDisplayName);
        Assert.Equal(
            "actor-a",
            response.SpeakerResolution!.ResolvedCandidate?.CanonicalIdentity);
        var candidate = Assert.Single(response.SpeakerResolution.Candidates);
        Assert.Contains("missing-actor", candidate.Evidence);
    }

    [Fact]
    public void NegativeOrNonSpeakerGetIsIdConditionsDoNotCreateSpeakerCandidates()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo);
        var negative = Element(
            "negative",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "actor-a",
                ["Parameter1Display"] = "Aela",
                ["ComparisonOperatorSymbol"] = "!=",
                ["ComparisonValueRaw"] = "1",
                ["RunOnType"] = "Subject",
            });
        var target = Element(
            "target",
            SkyrimTopologyElementKind.Condition,
            metadata: new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "actor-b",
                ["Parameter1Display"] = "Lydia",
                ["ComparisonOperatorSymbol"] = "==",
                ["ComparisonValueRaw"] = "1",
                ["RunOnType"] = "Target",
            });

        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, info, negative, target],
                [
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, negative),
                    Link(info, SkyrimTopologyRelationshipKind.GatedBy, target),
                ]));

        var response = Assert.IsType<SkyrimNarrativeNode>(
            projection.FindNode("npc-response:info"));
        Assert.Equal(SkyrimSpeakerResolutionStatus.Unresolved,
            response.SpeakerResolution?.Status);
        Assert.Null(response.SpeakerDisplayName);
    }

    [Fact]
    public void SummarizesMultipleTopicContinuationsOnceAsInformation()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var firstInfo = Element(
            "info-1",
            SkyrimTopologyElementKind.DialogueInfo);
        var secondInfo = Element(
            "info-2",
            SkyrimTopologyElementKind.DialogueInfo);
        var firstTarget = Element(
            "target-1",
            SkyrimTopologyElementKind.DialogueTopic);
        var secondTarget = Element(
            "target-2",
            SkyrimTopologyElementKind.DialogueTopic);
        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, firstInfo, secondInfo, firstTarget, secondTarget],
                [
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, firstInfo),
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, secondInfo),
                    Link(firstInfo, SkyrimTopologyRelationshipKind.LinksTo, firstTarget),
                    Link(firstInfo, SkyrimTopologyRelationshipKind.LinksTo, secondTarget),
                    Link(secondInfo, SkyrimTopologyRelationshipKind.LinksTo, firstTarget),
                    Link(secondInfo, SkyrimTopologyRelationshipKind.LinksTo, secondTarget),
                ]));

        var diagnostic = Assert.Single(
            projection.Diagnostics,
            item => item.Message.Contains(
                "multiple explicit topic continuations",
                StringComparison.Ordinal));
        Assert.Equal(
            QuestReadDiagnosticSeverity.Information,
            diagnostic.Severity);
        Assert.Null(diagnostic.NodeIdentifier);
        Assert.Contains("2 INFO record(s)", diagnostic.Message);
    }

    [Fact]
    public void ExplicitInfoLinksCreateOneUnprovenOrderedDialogueMenu()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var info = Element("info", SkyrimTopologyElementKind.DialogueInfo,
            metadata: new Dictionary<string, string>
            {
                ["BehaviorFlags"] = "SayOnce",
            });
        var firstTarget = Element("first", SkyrimTopologyElementKind.DialogueTopic,
            metadata: new Dictionary<string, string> { ["TopicText"] = "First option" });
        var secondTarget = Element("second", SkyrimTopologyElementKind.DialogueTopic,
            metadata: new Dictionary<string, string> { ["TopicText"] = "Second option" });

        var projection = SkyrimNarrativeProjectionMapper.Map(Topology(
            [quest, topic, info, firstTarget, secondTarget],
            [
                Link(topic, SkyrimTopologyRelationshipKind.Contains, info),
                Link(info, SkyrimTopologyRelationshipKind.LinksTo, firstTarget),
                Link(info, SkyrimTopologyRelationshipKind.LinksTo, secondTarget),
            ]));

        var menu = Assert.Single(projection.DialogueMenus);
        Assert.Equal("dialogue-menu:info", menu.ProjectionIdentifier);
        Assert.Equal(SkyrimDialogueMenuOrderStatus.Unproven, menu.OrderStatus);
        Assert.Equal(["First option", "Second option"],
            menu.Choices.Select(choice => choice.DisplayLabel));
        Assert.All(menu.Choices, choice => Assert.Contains(
            "SayOnce", choice.BehaviorFlags));
        Assert.Single(projection.Nodes,
            node => node.Kind == SkyrimNarrativeNodeKind.DialogueMenu);
        Assert.DoesNotContain(projection.Connections, connection =>
            connection.SourceNodeIdentifier == "npc-response:info"
            && projection.FindNode(connection.TargetNodeIdentifier)?.Kind
                == SkyrimNarrativeNodeKind.PlayerChoice);
    }

    [Fact]
    public void PreservesUnresolvedSourcesAndReportsAmbiguousRoots()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var topic = Element("topic", SkyrimTopologyElementKind.DialogueTopic);
        var firstInfo = Element(
            "info-1",
            SkyrimTopologyElementKind.DialogueInfo);
        var secondInfo = Element(
            "info-2",
            SkyrimTopologyElementKind.DialogueInfo);
        var externalTopic = Element(
            "master-topic",
            SkyrimTopologyElementKind.DialogueTopic,
            SkyrimTopologySourceScope.ExternalReferenceUnresolved);
        var projection = SkyrimNarrativeProjectionMapper.Map(
            Topology(
                [quest, topic, firstInfo, secondInfo, externalTopic],
                [
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, firstInfo),
                    Link(topic, SkyrimTopologyRelationshipKind.Contains, secondInfo),
                    Link(firstInfo, SkyrimTopologyRelationshipKind.LinksTo, externalTopic),
                ]));

        var unresolved = Assert.Single(
            projection.Nodes,
            node => node.Kind == SkyrimNarrativeNodeKind.Unresolved);
        Assert.Contains(
            unresolved.SourceIdentities,
            identity => identity.Identifier == externalTopic.SourceIdentifier);
        Assert.Equal(
            SkyrimNarrativeSourceState.Unresolved,
            unresolved.SourceState);
        Assert.Contains(
            projection.Diagnostics,
            diagnostic => diagnostic.Message.Contains(
                "incomplete or ambiguous sibling INFO ordering",
                StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            projection.Diagnostics,
            diagnostic => diagnostic.Message.Contains(
                "not resolved",
                StringComparison.Ordinal));
    }

    private static SkyrimQuestTopology Topology(
        IEnumerable<SkyrimTopologyElement> elements,
        IEnumerable<SkyrimTopologyRelationship> relationships)
    {
        return new SkyrimQuestTopology(
            "quest",
            elements,
            relationships,
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                ["Master-only records are unavailable."]),
            []);
    }

    private static SkyrimTopologyElement Element(
        string id,
        SkyrimTopologyElementKind kind,
        SkyrimTopologySourceScope scope =
            SkyrimTopologySourceScope.PresentInSelectedPlugin,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        return new SkyrimTopologyElement(
            new SkyrimTopologySourceIdentity(
                id,
                scope == SkyrimTopologySourceScope.PresentInSelectedPlugin
                    ? "Example.esp"
                    : "Master.esm",
                scope),
            kind,
            id,
            metadata);
    }

    private static SkyrimTopologyRelationship Link(
        SkyrimTopologyElement source,
        SkyrimTopologyRelationshipKind kind,
        SkyrimTopologyElement target)
    {
        return new SkyrimTopologyRelationship(
            source.SourceIdentifier,
            kind,
            target.SourceIdentifier);
    }

    private static NwrefIdentityRecord Identity(
        string sourceIdentity,
        string displayName,
        string recordType)
    {
        return new NwrefIdentityRecord(
            sourceIdentity,
            "Actors.esp",
            recordType,
            displayName,
            displayName,
            NwrefLocalizationState.Resolved,
            false);
    }

    private sealed class MappingIdentityResolver : IIdentityResolver
    {
        private readonly IReadOnlyDictionary<string, ResolvedReferenceIdentity>
            _identities;

        public MappingIdentityResolver(
            params (string SourceIdentity, ResolvedReferenceIdentity Resolved)[]
                values)
        {
            _identities = values.ToDictionary(
                value => value.SourceIdentity,
                value => value.Resolved,
                StringComparer.OrdinalIgnoreCase);
        }

        public bool HasPlugin(string sourcePluginName) => true;

        public bool TryResolve(
            string sourceIdentity,
            [NotNullWhen(true)] out ResolvedReferenceIdentity? resolved)
        {
            return _identities.TryGetValue(sourceIdentity, out resolved);
        }

        public string ResolveDisplayLabel(string sourceIdentity) =>
            TryResolve(sourceIdentity, out var resolved)
                ? resolved!.HumanReadableLabel
                : $"[Unresolved {sourceIdentity}]";
    }

    private sealed class TestIdentityResolver(NwrefIdentityRecord identity)
        : IIdentityResolver
    {
        public bool HasPlugin(string sourcePluginName) => true;

        public bool TryResolve(
            string sourceIdentity,
            [NotNullWhen(true)] out ResolvedReferenceIdentity? resolved)
        {
            if (string.Equals(
                    sourceIdentity,
                    identity.SourceIdentity,
                    StringComparison.OrdinalIgnoreCase))
            {
                resolved = new ResolvedReferenceIdentity(identity);
                return true;
            }

            resolved = null;
            return false;
        }

        public string ResolveDisplayLabel(string sourceIdentity) =>
            TryResolve(sourceIdentity, out var resolved)
                ? resolved!.HumanReadableLabel
                : $"[Unresolved {sourceIdentity}]";
    }
}
