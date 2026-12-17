using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Core;

namespace NarrativeWorkbench.App.Wpf;

public enum QuestExplorerOwnership
{
    Source,
    DraftModified,
    DraftNew,
}

public sealed record QuestExplorerItem
{
    private QuestExplorerItem(
        AuthoringQuestId authoringQuestId,
        QuestExplorerOwnership ownership,
        Quest? sourceQuest,
        NarrativeAuthoringDocument? draftDocument,
        string? draftPath)
    {
        AuthoringQuestId = authoringQuestId;
        Ownership = ownership;
        SourceQuest = sourceQuest;
        DraftDocument = draftDocument;
        DraftPath = draftPath;
    }

    public AuthoringQuestId AuthoringQuestId { get; }

    public QuestExplorerOwnership Ownership { get; }

    public Quest? SourceQuest { get; }

    public NarrativeAuthoringDocument? DraftDocument { get; }

    public string? DraftPath { get; }

    public string? EditorId => SourceQuest?.EditorId;

    public string? AuthoringKey => DraftDocument?.AuthoringKey;

    public string Identifier => EditorId ?? AuthoringKey ?? "(unidentified)";

    public string DisplayName =>
        SourceQuest?.DisplayName
        ?? DraftDocument?.DisplayTitle
        ?? DraftDocument?.AuthoringKey
        ?? $"Draft Quest {AuthoringQuestId.Value[..8]}";

    public int StageCount => SourceQuest?.Stages.Count ?? 0;

    public string OwnershipLabel => Ownership switch
    {
        QuestExplorerOwnership.Source => "Source",
        QuestExplorerOwnership.DraftModified => "Draft modified",
        QuestExplorerOwnership.DraftNew => "Draft new",
        _ => Ownership.ToString(),
    };

    public string StableSelectionKey =>
        SourceQuest?.SourceIdentifier ?? AuthoringQuestId.Value;

    public static QuestExplorerItem FromSource(
        Quest quest,
        NarrativeAuthoringDocument? draft = null,
        string? draftPath = null)
    {
        ArgumentNullException.ThrowIfNull(quest);
        var id = draft?.AuthoringQuestId
            ?? AuthoringQuestId.FromSource(
                "bethesda.skyrim.se",
                SourcePluginName(quest.SourceIdentifier),
                quest.SourceIdentifier);
        return new QuestExplorerItem(
            id,
            draft is null
                ? QuestExplorerOwnership.Source
                : QuestExplorerOwnership.DraftModified,
            quest,
            draft,
            draftPath);
    }

    public static QuestExplorerItem FromDraft(
        NarrativeAuthoringDocument document,
        string? draftPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new QuestExplorerItem(
            document.AuthoringQuestId,
            document.Origin == AuthoringQuestOrigin.NewQuest
                ? QuestExplorerOwnership.DraftNew
                : QuestExplorerOwnership.DraftModified,
            null,
            document,
            string.IsNullOrWhiteSpace(draftPath)
                ? null
                : System.IO.Path.GetFullPath(draftPath));
    }

    private static string SourcePluginName(string sourceIdentity)
    {
        var separator = sourceIdentity.LastIndexOf(':');
        return separator >= 0 && separator + 1 < sourceIdentity.Length
            ? sourceIdentity[(separator + 1)..]
            : "Unknown.plugin";
    }
}

public static class QuestExplorerMerge
{
    public static IReadOnlyList<QuestExplorerItem> Merge(
        IEnumerable<Quest> sourceQuests,
        IEnumerable<PluginBenchDraftCatalogEntry>? drafts = null)
    {
        ArgumentNullException.ThrowIfNull(sourceQuests);
        var draftEntries = (drafts ?? []).ToArray();
        var sourceDrafts = draftEntries
            .Where(entry =>
                entry.Document.Origin == AuthoringQuestOrigin.SourceBacked
                && entry.Document.SourceQuestIdentity is not null)
            .GroupBy(
                entry => entry.Document.SourceQuestIdentity!,
                StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(entry =>
                    entry.Document.ModifiedUtc).First(),
                StringComparer.Ordinal);
        var items = sourceQuests.Select(quest =>
        {
            sourceDrafts.TryGetValue(
                quest.SourceIdentifier,
                out var draft);
            return QuestExplorerItem.FromSource(
                quest,
                draft?.Document,
                draft?.DraftPath);
        }).ToList();
        items.AddRange(draftEntries
            .Where(entry =>
                entry.Document.Origin == AuthoringQuestOrigin.NewQuest)
            .Select(entry => QuestExplorerItem.FromDraft(
                entry.Document,
                entry.DraftPath)));
        return Array.AsReadOnly(items
            .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.StableSelectionKey, StringComparer.Ordinal)
            .ToArray());
    }
}
