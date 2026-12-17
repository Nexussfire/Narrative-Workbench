using System.IO;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.App.Wpf;

internal static class EditModeTransitionReadiness
{
    public static NarrativeGraphViewData RequireGraph(
        string questIdentity,
        QuestExplorerItem? selectedQuest,
        NarrativeGraphViewData? graph)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questIdentity);
        if (selectedQuest?.SourceQuest?.SourceIdentifier != questIdentity)
        {
            throw new InvalidOperationException(
                $"Quest '{questIdentity}' is not the active source quest.");
        }
        if (graph is null
            || graph.Projection.QuestSourceIdentifier != questIdentity)
        {
            throw new InvalidOperationException(
                $"Quest '{questIdentity}' has not finished loading its "
                + "narrative graph.");
        }

        return graph;
    }

    public static void RequireSession(
        NarrativeGraphViewData graph,
        IAuthoringSession session,
        PluginBenchProject project)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(project);
        var document = session.Document;
        if (document.SourceQuestIdentity
                != graph.Projection.QuestSourceIdentifier
            || !string.Equals(
                document.PluginBenchProjectId,
                project.Manifest.ProjectId.Value,
                StringComparison.OrdinalIgnoreCase)
            || !PathsEqual(
                document.PluginBenchManifestPath,
                project.ManifestPath)
            || !string.Equals(
                document.PluginBenchBaselineRelativePath,
                project.Manifest.BaselineRelativePath,
                StringComparison.OrdinalIgnoreCase)
            || !PathsEqual(document.SourcePluginPath, project.BaselinePath))
        {
            throw new InvalidOperationException(
                "Edit Mode authoring session is not attached to the selected "
                + "quest in the verified PluginBench Source baseline.");
        }
    }

    public static void RequireEnteredEditMode(
        NarrativeGraphViewData graph,
        IAuthoringSession session)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(session);
        if (session.Mode != GraphInteractionMode.Edit || !graph.IsEditMode)
        {
            throw new InvalidOperationException(
                "The authoring session and selected Narrative Graph did not "
                + "finish entering Edit Mode.");
        }
    }

    private static bool PathsEqual(string? left, string right) =>
        !string.IsNullOrWhiteSpace(left)
        && string.Equals(
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            StringComparison.OrdinalIgnoreCase);
}
