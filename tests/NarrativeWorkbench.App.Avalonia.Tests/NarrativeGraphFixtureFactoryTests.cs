using NarrativeWorkbench.App.Avalonia;

namespace NarrativeWorkbench.App.Avalonia.Tests;

public sealed class NarrativeGraphFixtureFactoryTests
{
    [Theory]
    [InlineData(50)]
    [InlineData(250)]
    [InlineData(550)]
    public void CreatesRequestedScenarioWithValidConnections(int nodeCount)
    {
        var graph = NarrativeGraphFixtureFactory.Create(nodeCount);
        var identities = graph.Nodes.Select(node => node.Id).ToHashSet();

        Assert.Equal(nodeCount, graph.Nodes.Count);
        Assert.Equal(nodeCount, identities.Count);
        Assert.NotEmpty(graph.Connections);
        Assert.All(graph.Connections, connection =>
        {
            Assert.Contains(connection.SourceId, identities);
            Assert.Contains(connection.TargetId, identities);
            Assert.NotEqual(connection.SourceId, connection.TargetId);
        });
    }

    [Fact]
    public void DenseFixtureIsDeterministic()
    {
        var first = NarrativeGraphFixtureFactory.Create(550);
        var second = NarrativeGraphFixtureFactory.Create(550);

        Assert.Equal(first.Nodes, second.Nodes);
        Assert.Equal(first.Connections, second.Connections);
    }

    [Fact]
    public void RejectsUnsafeFixtureSizes()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NarrativeGraphFixtureFactory.Create(1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NarrativeGraphFixtureFactory.Create(2_001));
    }
}
