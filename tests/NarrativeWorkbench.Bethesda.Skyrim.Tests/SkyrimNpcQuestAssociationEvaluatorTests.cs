using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Core;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimNpcQuestAssociationEvaluatorTests
{
    [Fact]
    public void AggregatesResolvedSpeakersAndFixedActorAliasesByNpc()
    {
        var firstQuest = new Quest("quest-1", "FirstQuest", null, []);
        var secondQuest = new Quest("quest-2", "SecondQuest", null, []);
        var firstTopology = Topology(
            firstQuest,
            Element(
                "info",
                SkyrimTopologyElementKind.DialogueInfo,
                new Dictionary<string, string>
            {
                ["SpeakerIdentity"] = "000123:Actors.esp",
                ["SpeakerDisplay"] = "Aela",
                ["SpeakerTechnical"] =
                    "NPC_ / AelaTheHuntress / 000123:Actors.esp",
            }));
        var secondTopology = Topology(
            secondQuest,
            Element(
                "alias",
                SkyrimTopologyElementKind.Alias,
                new Dictionary<string, string>
            {
                ["FixedReferenceIdentity"] = "000123:Actors.esp",
                ["FixedReferenceDisplay"] = "Aela",
                ["FixedReferenceTechnical"] =
                    "NPC_ / AelaTheHuntress / 000123:Actors.esp",
            }));

        var associations = SkyrimNpcQuestAssociationEvaluator.Evaluate(
            [firstQuest, secondQuest],
            new Dictionary<string, SkyrimQuestTopology>
            {
                [firstQuest.SourceIdentifier] = firstTopology,
                [secondQuest.SourceIdentifier] = secondTopology,
            });

        var association = Assert.Single(associations);
        Assert.Equal("Aela", association.DisplayName);
        Assert.Equal(
            ["FirstQuest", "SecondQuest"],
            association.Quests.Select(quest => quest.DisplayLabel));
        Assert.Contains(
            association.Quests.SelectMany(quest => quest.Evidence),
            evidence => evidence == "Dialogue speaker");
        Assert.Contains(
            association.Quests.SelectMany(quest => quest.Evidence),
            evidence => evidence == "Fixed actor alias");
    }

    [Fact]
    public void IncludesResolvedAndExplicitlyUnresolvedGetIsIdActors()
    {
        var quest = new Quest("quest", "ConditionQuest", null, []);
        var topology = Topology(
            quest,
            Element(
                "resolved",
                SkyrimTopologyElementKind.Condition,
                new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "000014:Skyrim.esm",
                ["Parameter1Display"] = "Player",
                ["Parameter1Technical"] =
                    "ACHR / PlayerRef / 000014:Skyrim.esm",
            }),
            Element(
                "unresolved",
                SkyrimTopologyElementKind.Condition,
                new Dictionary<string, string>
            {
                ["Function"] = "GetIsID",
                ["Parameter1Identity"] = "000999:Missing.esm",
                ["Parameter1Display"] = "[Unresolved 000999:Missing.esm]",
            }));

        var associations = SkyrimNpcQuestAssociationEvaluator.Evaluate(
            [quest],
            new Dictionary<string, SkyrimQuestTopology>
            {
                [quest.SourceIdentifier] = topology,
            });

        var association = Assert.Single(
            associations,
            value => value.DisplayName == "Player");
        Assert.Equal("Player", association.DisplayName);
        Assert.True(association.IsIdentityResolved);
        var unresolved = Assert.Single(
            associations,
            value => value.SourceIdentity == "000999:Missing.esm");
        Assert.Equal(
            "[Unresolved 000999:Missing.esm]",
            unresolved.DisplayName);
        Assert.False(unresolved.IsIdentityResolved);
    }

    [Fact]
    public void UsesSelectedPluginIdentityAndIncludesForcedReferenceAlias()
    {
        var quest = new Quest("quest", "AliasQuest", null, []);
        var identity = new NwrefIdentityRecord(
            "000123:Actors.esp",
            "Actors.esp",
            "Npc",
            "LocalActor",
            "Local Actor",
            NwrefLocalizationState.Resolved,
            false);
        var topology = Topology(
            quest,
            Element(
                "alias",
                SkyrimTopologyElementKind.Alias,
                new Dictionary<string, string>
                {
                    ["ForcedReferenceIdentity"] = identity.SourceIdentity,
                    ["ForcedReferenceDisplay"] =
                        $"[Unresolved {identity.SourceIdentity}]",
                }));

        var association = Assert.Single(
            SkyrimNpcQuestAssociationEvaluator.Evaluate(
                [quest],
                new Dictionary<string, SkyrimQuestTopology>
                {
                    [quest.SourceIdentifier] = topology,
                },
                [identity]));

        Assert.Equal("Local Actor", association.DisplayName);
        Assert.Contains("LocalActor", association.TechnicalLabel);
        Assert.True(association.IsIdentityResolved);
        Assert.Contains(
            "Forced reference alias",
            association.Quests.Single().Evidence);
    }

    [Fact]
    public void ExcludesAliasesProvenToReferenceNonActors()
    {
        var quest = new Quest("quest", "AliasQuest", null, []);
        var topology = Topology(
            quest,
            Element(
                "marker-alias",
                SkyrimTopologyElementKind.Alias,
                new Dictionary<string, string>
                {
                    ["FixedReferenceIdentity"] = "000100:Actors.esp",
                    ["FixedReferenceDisplay"] =
                        "[Unresolved 000100:Actors.esp]",
                    ["FixedReferenceRecordType"] = "PlacedObject",
                }),
            Element(
                "unknown-alias",
                SkyrimTopologyElementKind.Alias,
                new Dictionary<string, string>
                {
                    ["FixedReferenceIdentity"] = "000200:Missing.esm",
                    ["FixedReferenceDisplay"] =
                        "[Unresolved 000200:Missing.esm]",
                }));

        var association = Assert.Single(
            SkyrimNpcQuestAssociationEvaluator.Evaluate(
                [quest],
                new Dictionary<string, SkyrimQuestTopology>
                {
                    [quest.SourceIdentifier] = topology,
                }));

        Assert.Equal("000200:Missing.esm", association.SourceIdentity);
        Assert.False(association.IsIdentityResolved);
    }

    private static SkyrimQuestTopology Topology(
        Quest quest,
        params SkyrimTopologyElement[] children)
    {
        var root = Element(
            quest.SourceIdentifier,
            SkyrimTopologyElementKind.Quest);
        return new SkyrimQuestTopology(
            quest.SourceIdentifier,
            [root, .. children],
            [],
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin",
                ["Master records are not traversed."]),
            []);
    }

    private static SkyrimTopologyElement Element(
        string identity,
        SkyrimTopologyElementKind kind,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        return new SkyrimTopologyElement(
            new SkyrimTopologySourceIdentity(
                identity,
                "Actors.esp",
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            kind,
            identity,
            metadata);
    }
}
