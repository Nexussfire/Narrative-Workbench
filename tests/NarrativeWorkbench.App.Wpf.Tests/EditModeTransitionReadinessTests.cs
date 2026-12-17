using System.IO;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.Core;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class EditModeTransitionReadinessTests
{
    [Fact]
    public void RequireGraphRejectsGraphForPreviousSelection()
    {
        var quest = new Quest("000001:Test.esp", "QuestA", "Quest A", []);
        var selected = QuestExplorerItem.FromSource(quest);
        var graph = CreateGraph("000002:Test.esp");

        var exception = Assert.Throws<InvalidOperationException>(() =>
            EditModeTransitionReadiness.RequireGraph(
                quest.SourceIdentifier,
                selected,
                graph));

        Assert.Contains("has not finished loading", exception.Message);
    }

    [Fact]
    public void RequireGraphReturnsMatchingReadyGraph()
    {
        var quest = new Quest("000001:Test.esp", "QuestA", "Quest A", []);
        var selected = QuestExplorerItem.FromSource(quest);
        var graph = CreateGraph(quest.SourceIdentifier);

        Assert.Same(
            graph,
            EditModeTransitionReadiness.RequireGraph(
                quest.SourceIdentifier,
                selected,
                graph));
    }

    [Fact]
    public void RequireSessionAcceptsVerifiedPluginBenchBaselineOnly()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var baseline = Path.Combine(root, "Source", "Test.esp");
        var original = Path.Combine(root, "Data", "Test.esp");
        var project = CreateProject(root, baseline, original);
        var graph = CreateGraph("000001:Test.esp");
        var valid = CreateSession(graph, project, baseline);
        var wrongSource = CreateSession(graph, project, original);

        EditModeTransitionReadiness.RequireSession(graph, valid, project);
        var exception = Assert.Throws<InvalidOperationException>(() =>
            EditModeTransitionReadiness.RequireSession(
                graph,
                wrongSource,
                project));

        Assert.Contains("verified PluginBench Source baseline", exception.Message);
    }

    [Fact]
    public void EnteredEditModeRequiresSessionAndGraphToBeReadyTogether()
    {
        var graph = CreateGraph("000001:Test.esp");
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var baseline = Path.Combine(root, "Source", "Test.esp");
        var project = CreateProject(root, baseline,
            Path.Combine(root, "Data", "Test.esp"));
        var session = CreateSession(graph, project, baseline);
        graph.AttachAuthoringSession(session);

        Assert.Throws<InvalidOperationException>(() =>
            EditModeTransitionReadiness.RequireEnteredEditMode(graph, session));

        graph.EnterEditMode();

        EditModeTransitionReadiness.RequireEnteredEditMode(graph, session);
        Assert.True(graph.IsEditMode);
        Assert.Equal(GraphInteractionMode.Edit, session.Mode);
    }

    private static NarrativeGraphViewData CreateGraph(string questIdentity)
    {
        var source = new SkyrimTopologySourceIdentity(
            questIdentity,
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var topology = new SkyrimQuestTopology(
            questIdentity,
            [new SkyrimTopologyElement(
                source,
                SkyrimTopologyElementKind.Quest,
                "Test quest")],
            [],
            new SkyrimQuestTopologyCompleteness(true, "Test", []),
            []);
        var projection = new SkyrimNarrativeProjection(
            questIdentity,
            [new SkyrimNarrativeNode(
                "entry",
                SkyrimNarrativeNodeKind.DialogueEntry,
                "Entry",
                [source],
                SkyrimNarrativeSourceState.Resolved)],
            [],
            [],
            true);
        return new NarrativeGraphViewData(projection, topology);
    }

    private static IAuthoringSession CreateSession(
        NarrativeGraphViewData graph,
        PluginBenchProject project,
        string sourcePath)
    {
        var document = new SkyrimNarrativeAuthoringDocumentFactory().Create(
            graph.Projection,
            "Test.esp",
            sourcePath,
            null,
            graph.Nodes.ToDictionary(
                node => node.ProjectionIdentifier,
                node => new AuthoringPoint(node.Location.X, node.Location.Y)),
            pluginBenchProjectId: project.Manifest.ProjectId.Value,
            pluginBenchManifestPath: project.ManifestPath,
            pluginBenchBaselineRelativePath:
                project.Manifest.BaselineRelativePath,
            topology: graph.Topology);
        return new AuthoringSession(document);
    }

    private static PluginBenchProject CreateProject(
        string root,
        string baseline,
        string original)
    {
        var fingerprint = new PluginBenchFingerprint(
            4,
            DateTimeOffset.UnixEpoch,
            new string('A', 64));
        var manifest = new PluginBenchManifest(
            PluginBenchManifestVersion.Current,
            new PluginBenchProjectId("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "Test",
            "bethesda.skyrim.se",
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            original,
            "Test.esp",
            "Test.esp",
            fingerprint,
            "Source/Test.esp",
            fingerprint,
            PluginBenchPluginType.Esp,
            [],
            false,
            false,
            [],
            new PluginImportEligibilityResult(
                PluginImportEligibility.Eligible,
                "Test plugin is eligible."),
            "Drafts",
            "Output");
        return new PluginBenchProject(
            root,
            Path.Combine(root, "project.json"),
            manifest,
            baseline,
            Path.Combine(root, "Drafts"),
            Path.Combine(root, "Output"),
            PluginBenchOriginalSourceStatus.Unchanged,
            PluginBenchBaselineStatus.Valid,
            fingerprint,
            fingerprint,
            "Valid");
    }
}
