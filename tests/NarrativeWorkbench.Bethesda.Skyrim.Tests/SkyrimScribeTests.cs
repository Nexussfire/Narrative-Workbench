using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimScribeTests
{
    [Fact]
    public async Task WorkspaceSavesAtomicallyRestoresRecoveryAndRejectsMismatch()
    {
        using var temporary = new TemporaryDirectory();
        var project = Project(temporary.Path);
        var workspace = new SkyrimScribeWorkspaceService(project);

        var saved = await workspace.SaveAsync(
            "MyScript", "MyScript", "Scriptname MyScript extends Quest\n");
        await workspace.WriteRecoveryAsync(
            "MyScript", "Scriptname MyScript extends Quest\n; recovered");
        var restored = await workspace.ReadAsync("MyScript");

        Assert.Equal(Path.Combine(project.DraftsDirectory, "Scribe", "MyScript.psc"),
            saved.Path);
        Assert.Equal(SkyrimScribeRecoveryState.Available, restored.RecoveryState);
        Assert.Contains("recovered", restored.RecoveryText);
        await Assert.ThrowsAsync<PluginBenchException>(() => workspace.SaveAsync(
            "MyScript", "OtherScript", "Scriptname OtherScript"));
        Assert.DoesNotContain(Directory.EnumerateFiles(workspace.RootDirectory),
            value => value.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task WorkspaceEnumeratesRecoveryForNeverSavedScript()
    {
        using var temporary = new TemporaryDirectory();
        var workspace = new SkyrimScribeWorkspaceService(Project(temporary.Path));
        await workspace.WriteRecoveryAsync("RecoveredOnly",
            "Scriptname RecoveredOnly extends Quest");

        var script = Assert.Single(await workspace.EnumerateAsync());

        Assert.Equal("RecoveredOnly", script.ScriptName);
        Assert.False(script.IsVisible);
        Assert.Equal(SkyrimScribeRecoveryState.Available, script.RecoveryState);
        Assert.Contains("Scriptname RecoveredOnly", script.RecoveryText);
    }

    [Fact]
    public async Task RenameChangesFileAndDeclaredScriptNameTogether()
    {
        using var temporary = new TemporaryDirectory();
        var workspace = new SkyrimScribeWorkspaceService(Project(temporary.Path));
        await workspace.SaveAsync("OriginalName", "OriginalName",
            "Scriptname OriginalName extends Quest\n");

        var renamed = await workspace.RenameAsync(
            "OriginalName", "UsefulName");

        Assert.Equal("UsefulName", renamed.ScriptName);
        Assert.Equal("UsefulName", renamed.DeclaredScriptName);
        Assert.Equal("UsefulName", renamed.DisplayScriptName);
        Assert.Contains("Scriptname UsefulName extends Quest", renamed.Text);
        Assert.DoesNotContain("'UsefulName'", renamed.Text);
        Assert.False(File.Exists(Path.Combine(
            workspace.RootDirectory, "OriginalName.psc")));
        Assert.True(File.Exists(Path.Combine(
            workspace.RootDirectory, "UsefulName.psc")));
    }

    [Fact]
    public async Task CompilerUsesContainedStagingAndRemovesAllArtifacts()
    {
        using var temporary = new TemporaryDirectory();
        var project = Project(temporary.Path);
        var workspace = new SkyrimScribeWorkspaceService(project);
        var compiler = Path.Combine(temporary.Path, "PapyrusCompiler.exe");
        await File.WriteAllTextAsync(compiler, "fixture");
        var runner = new CapturingRunner();
        var service = new SkyrimPapyrusCompilerService(runner);

        var result = await service.VerifyAsync(
            workspace,
            new SkyrimPapyrusCompilerSettings(
                compiler, null, [], TimeSpan.FromSeconds(10)),
            "VerifyMe",
            "Scriptname VerifyMe extends Quest\n");

        Assert.True(result.Succeeded);
        Assert.NotNull(runner.Request);
        Assert.StartsWith(workspace.VerificationDirectory,
            runner.Request!.WorkingDirectory, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(runner.Request.Arguments, value =>
            value.StartsWith("-output=", StringComparison.Ordinal));
        Assert.False(Directory.Exists(runner.Request.WorkingDirectory));
        Assert.Empty(Directory.Exists(workspace.VerificationDirectory)
            ? Directory.EnumerateFileSystemEntries(workspace.VerificationDirectory)
            : []);
    }

    [Fact]
    public async Task MissingCompilerIsExplicitAndDoesNotCreateStaging()
    {
        using var temporary = new TemporaryDirectory();
        var workspace = new SkyrimScribeWorkspaceService(Project(temporary.Path));

        var result = await new SkyrimPapyrusCompilerService().VerifyAsync(
            workspace,
            SkyrimPapyrusCompilerSettings.Disabled,
            "NoCompiler",
            "Scriptname NoCompiler");

        Assert.False(result.IsConfigured);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics, value =>
            value.Message.Contains("not configured", StringComparison.OrdinalIgnoreCase));
        Assert.False(Directory.Exists(workspace.VerificationDirectory));
    }

    [Fact]
    public async Task MissingConfiguredInputIsExplicitAndDoesNotRunCompiler()
    {
        using var temporary = new TemporaryDirectory();
        var workspace = new SkyrimScribeWorkspaceService(Project(temporary.Path));
        var compiler = Path.Combine(temporary.Path, "PapyrusCompiler.exe");
        await File.WriteAllTextAsync(compiler, "fixture");
        var runner = new CapturingRunner();

        var result = await new SkyrimPapyrusCompilerService(runner).VerifyAsync(
            workspace,
            new SkyrimPapyrusCompilerSettings(
                compiler, Path.Combine(temporary.Path, "missing.flg"), [],
                TimeSpan.FromSeconds(5)),
            "MissingFlags", "Scriptname MissingFlags");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics, value =>
            value.Message.Contains("flags file", StringComparison.OrdinalIgnoreCase));
        Assert.Null(runner.Request);
        Assert.False(Directory.Exists(workspace.VerificationDirectory));
    }

    [Fact]
    public async Task ProcessStartFailureIsStructuredAndStagingIsCleaned()
    {
        using var temporary = new TemporaryDirectory();
        var workspace = new SkyrimScribeWorkspaceService(Project(temporary.Path));
        var compiler = Path.Combine(temporary.Path, "PapyrusCompiler.exe");
        await File.WriteAllTextAsync(compiler, "fixture");

        var result = await new SkyrimPapyrusCompilerService(new ThrowingRunner())
            .VerifyAsync(workspace,
                new SkyrimPapyrusCompilerSettings(
                    compiler, null, [], TimeSpan.FromSeconds(5)),
                "CannotStart", "Scriptname CannotStart");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics, value =>
            value.Message.Contains("could not run", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(Directory.Exists(workspace.VerificationDirectory)
            ? Directory.EnumerateFileSystemEntries(workspace.VerificationDirectory)
            : []);
    }

    private static PluginBenchProject Project(string root)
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

    private sealed class CapturingRunner : ISkyrimPapyrusProcessRunner
    {
        public SkyrimPapyrusProcessRequest? Request { get; private set; }
        public Task<SkyrimPapyrusProcessResult> RunAsync(
            SkyrimPapyrusProcessRequest request,
            CancellationToken cancellationToken = default)
        {
            Request = request;
            Assert.True(File.Exists(request.Arguments[0]));
            var output = request.Arguments.Single(value =>
                value.StartsWith("-output=", StringComparison.Ordinal))[8..];
            File.WriteAllText(Path.Combine(output, "VerifyMe.pex"), "generated");
            return Task.FromResult(new SkyrimPapyrusProcessResult(
                0, "Compilation succeeded", string.Empty, false));
        }
    }

    private sealed class ThrowingRunner : ISkyrimPapyrusProcessRunner
    {
        public Task<SkyrimPapyrusProcessResult> RunAsync(
            SkyrimPapyrusProcessRequest request,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Fixture process start failure.");
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "NarrativeWorkbench.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }
        public string Path { get; }
        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
