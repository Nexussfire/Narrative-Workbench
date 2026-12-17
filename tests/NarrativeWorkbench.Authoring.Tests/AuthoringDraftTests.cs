using System.Text;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class AuthoringDraftTests
{
    [Fact]
    public async Task DraftRoundTripIsDeterministicAndClearsDirtyAfterWrite()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "Test.esp.quest.nwdraft");
            var document = AuthoringDocumentTests.CreateDocument();
            document.MoveNode("entry", new AuthoringPoint(4, 5));
            var writer = new NarrativeAuthoringDocumentWriter();

            var verified = await writer.WriteAsync(document, path);
            var first = await File.ReadAllBytesAsync(path);
            await writer.WriteAsync(verified, path);
            var second = await File.ReadAllBytesAsync(path);

            Assert.Equal(first, second);
            Assert.False(verified.IsDirty);
            Assert.Equal(
                new AuthoringPoint(4, 5),
                verified.FindNode("entry")?.Position);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExistingDialogueEditRoundTripsWithOriginalSourceData()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var original = AuthoringDocumentTests.CreateDocument();
            var sourceResponse = new NarrativeAuthoringNode(
                "source-response",
                "npc-response:000123:Test.esp",
                AuthoringNodeKind.NpcResponse,
                "Imported response",
                new AuthoringPoint(10, 20),
                true,
                AuthoringChangeState.Unchanged,
                [new AuthoringSourceLink(
                    "000123:Test.esp",
                    "Test.esp")],
                AuthoringPinRegistry.Default.GetPins(
                    AuthoringNodeKind.NpcResponse,
                    true,
                    true),
                dialogueText: "Original response");
            var document = new NarrativeAuthoringDocument(
                original.DocumentId,
                original.SourceAdapterId,
                original.SourcePluginFilename,
                original.SourcePluginPath,
                original.SourcePluginFingerprint,
                original.SourceQuestIdentity,
                original.CreatedUtc,
                original.ModifiedUtc,
                original.Nodes.Concat([sourceResponse]),
                original.Connections);
            var session = new AuthoringSession(document);
            session.EnterEditMode();
            Assert.True(session.UpdateNode(
                "source-response",
                "Revised response",
                "Keep the original source identity.",
                null,
                AuthoringTerminalKind.Unspecified,
                null));
            var path = Path.Combine(directory, "existing-dialogue.nwdraft");

            await new NarrativeAuthoringDocumentWriter().WriteAsync(
                session.Document,
                path);
            var restored = await new NarrativeAuthoringDocumentReader()
                .ReadAsync(path);
            var response = restored.FindNode("source-response");

            Assert.Equal("Revised response", response?.DialogueText);
            Assert.Equal("Original response", response?.OriginalDialogueText);
            Assert.Equal("000123:Test.esp",
                response?.SourceLinks.Single().Identity);
            Assert.True(response?.IsEditableInDraft);
            Assert.Equal(AuthoringChangeState.Modified,
                response?.ChangeState);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task PluginBenchScriptEditRoundTripsWithoutWritingSource()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var sourcePath = Path.Combine(directory, "QuestScript.psc");
            await File.WriteAllTextAsync(sourcePath, "original source");
            var original = AuthoringDocumentTests.CreateDocument();
            var document = new NarrativeAuthoringDocument(
                original.DocumentId,
                original.SourceAdapterId,
                original.SourcePluginFilename,
                original.SourcePluginPath,
                original.SourcePluginFingerprint,
                original.SourceQuestIdentity,
                original.CreatedUtc,
                original.ModifiedUtc,
                original.Nodes,
                original.Connections,
                pluginBenchProjectId:
                    "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                pluginBenchManifestPath:
                    Path.Combine(directory, "project.json"),
                pluginBenchBaselineRelativePath: "Source/Test.esp");
            var session = new AuthoringSession(document);
            session.EnterEditMode();
            var edit = new AuthoringScriptEdit(
                "script:Test.esp:QUESTSCRIPT",
                "QuestScript",
                sourcePath,
                new string('A', 64),
                "edited source",
                "utf-8",
                DateTimeOffset.UtcNow);

            Assert.True(session.SetScriptEdit(edit));
            var draftPath = Path.Combine(directory, "script-edit.nwdraft");
            await new NarrativeAuthoringDocumentWriter().WriteAsync(
                session.Document,
                draftPath);
            var restored = await new NarrativeAuthoringDocumentReader()
                .ReadAsync(draftPath);

            var restoredEdit = Assert.Single(restored.ScriptEdits);
            Assert.Equal(edit.ScriptIdentity, restoredEdit.ScriptIdentity);
            Assert.Equal("edited source", restoredEdit.EditedText);
            Assert.Equal(
                "original source",
                await File.ReadAllTextAsync(sourcePath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ScriptEditRequiresPluginBenchAssociation()
    {
        var session = new AuthoringSession(
            AuthoringDocumentTests.CreateDocument());
        var edit = new AuthoringScriptEdit(
            "script:Test.esp:QUESTSCRIPT",
            "QuestScript",
            Path.Combine(Path.GetTempPath(), "QuestScript.psc"),
            new string('A', 64),
            "edited source",
            "utf-8",
            DateTimeOffset.UtcNow);

        var exception = Assert.Throws<InvalidOperationException>(
            () => session.SetScriptEdit(edit));

        Assert.Contains("PluginBench", exception.Message);
    }

    [Fact]
    public async Task ReaderRejectsUnsupportedVersion()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "future.nwdraft");
            await File.WriteAllTextAsync(
                path,
                """{"formatVersion":999}""");

            var exception = await Assert.ThrowsAsync<
                NarrativeAuthoringDraftException>(
                () => new NarrativeAuthoringDocumentReader()
                    .ReadAsync(path));

            Assert.Contains(
                "unsupported",
                exception.Message,
                StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ReaderReportsCorruptOrTruncatedDraft()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "broken.nwdraft");
            await File.WriteAllTextAsync(
                path,
                """{"formatVersion":1,"nodes":[""");

            var exception = await Assert.ThrowsAsync<
                NarrativeAuthoringDraftException>(
                () => new NarrativeAuthoringDocumentReader()
                    .ReadAsync(path));

            Assert.Contains("corrupt", exception.Message);
            Assert.Contains(path, exception.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task PreCanceledWriteLeavesExistingDraftUntouched()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "existing.nwdraft");
            await File.WriteAllTextAsync(path, "original");
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(
                () => new NarrativeAuthoringDocumentWriter().WriteAsync(
                    AuthoringDocumentTests.CreateDocument(),
                    path,
                    cancellation.Token));

            Assert.Equal("original", await File.ReadAllTextAsync(path));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ValidatorPreventsSourcePluginOverwrite()
    {
        var validator = new NarrativeAuthoringDocumentValidator();

        var exception = Assert.Throws<NarrativeAuthoringDraftException>(
            () => validator.ValidateOutputPath(
                @"C:\Games\Data\Test.esp",
                @"C:\Games\Data\Test.esp"));

        Assert.Contains("source plugin", exception.Message);
    }

    [Fact]
    public async Task FingerprintUsesReadOnlySourceData()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "source.esp");
            await File.WriteAllTextAsync(path, "source bytes", Encoding.UTF8);

            var fingerprint =
                await AuthoringSourceFingerprinter.CalculateAsync(path);

            Assert.Equal(new FileInfo(path).Length, fingerprint.FileSize);
            Assert.Equal(64, fingerprint.Sha256.Length);
            Assert.Equal(
                "source bytes",
                await File.ReadAllTextAsync(path, Encoding.UTF8));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ContractsDoNotReferenceUiOrBethesdaAssemblies()
    {
        var references = typeof(NarrativeAuthoringDocument)
            .Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToArray();

        Assert.DoesNotContain(references, name =>
            name is not null
            && (name.Contains("Presentation", StringComparison.Ordinal)
                || name.Contains("WindowsBase", StringComparison.Ordinal)
                || name.Contains("Nodify", StringComparison.Ordinal)
                || name.Contains("Mutagen", StringComparison.Ordinal)
                    || name.Contains("Bethesda", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task PluginBenchAssociationRoundTripsAndOldDraftRemainsReadable()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var original = AuthoringDocumentTests.CreateDocument();
            var associated = new NarrativeAuthoringDocument(
                original.DocumentId,
                original.SourceAdapterId,
                original.SourcePluginFilename,
                original.SourcePluginPath,
                original.SourcePluginFingerprint,
                original.SourceQuestIdentity,
                original.CreatedUtc,
                original.ModifiedUtc,
                original.Nodes,
                original.Connections,
                pluginBenchProjectId:
                    "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                pluginBenchManifestPath:
                    Path.Combine(directory, "project.json"),
                pluginBenchBaselineRelativePath: "Source/Test.esp");
            var path = Path.Combine(directory, "associated.nwdraft");

            await new NarrativeAuthoringDocumentWriter().WriteAsync(
                associated,
                path);
            var restored =
                await new NarrativeAuthoringDocumentReader().ReadAsync(path);

            Assert.Equal(
                "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                restored.PluginBenchProjectId);
            Assert.Equal(
                "Source/Test.esp",
                restored.PluginBenchBaselineRelativePath);

            var json = await File.ReadAllTextAsync(path);
            json = json
                .Replace(
                    $"\"formatVersion\": {NarrativeAuthoringFormatVersion.Current}",
                    "\"formatVersion\": 2",
                    StringComparison.Ordinal)
                .Replace(
                    "\"pluginBenchProjectId\": "
                        + "\"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\",",
                    string.Empty,
                    StringComparison.Ordinal)
                .Replace(
                    $"\"pluginBenchManifestPath\": "
                        + $"\"{associated.PluginBenchManifestPath?.Replace(
                            "\\", "\\\\", StringComparison.Ordinal)}\",",
                    string.Empty,
                    StringComparison.Ordinal)
                .Replace(
                    "\"pluginBenchBaselineRelativePath\": "
                        + "\"Source/Test.esp\",",
                    string.Empty,
                    StringComparison.Ordinal);
            var legacyPath = Path.Combine(directory, "legacy.nwdraft");
            await File.WriteAllTextAsync(legacyPath, json);

            var legacy =
                await new NarrativeAuthoringDocumentReader().ReadAsync(
                    legacyPath);
            Assert.Null(legacy.PluginBenchProjectId);
            Assert.Equal(
                NarrativeAuthoringFormatVersion.Current,
                legacy.FormatVersion);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"NarrativeWorkbench.Authoring.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
