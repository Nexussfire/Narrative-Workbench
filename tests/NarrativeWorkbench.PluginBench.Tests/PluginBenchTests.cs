using System.Text;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.PluginBench.Tests;

public sealed class PluginBenchTests
{
    [Fact]
    public void WorkspacePathsAreContainedSanitizedAndCollisionSafe()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new PluginBenchWorkspacePathService(temporary.Path);
        var firstId = new PluginBenchProjectId(
            "11111111-1111-1111-1111-111111111111");
        var secondId = new PluginBenchProjectId(
            "22222222-2222-2222-2222-222222222222");

        var first = paths.CreateUniqueProjectDirectory(
            "SkyrimSE",
            "My: Quest",
            firstId);
        var second = paths.CreateUniqueProjectDirectory(
            "SkyrimSE",
            "My: Quest",
            secondId);

        Assert.StartsWith(
            Path.Combine(temporary.Path, "SkyrimSE", "PluginBench"),
            first);
        Assert.NotEqual(first, second);
        Directory.CreateDirectory(first);
        Assert.Throws<PluginBenchException>(
            () => paths.CreateUniqueProjectDirectory(
                "SkyrimSE",
                "My: Quest",
                firstId));
        Assert.Throws<PluginBenchException>(
            () => PluginBenchWorkspacePathService.SanitizeSegment("../bad"));
        Assert.Throws<PluginBenchException>(
            () => paths.ResolveInternalPath(first, "../outside"));
        Assert.Equal(
            Path.Combine(first, "Source", "Test.esp"),
            paths.ResolveInternalPath(first, "Source/Test.esp"));
    }

    [Fact]
    public void ManifestSerializationIsDeterministicAndRoundTripsMetadata()
    {
        using var temporary = new TemporaryDirectory();
        var manifest = CreateManifest(temporary.Path);
        var store = new PluginBenchManifestStore();

        var first = store.Serialize(manifest);
        var second = store.Serialize(manifest);
        var restored = store.Deserialize(first, "test");

        Assert.Equal(first, second);
        Assert.Equal(manifest.ProjectId, restored.ProjectId);
        Assert.Equal(["Skyrim.esm", "Update.esm"], restored.DeclaredMasters);
        Assert.Equal(["Localized", "Small"], restored.HeaderFlags);
        Assert.True(restored.IsLight);
    }

    [Theory]
    [InlineData("""{"formatVersion":99}""", "unsupported")]
    [InlineData("""{"formatVersion":1,"projectId":""", "corrupt")]
    public void ManifestReaderRejectsFutureAndCorruptDocuments(
        string json,
        string expected)
    {
        var exception = Assert.Throws<PluginBenchException>(
            () => new PluginBenchManifestStore().Deserialize(
                Encoding.UTF8.GetBytes(json),
                "broken"));

        Assert.Contains(
            expected,
            exception.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ImportCopiesVerifiesAndPreservesOriginal()
    {
        using var temporary = new TemporaryDirectory();
        var original = Path.Combine(temporary.Path, "MyQuest.esp");
        var bytes = Encoding.UTF8.GetBytes("plugin bytes");
        await File.WriteAllBytesAsync(original, bytes);
        var root = Path.Combine(temporary.Path, "workspace");
        var paths = new PluginBenchWorkspacePathService(root);
        var metadata = await MetadataAsync(original);
        var service = new PluginBenchImportService(
            paths,
            new FakeMetadataReader(metadata),
            new AllowPolicy());

        var result = await service.ImportAsync(
            new PluginBenchImportRequest(
                original,
                "My Quest",
                "SkyrimSE"));

        Assert.Equal(bytes, await File.ReadAllBytesAsync(original));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(
            result.Project.BaselinePath));
        Assert.True(File.Exists(result.Project.ManifestPath));
        Assert.True(Directory.Exists(result.Project.DraftsDirectory));
        Assert.True(Directory.Exists(result.Project.OutputDirectory));
        Assert.True(File.GetAttributes(result.Project.BaselinePath)
            .HasFlag(FileAttributes.ReadOnly));
        Assert.Equal(PluginBenchBaselineStatus.Valid,
            result.Project.BaselineStatus);
        Assert.Equal(PluginBenchOriginalSourceStatus.Unchanged,
            result.Project.OriginalSourceStatus);
        var projects = new PluginBenchProjectService(paths);
        Assert.Equal(
            result.Project.BaselinePath,
            projects.ResolveAssociatedBaseline(
                result.Project,
                result.Project.Manifest.ProjectId.Value,
                result.Project.Manifest.BaselineRelativePath));
        Assert.Throws<PluginBenchException>(
            () => projects.ResolveAssociatedBaseline(
                result.Project,
                "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                result.Project.Manifest.BaselineRelativePath));
    }

    [Fact]
    public async Task ProjectLookupMatchesOriginalAndBaselinePaths()
    {
        using var temporary = new TemporaryDirectory();
        var original = Path.Combine(temporary.Path, "Lookup.esp");
        await File.WriteAllTextAsync(original, "plugin");
        var paths = new PluginBenchWorkspacePathService(
            Path.Combine(temporary.Path, "workspace"));
        var imported = await new PluginBenchImportService(
            paths,
            new FakeMetadataReader(await MetadataAsync(original)),
            new AllowPolicy()).ImportAsync(
                new PluginBenchImportRequest(
                    original,
                    "Lookup",
                    "SkyrimSE"));
        var projects = new PluginBenchProjectService(paths);

        var originalMatch = await projects.FindForPluginAsync(
            "SkyrimSE",
            original);
        var baselineMatch = await projects.FindForPluginAsync(
            "SkyrimSE",
            imported.Project.BaselinePath);
        var missing = await projects.FindForPluginAsync(
            "SkyrimSE",
            Path.Combine(temporary.Path, "Missing.esp"));

        Assert.Equal(imported.Project.Manifest.ProjectId,
            originalMatch.Project?.Manifest.ProjectId);
        Assert.Equal(imported.Project.Manifest.ProjectId,
            baselineMatch.Project?.Manifest.ProjectId);
        Assert.Null(missing.Project);
    }

    [Fact]
    public async Task RejectedAndCanceledImportsLeaveNoProject()
    {
        using var temporary = new TemporaryDirectory();
        var original = Path.Combine(temporary.Path, "Blocked.esm");
        await File.WriteAllTextAsync(original, "blocked");
        var workspace = Path.Combine(temporary.Path, "workspace");
        var paths = new PluginBenchWorkspacePathService(workspace);
        var metadata = await MetadataAsync(
            original,
            PluginBenchPluginType.Esm,
            isMaster: true);
        var rejected = new PluginBenchImportService(
            paths,
            new FakeMetadataReader(metadata),
            new RejectPolicy());

        await Assert.ThrowsAsync<PluginBenchException>(
            () => rejected.ImportAsync(new PluginBenchImportRequest(
                original, "Blocked", "SkyrimSE")));
        Assert.False(Directory.Exists(Path.Combine(
            workspace, "SkyrimSE", "PluginBench", "Blocked")));

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var allowed = new PluginBenchImportService(
            paths,
            new FakeMetadataReader(metadata),
            new AllowPolicy());
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => allowed.ImportAsync(
                new PluginBenchImportRequest(
                    original, "Canceled", "SkyrimSE"),
                cancellation.Token));
        Assert.Empty(Directory.Exists(workspace)
            ? Directory.GetDirectories(workspace, "*.importing",
                SearchOption.AllDirectories)
            : []);
    }

    [Fact]
    public async Task FingerprintFailureRemovesStagingAndFinalDirectories()
    {
        using var temporary = new TemporaryDirectory();
        var original = Path.Combine(temporary.Path, "Mismatch.esp");
        await File.WriteAllTextAsync(original, "source bytes");
        var workspace = Path.Combine(temporary.Path, "workspace");
        var paths = new PluginBenchWorkspacePathService(workspace);
        var metadata = await MetadataAsync(original);
        metadata = new PluginBenchPluginMetadata(
            metadata.AdapterId,
            metadata.PluginFilename,
            metadata.ModKey,
            metadata.PluginType,
            metadata.HeaderFlags,
            metadata.IsLight,
            metadata.IsMaster,
            metadata.DeclaredMasters,
            metadata.Fingerprint with { Sha256 = new string('F', 64) });
        var service = new PluginBenchImportService(
            paths,
            new FakeMetadataReader(metadata),
            new AllowPolicy());

        await Assert.ThrowsAsync<PluginBenchException>(
            () => service.ImportAsync(new PluginBenchImportRequest(
                original, "Mismatch", "SkyrimSE")));

        var root = Path.Combine(
            workspace, "SkyrimSE", "PluginBench");
        Assert.Empty(Directory.Exists(root)
            ? Directory.GetDirectories(root)
            : []);
    }

    [Fact]
    public async Task OpeningDetectsBaselineAndOriginalDriftIndependently()
    {
        using var temporary = new TemporaryDirectory();
        var original = Path.Combine(temporary.Path, "Drift.esp");
        await File.WriteAllTextAsync(original, "original");
        var paths = new PluginBenchWorkspacePathService(
            Path.Combine(temporary.Path, "workspace"));
        var service = new PluginBenchImportService(
            paths,
            new FakeMetadataReader(await MetadataAsync(original)),
            new AllowPolicy());
        var imported = await service.ImportAsync(
            new PluginBenchImportRequest(
                original, "Drift", "SkyrimSE"));
        var projects = new PluginBenchProjectService(paths);

        await File.WriteAllTextAsync(original, "original changed");
        var originalChanged = await projects.OpenAsync(
            imported.Project.ManifestPath);
        Assert.Equal(PluginBenchOriginalSourceStatus.Changed,
            originalChanged.OriginalSourceStatus);
        Assert.Equal(PluginBenchBaselineStatus.Valid,
            originalChanged.BaselineStatus);

        File.SetAttributes(
            imported.Project.BaselinePath,
            FileAttributes.Normal);
        await File.WriteAllTextAsync(
            imported.Project.BaselinePath,
            "baseline changed");
        var baselineChanged = await projects.OpenAsync(
            imported.Project.ManifestPath);
        Assert.Equal(PluginBenchBaselineStatus.ChangedExternally,
            baselineChanged.BaselineStatus);
        Assert.False(baselineChanged.IsAuthoringAllowed);

        File.Delete(original);
        var originalMissing = await projects.OpenAsync(
            imported.Project.ManifestPath);
        Assert.Equal(PluginBenchOriginalSourceStatus.Missing,
            originalMissing.OriginalSourceStatus);
    }

    [Fact]
    public async Task OpeningReportsMissingBaselineAndWrongManifestSelection()
    {
        using var temporary = new TemporaryDirectory();
        var original = Path.Combine(temporary.Path, "Missing.esp");
        await File.WriteAllTextAsync(original, "source");
        var paths = new PluginBenchWorkspacePathService(
            Path.Combine(temporary.Path, "workspace"));
        var imported = await new PluginBenchImportService(
            paths,
            new FakeMetadataReader(await MetadataAsync(original)),
            new AllowPolicy()).ImportAsync(
                new PluginBenchImportRequest(
                    original, "Missing", "SkyrimSE"));
        File.SetAttributes(
            imported.Project.BaselinePath,
            FileAttributes.Normal);
        File.Delete(imported.Project.BaselinePath);

        var reopened = await new PluginBenchProjectService(paths).OpenAsync(
            imported.Project.ProjectDirectory);

        Assert.Equal(PluginBenchBaselineStatus.Missing,
            reopened.BaselineStatus);
        await Assert.ThrowsAsync<PluginBenchException>(
            () => new PluginBenchProjectService(paths).OpenAsync(
                original));
    }

    [Fact]
    public void ContractsHaveNoUiNodifyOrBethesdaReferences()
    {
        var references = typeof(PluginBenchProject)
            .Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty);

        Assert.DoesNotContain(references, name =>
            name.Contains("Presentation", StringComparison.Ordinal)
            || name.Contains("WindowsBase", StringComparison.Ordinal)
            || name.Contains("Nodify", StringComparison.Ordinal)
            || name.Contains("Mutagen", StringComparison.Ordinal)
            || name.Contains("Bethesda", StringComparison.Ordinal));
    }

    [Fact]
    public void AuthoringGateSeparatesInspectionProtectedAndProjectModes()
    {
        var inspection = PluginBenchAuthoringGate.Evaluate(null, null);
        var protectedMaster = PluginBenchAuthoringGate.Evaluate(
            null,
            new PluginImportEligibilityResult(
                PluginImportEligibility.ReferenceOnly,
                "Official master."));

        Assert.Equal(
            PluginBenchAuthoringGateState.ImportRequired,
            inspection.State);
        Assert.Equal(
            PluginBenchAuthoringGateState.ReferenceOnly,
            protectedMaster.State);
        Assert.False(inspection.IsAllowed);
        Assert.Contains("protected PluginBench copy", inspection.Message);
    }

    [Fact]
    public void EditModeRequiresTheVerifiedPluginBenchBaselinePath()
    {
        using var temporary = new TemporaryDirectory();
        var projectDirectory = Path.Combine(temporary.Path, "Project");
        var manifest = CreateManifest(projectDirectory);
        var baseline = Path.Combine(projectDirectory, "Source", "Test.esl");
        var project = new PluginBenchProject(
            projectDirectory,
            Path.Combine(projectDirectory, "project.json"),
            manifest,
            baseline,
            Path.Combine(projectDirectory, "Drafts"),
            Path.Combine(projectDirectory, "Output"),
            PluginBenchOriginalSourceStatus.Changed,
            PluginBenchBaselineStatus.Valid,
            null,
            manifest.BaselineFingerprint,
            "Baseline valid; original changed.");

        Assert.Equal(
            Path.GetFullPath(baseline),
            PluginBenchAuthoringGate.RequireActiveBaseline(
                project,
                baseline));
        var exception = Assert.Throws<PluginBenchException>(() =>
            PluginBenchAuthoringGate.RequireActiveBaseline(
                project,
                manifest.OriginalPluginPath));
        Assert.Contains("Source baseline", exception.Message);
    }

    [Fact]
    public async Task UnsupportedExtensionIsRejectedBeforeProjectCreation()
    {
        using var temporary = new TemporaryDirectory();
        var source = Path.Combine(temporary.Path, "NotAPlugin.txt");
        await File.WriteAllTextAsync(source, "not a plugin");
        var paths = new PluginBenchWorkspacePathService(
            Path.Combine(temporary.Path, "workspace"));
        var metadata = await MetadataAsync(source);
        var service = new PluginBenchImportService(
            paths,
            new FakeMetadataReader(metadata),
            new AllowPolicy());

        await Assert.ThrowsAsync<PluginBenchException>(
            () => service.ImportAsync(new PluginBenchImportRequest(
                source, "Unsupported", "SkyrimSE")));

        Assert.False(Directory.Exists(Path.Combine(
            temporary.Path, "workspace", "SkyrimSE", "PluginBench")));
    }

    private static async Task<PluginBenchPluginMetadata> MetadataAsync(
        string path,
        PluginBenchPluginType type = PluginBenchPluginType.Esp,
        bool isMaster = false) =>
        new(
            "bethesda.skyrim.se",
            Path.GetFileName(path),
            Path.GetFileName(path),
            type,
            type == PluginBenchPluginType.Esl ? ["Small"] : [],
            type == PluginBenchPluginType.Esl,
            isMaster,
            ["Skyrim.esm", "Update.esm"],
            await PluginBenchFingerprintService.CalculateAsync(path));

    private static PluginBenchManifest CreateManifest(string directory)
    {
        var fingerprint = new PluginBenchFingerprint(
            12,
            DateTimeOffset.UnixEpoch,
            new string('A', 64));
        return new PluginBenchManifest(
            PluginBenchManifestVersion.Current,
            new PluginBenchProjectId(
                "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "Test Project",
            "bethesda.skyrim.se",
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            Path.Combine(directory, "Test.esl"),
            "Test.esl",
            "Test.esl",
            fingerprint,
            "Source/Test.esl",
            fingerprint,
            PluginBenchPluginType.Esl,
            ["Small", "Localized"],
            true,
            false,
            ["Skyrim.esm", "Update.esm"],
            new PluginImportEligibilityResult(
                PluginImportEligibility.Eligible,
                "Allowed."),
            "Drafts",
            "Output");
    }

    private sealed class FakeMetadataReader(
        PluginBenchPluginMetadata metadata) : IPluginMetadataReader
    {
        public Task<PluginBenchPluginMetadata> ReadAsync(
            string pluginPath,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var extension = Path.GetExtension(pluginPath);
            if (extension is not ".esp" and not ".esm" and not ".esl")
            {
                throw new PluginBenchException("Unsupported plugin.");
            }

            return Task.FromResult(metadata);
        }
    }

    private sealed class AllowPolicy : IPluginImportPolicy
    {
        public PluginImportEligibilityResult Evaluate(
            PluginBenchPluginMetadata metadata) =>
            new(PluginImportEligibility.Eligible, "Allowed.");
    }

    private sealed class RejectPolicy : IPluginImportPolicy
    {
        public PluginImportEligibilityResult Evaluate(
            PluginBenchPluginMetadata metadata) =>
            new(PluginImportEligibility.ReferenceOnly, "Protected.");
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"NarrativeWorkbench.PluginBench.{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                foreach (var file in Directory.EnumerateFiles(
                             Path,
                             "*",
                             SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }
                Directory.Delete(Path, true);
            }
        }
    }
}
