namespace NarrativeWorkbench.App.Avalonia;

public static class AvaloniaReferenceLibraryPath
{
    public static string Resolve(
        string? overridePath,
        string? applicationDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return Path.GetFullPath(overridePath);
        }

        var appDirectory = Path.GetFullPath(
            applicationDirectory ?? AppContext.BaseDirectory);
        var appLibrary = Path.Combine(appDirectory, "reflib");
        if (ContainsCaches(appLibrary))
        {
            return appLibrary;
        }

        for (var current = new DirectoryInfo(appDirectory);
             current is not null;
             current = current.Parent)
        {
            if (!File.Exists(Path.Combine(current.FullName, "NarrativeWorkbench.sln")))
            {
                continue;
            }

            var workspaceLibrary = Path.Combine(current.FullName, "reflib");
            if (ContainsCaches(workspaceLibrary))
            {
                return workspaceLibrary;
            }

            break;
        }

        return appLibrary;
    }

    private static bool ContainsCaches(string path) =>
        Directory.Exists(path)
        && Directory.EnumerateFiles(path, "*.nwref", SearchOption.TopDirectoryOnly)
            .Any();
}
