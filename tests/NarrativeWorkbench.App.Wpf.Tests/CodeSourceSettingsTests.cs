using System.IO;
using NarrativeWorkbench.App.Wpf;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class CodeSourceSettingsTests
{
    [Fact]
    public async Task ScribePresentationSettingsRoundTripAtomically()
    {
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "scribe-presentation.json");
        try
        {
            var store = new ScribePresentationSettingsStore(path);
            await store.SaveAsync(new ScribePresentationSettings(
                "Cascadia Mono", 18, isBold: true, isItalic: true));

            var loaded = store.Load();

            Assert.Equal("Cascadia Mono", loaded.FontFamily);
            Assert.Equal(18, loaded.FontSize);
            Assert.True(loaded.IsBold);
            Assert.True(loaded.IsItalic);
            Assert.DoesNotContain(Directory.EnumerateFiles(directory),
                file => file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SettingsRoundTripDefensivelyAndLeaveNoTemporaryFile()
    {
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "code-sources.json");
        var source = Path.Combine(directory, "Scripts");
        Directory.CreateDirectory(source);
        try
        {
            var store = new CodeSourceSettingsStore(path);
            await store.SaveAsync(new CodeSourceSettings(
                Path.Combine(directory, "catalog.json"),
                [source, source],
                DateTimeOffset.Parse("2026-08-13T18:00:00Z"),
                12,
                Path.Combine(directory, "knowledge.json.gz"),
                Path.Combine(directory, "PapyrusCompiler.exe"),
                Path.Combine(directory, "TESV_Papyrus_Flags.flg"),
                [source],
                45));

            var loaded = store.Load();

            Assert.Equal(Path.Combine(directory, "catalog.json"),
                loaded.PapyrusCatalogPath);
            Assert.Equal(Path.GetFullPath(source),
                Assert.Single(loaded.PapyrusSourceDirectories));
            Assert.Equal(12, loaded.LastPapyrusSourceCount);
            Assert.Equal(Path.Combine(directory, "knowledge.json.gz"),
                loaded.PapyrusKnowledgeLibraryPath);
            Assert.Equal(Path.Combine(directory, "PapyrusCompiler.exe"),
                loaded.PapyrusCompilerPath);
            Assert.Equal(Path.Combine(directory, "TESV_Papyrus_Flags.flg"),
                loaded.PapyrusFlagsPath);
            Assert.Equal(Path.GetFullPath(source),
                Assert.Single(loaded.PapyrusCompilerImportDirectories));
            Assert.Equal(45, loaded.PapyrusCompilerTimeoutSeconds);
            Assert.DoesNotContain(
                Directory.EnumerateFiles(directory),
                file => file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SettingsPreserveConfiguredSourcePriorityOrder()
    {
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "code-sources.json");
        var first = Path.Combine(directory, "RecentlySelected");
        var second = Path.Combine(directory, "EarlierSelection");
        try
        {
            var store = new CodeSourceSettingsStore(path);
            await store.SaveAsync(new CodeSourceSettings(
                papyrusSourceDirectories: [first, second]));

            var loaded = store.Load();

            Assert.Equal(
                [Path.GetFullPath(first), Path.GetFullPath(second)],
                loaded.PapyrusSourceDirectories);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void CorruptSettingsFallBackWithoutChangingTheFile()
    {
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "code-sources.json");
        File.WriteAllText(path, "{ broken");
        try
        {
            var before = File.ReadAllBytes(path);

            var loaded = new CodeSourceSettingsStore(path).Load();

            Assert.Null(loaded.PapyrusCatalogPath);
            Assert.Null(loaded.PapyrusKnowledgeLibraryPath);
            Assert.Empty(loaded.PapyrusSourceDirectories);
            Assert.Equal(before, File.ReadAllBytes(path));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ScannerFindsNestedPapyrusSourcesAndHonorsCancellation()
    {
        var directory = CreateTemporaryDirectory();
        var nested = Path.Combine(directory, "Source", "Nested");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(directory, "Root.psc"), "Scriptname Root");
        File.WriteAllText(Path.Combine(nested, "Nested.PSC"), "Scriptname Nested");
        File.WriteAllText(Path.Combine(nested, "Other.txt"), "ignored");
        try
        {
            var scanner = new CodeSourceDirectoryScanner();

            var result = await scanner.ScanAsync(directory);

            Assert.Equal(2, result.PapyrusSourceCount);
            Assert.Equal(Path.GetFullPath(directory), result.DirectoryPath);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                scanner.ScanAsync(directory, cancellation.Token));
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
            "NarrativeWorkbench.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
