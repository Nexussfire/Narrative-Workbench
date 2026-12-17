using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimQuestTopologyTests
{
    [Fact]
    public void ConstructionIsImmutableAndIndexesRelationships()
    {
        var quest = Element("quest", SkyrimTopologyElementKind.Quest);
        var stage = Element("stage", SkyrimTopologyElementKind.Stage);
        var elements = new List<SkyrimTopologyElement> { quest, stage };
        var relationship = new SkyrimTopologyRelationship(
            quest.SourceIdentifier,
            SkyrimTopologyRelationshipKind.Owns,
            stage.SourceIdentifier);
        var relationships = new List<SkyrimTopologyRelationship> { relationship };
        var topology = new SkyrimQuestTopology(
            quest.SourceIdentifier,
            elements,
            relationships,
            new SkyrimQuestTopologyCompleteness(
                false,
                "Selected plugin only",
                ["Master records are not traversed."]),
            []);

        elements.Clear();
        relationships.Clear();

        Assert.Equal(2, topology.Elements.Count);
        Assert.Same(relationship, Assert.Single(topology.GetOutgoing("quest")));
        Assert.Same(relationship, Assert.Single(topology.GetIncoming("stage")));
        Assert.Empty(topology.GetIncoming("quest"));
        Assert.Empty(topology.GetOutgoing("stage"));
    }

    private static SkyrimTopologyElement Element(
        string id,
        SkyrimTopologyElementKind kind)
    {
        return new SkyrimTopologyElement(
            new SkyrimTopologySourceIdentity(
                id,
                "Example.esp",
                SkyrimTopologySourceScope.PresentInSelectedPlugin),
            kind,
            id);
    }
}
