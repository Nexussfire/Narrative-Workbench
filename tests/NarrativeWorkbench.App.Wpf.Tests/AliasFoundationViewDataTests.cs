using System.IO;
using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Core;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class AliasFoundationViewDataTests
{
    [Fact]
    public void QuestExplorerMergesSourceAndDraftOwnedQuests()
    {
        var sourceQuest = new Quest(
            "000001:Example.esp",
            "ExistingQuest",
            "Existing Quest",
            []);
        var modified = Document(
            AuthoringQuestOrigin.SourceBacked,
            sourceQuest.SourceIdentifier);
        var created = Document(AuthoringQuestOrigin.NewQuest, null);
        var entries = new[]
        {
            new PluginBenchDraftCatalogEntry(
                @"C:\Drafts\existing.nwdraft",
                modified),
            new PluginBenchDraftCatalogEntry(
                @"C:\Drafts\new.nwdraft",
                created),
        };

        var items = QuestExplorerMerge.Merge([sourceQuest], entries);

        Assert.Equal(2, items.Count);
        Assert.Contains(items, item =>
            item.Ownership == QuestExplorerOwnership.DraftModified
            && item.SourceQuest == sourceQuest);
        Assert.Contains(items, item =>
            item.Ownership == QuestExplorerOwnership.DraftNew
            && item.SourceQuest is null
            && item.AuthoringQuestId == created.AuthoringQuestId
            && item.AuthoringKey == created.AuthoringKey
            && item.Identifier == created.AuthoringKey);
    }

    [Fact]
    public void QuestExplorerFilterMatchesVisibleIdentityAndOwnershipFields()
    {
        var firstQuest = new Quest(
            "000001:Example.esp",
            "MainQuest",
            "The Long Road",
            []);
        var secondQuest = new Quest(
            "000ABC:Example.esp",
            "CompanionQuest",
            "A Trusted Friend",
            []);
        var modified = Document(
            AuthoringQuestOrigin.SourceBacked,
            secondQuest.SourceIdentifier);
        var items = QuestExplorerMerge.Merge(
            [firstQuest, secondQuest],
            [new PluginBenchDraftCatalogEntry(
                @"C:\Drafts\companion.nwdraft",
                modified)]);

        Assert.Equal(
            ["MainQuest"],
            QuestExplorerFilter.Apply(items, "long road")
                .Select(item => item.EditorId));
        Assert.Equal(
            ["CompanionQuest"],
            QuestExplorerFilter.Apply(items, "000ABC")
                .Select(item => item.EditorId));
        Assert.Equal(
            ["CompanionQuest"],
            QuestExplorerFilter.Apply(items, "draft modified")
                .Select(item => item.EditorId));
        Assert.Equal(2, QuestExplorerFilter.Apply(items, " ").Count);
    }

    [Fact]
    public void AliasInspectorSeparatesDetailsDraftAndSourceState()
    {
        var document = Document(AuthoringQuestOrigin.NewQuest, null);
        var alias = new NarrativeBindingSlot(
            AuthoringAliasId.Create(),
            document.AuthoringQuestId,
            "PrimarySpeaker",
            NarrativeBindingTargetKind.Actor,
            NarrativeBindingIntent.Unspecified,
            [NarrativeAliasPurpose.DialogueSpeaker],
            NarrativeBindingOwnership.DraftOwned);
        Assert.True(document.AddBindingSlot(alias));
        var session = new AuthoringSession(document);
        session.EnterEditMode();
        var inspector = new QuestAliasInspectorViewData(alias, session);

        inspector.AliasName = "QuestGiver";
        inspector.BindingIntent = NarrativeBindingIntent.RuntimeAssigned;

        Assert.Equal("QuestGiver", inspector.AliasName);
        Assert.Equal(
            NarrativeBindingIntent.RuntimeAssigned,
            inspector.BindingIntent);
        Assert.True(inspector.CanEdit);
        Assert.Contains(
            "only inside Narrative Workbench",
            inspector.SourceSummary);
        Assert.Contains(
            "No Skyrim Alias ID has been allocated",
            inspector.SourceSummary);
        Assert.DoesNotContain("Alias ID:", inspector.SourceSummary);
    }

    private static NarrativeAuthoringDocument Document(
        AuthoringQuestOrigin origin,
        string? sourceQuestIdentity)
    {
        var questId = sourceQuestIdentity is null
            ? AuthoringQuestId.Create()
            : AuthoringQuestId.FromSource(
                "test.adapter",
                "Example.esp",
                sourceQuestIdentity);
        return new NarrativeAuthoringDocument(
            $"document-{questId.Value}",
            "test.adapter",
            "Example.esp",
            null,
            null,
            sourceQuestIdentity,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            [],
            [],
            pluginBenchProjectId: "project-id",
            pluginBenchManifestPath: Path.Combine(
                Path.GetTempPath(), "project.json"),
            pluginBenchBaselineRelativePath: Path.Combine(
                "Source", "Example.esp"),
            authoringQuestId: questId,
            origin: origin,
            authoringKey: origin == AuthoringQuestOrigin.NewQuest
                ? $"Quest_{questId.Value[..8]}"
                : null);
    }
}
