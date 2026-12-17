namespace NarrativeWorkbench.Authoring;

public sealed class AuthoringDraftAttachmentService
{
    public AuthoringDraftAttachmentResult Evaluate(
        NarrativeAuthoringDocument document,
        string expectedAdapterId,
        string sourcePluginFilename,
        string sourceQuestIdentity,
        AuthoringSourceFingerprint? currentFingerprint,
        IEnumerable<string> currentProjectionNodeIds)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedAdapterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePluginFilename);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceQuestIdentity);
        ArgumentNullException.ThrowIfNull(currentProjectionNodeIds);

        if (!string.Equals(
                document.SourceAdapterId,
                expectedAdapterId,
                StringComparison.Ordinal)
            || !string.Equals(
                document.SourcePluginFilename,
                sourcePluginFilename,
                StringComparison.OrdinalIgnoreCase))
        {
            return Result(
                AuthoringDraftAttachmentStatus.WrongPlugin,
                [],
                "The draft belongs to a different source plugin or adapter.");
        }

        if (!string.Equals(
                document.SourceQuestIdentity,
                sourceQuestIdentity,
                StringComparison.Ordinal))
        {
            return Result(
                AuthoringDraftAttachmentStatus.WrongQuest,
                [],
                "The draft belongs to a different source quest.");
        }

        if (currentFingerprint is null)
        {
            return Result(
                AuthoringDraftAttachmentStatus.SourceUnavailable,
                [],
                "The source plugin is unavailable and cannot be verified.");
        }

        var currentIds = currentProjectionNodeIds.ToHashSet(
            StringComparer.Ordinal);
        var orphaned = document.Nodes
            .Where(node => node.IsSourceBacked
                && node.SourceProjectionId is not null
                && !currentIds.Contains(node.SourceProjectionId))
            .Select(node => node.AuthoringNodeId)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        var fingerprintChanged =
            document.SourcePluginFingerprint is not null
            && document.SourcePluginFingerprint != currentFingerprint;
        if (fingerprintChanged)
        {
            return Result(
                AuthoringDraftAttachmentStatus.SourceChanged,
                orphaned,
                "The source plugin fingerprint differs from the saved draft.");
        }

        if (orphaned.Length > 0)
        {
            return Result(
                AuthoringDraftAttachmentStatus.OrphanedSourceLinks,
                orphaned,
                "Some source-backed draft nodes no longer match the projection.");
        }

        return Result(
            AuthoringDraftAttachmentStatus.Valid,
            [],
            "The draft matches the source plugin and quest.");
    }

    public void ApplyOrphanState(
        NarrativeAuthoringDocument document,
        AuthoringDraftAttachmentResult result)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(result);
        var orphaned = result.OrphanedNodeIds.ToHashSet(
            StringComparer.Ordinal);
        foreach (var node in document.Nodes.Where(node =>
            node.IsSourceBacked))
        {
            node.SetOrphaned(orphaned.Contains(node.AuthoringNodeId));
        }
    }

    private static AuthoringDraftAttachmentResult Result(
        AuthoringDraftAttachmentStatus status,
        IReadOnlyList<string> orphaned,
        string message) =>
        new(status, orphaned, message);
}
