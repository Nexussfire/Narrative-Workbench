using System.Diagnostics;
using System.IO;
using NarrativeWorkbench.App.Wpf;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class ReferenceBuilderLauncherTests
{
    [Fact]
    public void FindsExplicitOverrideBeforeDeploymentCandidates()
    {
        using var temporary = new TemporaryDirectory();
        var overridePath = Path.Combine(
            temporary.Path,
            ReferenceBuilderLauncher.ExecutableFilename);
        File.WriteAllBytes(overridePath, []);
        var launcher = new ReferenceBuilderLauncher(
            temporary.Path,
            overridePath);

        Assert.Equal(overridePath, launcher.FindExecutable());
        Assert.Equal(overridePath, launcher.CandidatePaths[0]);
    }

    [Fact]
    public void FindsCoLocatedDeploymentWithoutCurrentDirectory()
    {
        using var temporary = new TemporaryDirectory();
        var executablePath = Path.Combine(
            temporary.Path,
            ReferenceBuilderLauncher.ExecutableFilename);
        File.WriteAllBytes(executablePath, []);
        var launcher = new ReferenceBuilderLauncher(
            temporary.Path);

        Assert.Equal(executablePath, launcher.FindExecutable());
    }

    [Fact]
    public void DerivesMatchingDevelopmentOutput()
    {
        using var temporary = new TemporaryDirectory();
        var applicationDirectory = Path.Combine(
            temporary.Path,
            "src",
            "NarrativeWorkbench.App.Wpf",
            "bin",
            "Debug",
            "net9.0-windows");
        var builderDirectory = Path.Combine(
            temporary.Path,
            "src",
            "NarrativeWorkbench.ReferenceBuilder.Wpf",
            "bin",
            "Debug",
            "net9.0-windows");
        Directory.CreateDirectory(applicationDirectory);
        Directory.CreateDirectory(builderDirectory);
        var executablePath = Path.Combine(
            builderDirectory,
            ReferenceBuilderLauncher.ExecutableFilename);
        File.WriteAllBytes(executablePath, []);
        var launcher = new ReferenceBuilderLauncher(
            applicationDirectory);

        Assert.Equal(executablePath, launcher.FindExecutable());
    }

    [Fact]
    public void LaunchUsesShellAndBuilderWorkingDirectory()
    {
        using var temporary = new TemporaryDirectory();
        var executablePath = Path.Combine(
            temporary.Path,
            ReferenceBuilderLauncher.ExecutableFilename);
        File.WriteAllBytes(executablePath, []);
        ProcessStartInfo? captured = null;
        using var currentProcess = Process.GetCurrentProcess();
        var launcher = new ReferenceBuilderLauncher(
            temporary.Path,
            startProcess: info =>
            {
                captured = info;
                return currentProcess;
            });

        var result = launcher.Launch();

        Assert.True(result.WasStarted);
        Assert.Equal(executablePath, captured?.FileName);
        Assert.Equal(temporary.Path, captured?.WorkingDirectory);
        Assert.True(captured?.UseShellExecute);
    }

    [Fact]
    public void MissingUtilityReturnsActionableMessage()
    {
        using var temporary = new TemporaryDirectory();
        var launcher = new ReferenceBuilderLauncher(temporary.Path);

        var result = launcher.Launch();

        Assert.False(result.WasStarted);
        Assert.Contains(
            ReferenceBuilderLauncher.OverrideEnvironmentVariable,
            result.Message);
        Assert.Contains(temporary.Path, result.Message);
    }

    [Fact]
    public void LaunchPassesSourceAndOutputAsSeparateArguments()
    {
        using var temporary = new TemporaryDirectory();
        var executablePath = Path.Combine(
            temporary.Path,
            ReferenceBuilderLauncher.ExecutableFilename);
        var source = Path.Combine(temporary.Path, "Master File.esm");
        var output = Path.Combine(temporary.Path, "Master File.esm.nwref");
        File.WriteAllBytes(executablePath, []);
        ProcessStartInfo? captured = null;
        using var currentProcess = Process.GetCurrentProcess();
        var launcher = new ReferenceBuilderLauncher(
            temporary.Path,
            startProcess: info =>
            {
                captured = info;
                return currentProcess;
            });

        var result = launcher.Launch(source, output);

        Assert.True(result.WasStarted);
        Assert.Equal(
            ["--source", source, "--output", output],
            captured!.ArgumentList);
    }

    [Fact]
    public async Task TrackedLaunchCompletesWhenBuilderExits()
    {
        using var temporary = new TemporaryDirectory();
        var executablePath = Path.Combine(
            temporary.Path,
            ReferenceBuilderLauncher.ExecutableFilename);
        File.WriteAllBytes(executablePath, []);
        using var currentProcess = Process.GetCurrentProcess();
        var waitObserved = false;
        var launcher = new ReferenceBuilderLauncher(
            temporary.Path,
            startProcess: _ => currentProcess,
            waitForExit: (_, _) =>
            {
                waitObserved = true;
                return Task.CompletedTask;
            });

        var operation = launcher.LaunchTracked();
        await operation.Completion;

        Assert.True(operation.Result.WasStarted);
        Assert.True(waitObserved);
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"narrative-workbench-launcher-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, true);
            }
        }
    }
}
