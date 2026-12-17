using System.Diagnostics;

namespace NarrativeWorkbench.App.Avalonia;

internal static class AvaloniaReferenceBuilderLauncher
{
    private const string BaseName = "NarrativeWorkbench.ReferenceBuilder.Avalonia";
    private const string OverrideVariable =
        "NARRATIVE_WORKBENCH_REFERENCE_BUILDER";

    public static string Launch()
    {
        var executable = OperatingSystem.IsWindows()
            ? BaseName + ".exe"
            : BaseName;
        var path = CandidatePaths(executable).FirstOrDefault(File.Exists);
        if (path is null)
        {
            return "NWREF Builder was not found. Build NarrativeWorkbench.sln or set "
                + OverrideVariable + ".";
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
            });
            return "NWREF Builder launched.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception)
        {
            return $"NWREF Builder could not be launched: {exception.Message}";
        }
    }

    private static IEnumerable<string> CandidatePaths(string executable)
    {
        var configured = Environment.GetEnvironmentVariable(OverrideVariable);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            yield return Path.GetFullPath(configured);
        }

        yield return Path.Combine(AppContext.BaseDirectory, executable);
        var targetFramework = new DirectoryInfo(AppContext.BaseDirectory).Name;
        var configuration = Directory.GetParent(
            AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))?.Name
            ?? "Debug";
        yield return Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..",
            "NarrativeWorkbench.ReferenceBuilder.Avalonia",
            "bin",
            configuration,
            targetFramework,
            executable));
    }
}
