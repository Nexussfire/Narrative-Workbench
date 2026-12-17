using System.IO;
using System.Reflection;
using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class ScribePresentationTests
{
    [Fact]
    public async Task DocumentContextUsesPathDeclarationAndAnalysisStatus()
    {
        var document = new ScribeDocumentViewData(
            "UsefulName",
            Path.Combine("Drafts", "Scribe", "UsefulName.psc"),
            "Scriptname UsefulName extends Quest\n",
            isNew: true);

        Assert.Equal("Scribe/UsefulName.psc", document.RelativeDraftPath);
        Assert.Equal("Pending", document.DeclaredScriptName);
        Assert.Equal("Analysis pending", document.AnalysisStatus);

        document.Analysis = await new PapyrusLanguageService().AnalyzeAsync(
            document.Snapshot());

        Assert.Equal("UsefulName", document.DeclaredScriptName);
        Assert.Contains("Analyzed", document.AnalysisStatus);
        Assert.DoesNotContain(nameof(ScribeDocumentViewData),
            document.RelativeDraftPath);
    }

    [Fact]
    public async Task FirstSaveAdoptsUniqueDeclaredHeaderName()
    {
        var root = Path.Combine(Path.GetTempPath(),
            "NarrativeWorkbench.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var viewData = new ScribeWorkspaceViewData(
                CodeSourceSettings.Empty);
            await viewData.AttachProjectAsync(CreateProject(root));
            var document = Assert.IsType<ScribeDocumentViewData>(
                await viewData.NewAsync("NewQuestScript"));
            viewData.UpdateText(document,
                "Scriptname ActualQuestScript extends Quest\n");

            await viewData.SaveAsync(document);

            Assert.Equal("ActualQuestScript", document.ScriptName);
            Assert.Equal("Scribe/ActualQuestScript.psc",
                document.RelativeDraftPath);
            Assert.True(File.Exists(Path.Combine(root, "Drafts", "Scribe",
                "ActualQuestScript.psc")));
            Assert.False(File.Exists(Path.Combine(root, "Drafts", "Scribe",
                "NewQuestScript.psc")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RefreshIntelligenceIndexesConfiguredAndUnsavedScribeSources()
    {
        var root = Path.Combine(Path.GetTempPath(),
            "NarrativeWorkbench.Tests", Guid.NewGuid().ToString("N"));
        var sources = Path.Combine(root, "PapyrusSources");
        Directory.CreateDirectory(sources);
        await File.WriteAllTextAsync(Path.Combine(sources, "Helper.psc"), """
            Scriptname Helper
            Function Assist()
            EndFunction
            """);
        try
        {
            using var viewData = new ScribeWorkspaceViewData(
                new CodeSourceSettings(papyrusSourceDirectories: [sources]));
            await viewData.AttachProjectAsync(CreateProject(root));
            var document = Assert.IsType<ScribeDocumentViewData>(
                await viewData.NewAsync("Consumer"));
            viewData.UpdateText(document, """
                Scriptname Consumer
                Helper Property Tool Auto
                Function Test()
                  Tool.As
                EndFunction
                """);
            await viewData.RefreshIntelligenceAsync();
            var offset = document.Text.IndexOf("As", StringComparison.Ordinal) + 2;

            var completion = await viewData.CompleteAsync(document, offset);

            Assert.Contains(completion.Items, value =>
                value.DisplayText == "Assist");
            Assert.Contains("Intelligence ready", viewData.IntelligenceStatus);
            Assert.True(viewData.IntelligenceGeneration > 0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CodeActionAppliesAsOneUndoableEditAndRejectsStaleVersions()
    {
        var text = "GetCurrentGameTime()";
        var avalonAssembly = Assembly.Load("ICSharpCode.AvalonEdit");
        var documentType = avalonAssembly.GetType(
            "ICSharpCode.AvalonEdit.Document.TextDocument");
        Assert.NotNull(documentType);
        var document = Assert.IsAssignableFrom<object>(Activator.CreateInstance(
            documentType, text));
        var position = new PapyrusTextPosition(0, 1, 1);
        var action = new PapyrusCodeAction(
            "Qualify with Utility", PapyrusCodeActionKind.QuickFix,
            documentVersion: 4, workspaceGeneration: 8,
            [new PapyrusTextEdit(new PapyrusTextSpan(position, position),
                "Utility.")], isPreferred: true);

        var applicator = typeof(ScribeView).Assembly.GetType(
            "NarrativeWorkbench.App.Wpf.ScribeCodeActionApplicator");
        Assert.NotNull(applicator);
        var apply = applicator.GetMethod(
            "TryApply", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(apply);
        var arguments = new object?[] { document, action, 4L, 8L, null };

        Assert.True(Assert.IsType<bool>(apply.Invoke(null, arguments)));
        Assert.Null(arguments[4]);
        Assert.Equal("Utility.GetCurrentGameTime()",
            documentType.GetProperty("Text")!.GetValue(document));
        var undoStack = documentType.GetProperty("UndoStack")!.GetValue(document)!;
        var undoType = undoStack.GetType();
        Assert.True(Assert.IsType<bool>(undoType.GetProperty("CanUndo")!
            .GetValue(undoStack)));

        undoType.GetMethod("Undo")!.Invoke(undoStack, null);

        Assert.Equal(text, documentType.GetProperty("Text")!.GetValue(document));
        arguments = [document, action, 5L, 8L, null];
        Assert.False(Assert.IsType<bool>(apply.Invoke(null, arguments)));
        Assert.Contains("stale", Assert.IsType<string>(arguments[4]),
            StringComparison.OrdinalIgnoreCase);
    }

    private static PluginBenchProject CreateProject(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "Drafts"));
        Directory.CreateDirectory(Path.Combine(root, "Output"));
        Directory.CreateDirectory(Path.Combine(root, "Source"));
        var original = Path.Combine(root, "Original.esp");
        var baseline = Path.Combine(root, "Source", "Test.esp");
        File.WriteAllText(original, "test");
        File.WriteAllText(baseline, "test");
        var fingerprint = new PluginBenchFingerprint(
            4, DateTimeOffset.UnixEpoch, new string('A', 64));
        var manifest = new PluginBenchManifest(
            PluginBenchManifestVersion.Current,
            new PluginBenchProjectId("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "Test", "bethesda.skyrim.se",
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            original, "Test.esp", "Test.esp", fingerprint,
            "Source/Test.esp", fingerprint, PluginBenchPluginType.Esp,
            [], false, false, [],
            new PluginImportEligibilityResult(
                PluginImportEligibility.Eligible, "Eligible"),
            "Drafts", "Output");
        return new PluginBenchProject(
            root, Path.Combine(root, "project.json"), manifest, baseline,
            Path.Combine(root, "Drafts"), Path.Combine(root, "Output"),
            PluginBenchOriginalSourceStatus.Unchanged,
            PluginBenchBaselineStatus.Valid,
            fingerprint, fingerprint, "Valid");
    }
}
