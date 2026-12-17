using System.Diagnostics;
using System.IO;

namespace NarrativeWorkbench.App.Wpf;

public sealed record ReferenceBuilderLaunchResult(
    bool WasStarted,
    string? ExecutablePath,
    string Message);

public sealed record ReferenceBuilderLaunchOperation(
    ReferenceBuilderLaunchResult Result,
    Task Completion);

public sealed class ReferenceBuilderLauncher
{
    public const string ExecutableFilename =
        "NarrativeWorkbench.ReferenceBuilder.Wpf.exe";
    public const string OverrideEnvironmentVariable =
        "NARRATIVE_WORKBENCH_REFERENCE_BUILDER";

    private readonly string _applicationDirectory;
    private readonly string? _overridePath;
    private readonly Func<ProcessStartInfo, Process?> _startProcess;
    private readonly Func<Process, CancellationToken, Task> _waitForExit;

    public ReferenceBuilderLauncher(
        string? applicationDirectory = null,
        string? overridePath = null,
        Func<ProcessStartInfo, Process?>? startProcess = null,
        Func<Process, CancellationToken, Task>? waitForExit = null)
    {
        _applicationDirectory = Path.GetFullPath(
            applicationDirectory ?? AppContext.BaseDirectory);
        _overridePath = Normalize(
            overridePath
                ?? Environment.GetEnvironmentVariable(
                    OverrideEnvironmentVariable),
            _applicationDirectory);
        _startProcess = startProcess ?? Process.Start;
        _waitForExit = waitForExit
            ?? ((process, cancellationToken) =>
                process.WaitForExitAsync(cancellationToken));
    }

    public IReadOnlyList<string> CandidatePaths =>
        BuildCandidatePaths().ToArray();

    public string? FindExecutable() =>
        CandidatePaths.FirstOrDefault(File.Exists);

    public ReferenceBuilderLaunchResult Launch(
        string? sourcePluginPath = null,
        string? outputPath = null)
    {
        var (result, _) = Start(sourcePluginPath, outputPath);
        return result;
    }

    public ReferenceBuilderLaunchOperation LaunchTracked(
        string? sourcePluginPath = null,
        string? outputPath = null,
        CancellationToken cancellationToken = default)
    {
        var (result, process) = Start(sourcePluginPath, outputPath);
        return new ReferenceBuilderLaunchOperation(
            result,
            process is null
                ? Task.CompletedTask
                : WaitForExitAndDisposeAsync(process, cancellationToken));
    }

    private (ReferenceBuilderLaunchResult Result, Process? Process) Start(
        string? sourcePluginPath,
        string? outputPath)
    {
        var executablePath = FindExecutable();
        if (executablePath is null)
        {
            return (new ReferenceBuilderLaunchResult(
                    false,
                    null,
                    "NWREF Builder was not found. Build or install "
                        + $"{ExecutableFilename}, or set "
                        + $"{OverrideEnvironmentVariable}. Searched:"
                        + Environment.NewLine
                        + string.Join(
                            Environment.NewLine,
                            CandidatePaths.Select(path => $"  {path}"))),
                null);
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                WorkingDirectory = Path.GetDirectoryName(executablePath)
                    ?? _applicationDirectory,
                UseShellExecute = true,
            };
            if (!string.IsNullOrWhiteSpace(sourcePluginPath))
            {
                startInfo.ArgumentList.Add("--source");
                startInfo.ArgumentList.Add(Path.GetFullPath(sourcePluginPath));
            }
            if (!string.IsNullOrWhiteSpace(outputPath))
            {
                startInfo.ArgumentList.Add("--output");
                startInfo.ArgumentList.Add(Path.GetFullPath(outputPath));
            }
            var process = _startProcess(startInfo);
            return process is null
                ? (new ReferenceBuilderLaunchResult(
                        false,
                        executablePath,
                        $"Windows did not start NWREF Builder at "
                            + $"'{executablePath}'."),
                    null)
                : (new ReferenceBuilderLaunchResult(
                        true,
                        executablePath,
                        $"Started NWREF Builder from '{executablePath}'."),
                    process);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
                or System.ComponentModel.Win32Exception)
        {
            return (new ReferenceBuilderLaunchResult(
                    false,
                    executablePath,
                    $"Could not start NWREF Builder at '{executablePath}': "
                        + exception.Message),
                null);
        }
    }

    private async Task WaitForExitAndDisposeAsync(
        Process process,
        CancellationToken cancellationToken)
    {
        using (process)
        {
            await _waitForExit(process, cancellationToken);
        }
    }

    private IEnumerable<string> BuildCandidatePaths()
    {
        if (_overridePath is not null)
        {
            yield return _overridePath;
        }

        yield return Path.Combine(
            _applicationDirectory,
            ExecutableFilename);
        yield return Path.Combine(
            _applicationDirectory,
            "tools",
            "ReferenceBuilder",
            ExecutableFilename);

        var appProjectDirectory = FindAncestor(
            _applicationDirectory,
            "NarrativeWorkbench.App.Wpf");
        if (appProjectDirectory?.Parent is not { } sourceDirectory)
        {
            yield break;
        }

        var buildLayout = TryGetBuildLayout(
            appProjectDirectory.FullName,
            _applicationDirectory);
        if (buildLayout is null)
        {
            yield break;
        }

        yield return Path.Combine(
            sourceDirectory.FullName,
            "NarrativeWorkbench.ReferenceBuilder.Wpf",
            "bin",
            buildLayout.Value.Configuration,
            buildLayout.Value.TargetFramework,
            ExecutableFilename);
    }

    private static DirectoryInfo? FindAncestor(
        string path,
        string directoryName)
    {
        for (var current = new DirectoryInfo(path);
             current is not null;
             current = current.Parent)
        {
            if (current.Name.Equals(
                directoryName,
                StringComparison.OrdinalIgnoreCase))
            {
                return current;
            }
        }

        return null;
    }

    private static (string Configuration, string TargetFramework)?
        TryGetBuildLayout(
            string appProjectDirectory,
            string applicationDirectory)
    {
        var relative = Path.GetRelativePath(
            appProjectDirectory,
            applicationDirectory);
        var segments = relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3
            || !segments[0].Equals(
                "bin",
                StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return (segments[1], segments[2]);
    }

    private static string? Normalize(string? path, string baseDirectory) =>
        string.IsNullOrWhiteSpace(path)
            ? null
            : Path.GetFullPath(
                Path.IsPathRooted(path.Trim())
                    ? path.Trim()
                    : Path.Combine(baseDirectory, path.Trim()));
}
