using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Core;

namespace NarrativeWorkbench.App.Wpf;

public sealed record DraftQuestInspectorViewData
{
    public DraftQuestInspectorViewData(NarrativeAuthoringDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Document = document;
        Quest = new DraftQuestSummary(
            document.AuthoringKey ?? "(missing AuthoringKey)",
            document.DisplayTitle,
            $"AuthoringQuestId: {document.AuthoringQuestId.Value}",
            []);
    }

    public NarrativeAuthoringDocument Document { get; }

    public DraftQuestSummary Quest { get; }

    public string Ownership => "Draft-owned / NewQuest";

    public string ProjectAssociation =>
        Document.PluginBenchProjectId ?? "(missing project)";
}

public sealed record DraftQuestSummary(
    string EditorId,
    string? DisplayName,
    string SourceIdentifier,
    IReadOnlyList<QuestStage> Stages);
