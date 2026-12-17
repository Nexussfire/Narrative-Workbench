using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.GraphLayout;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class NarrativeGraphClusterPresentationTests
{
    [Fact]
    public void OneConversationProducesStageSlicesWithoutDuplicatingNodes()
    {
        var context = new SkyrimNarrativeConversationContext(
            [
                new SkyrimNarrativeRegionDescriptor(
                    "conversation:a",
                    "Conversation A",
                    SkyrimNarrativeRegionEvidenceKind.Topic,
                    SkyrimNarrativeEvidenceStatus.Proven,
                    ["a", "b", "c"]),
            ],
            new[] { "a", "b", "c" }.Select(id =>
                new SkyrimNarrativeTurnNodeContext(
                    id,
                    SkyrimNarrativeTurnNodeRole.Response,
                    "conversation:a",
                    evidenceStatus: SkyrimNarrativeEvidenceStatus.Proven)),
            [],
            []);
        var stages = new SkyrimNarrativeStageClusterContext(
            new Dictionary<string, SkyrimNarrativeStagePlacement>
            {
                ["a"] = new(
                    SkyrimNarrativeStagePlacementKind.Exact, 10, "exact"),
                ["b"] = new(
                    SkyrimNarrativeStagePlacementKind.Exact, 20, "exact"),
                ["c"] = new(
                    SkyrimNarrativeStagePlacementKind.Unassigned, null,
                    "unassigned"),
            });

        var result = NarrativeGraphClusterPresentation.Build(
            ["a", "b", "c"],
            context,
            NarrativeGraphExchangePresentation.Empty,
            stages);

        var sections = result.Clusters.Where(cluster => cluster.Kind
            == NarrativeGraphLayoutClusterKind.Section).ToArray();
        Assert.Equal(3, sections.Length);
        Assert.All(new[] { "a", "b", "c" }, id =>
            Assert.Single(sections, section =>
                section.MemberNodeIdentifiers.Contains(id)));
        var slices = result.Clusters.Where(cluster => cluster.Kind
            == NarrativeGraphLayoutClusterKind.Conversation).ToArray();
        Assert.Equal(3, slices.Length);
        Assert.All(slices, slice => Assert.Equal(
            "Conversation A",
            slice.Label));
        Assert.Equal(3, slices.SelectMany(slice =>
            slice.MemberNodeIdentifiers).Distinct().Count());
    }
}
