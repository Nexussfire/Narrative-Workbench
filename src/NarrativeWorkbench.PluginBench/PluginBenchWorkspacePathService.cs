namespace NarrativeWorkbench.PluginBench;

public sealed class PluginBenchWorkspacePathService
{
    private readonly string _dataRoot;

    public PluginBenchWorkspacePathService(string? dataRootOverride = null)
    {
        _dataRoot = Path.GetFullPath(
            string.IsNullOrWhiteSpace(dataRootOverride)
                ? Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.MyDocuments),
                    "Narrative Workbench")
                : dataRootOverride);
    }

    public string DataRoot => _dataRoot;

    public string ResolvePluginBenchRoot(string gameFolderId)
    {
        var safeGame = SanitizeSegment(gameFolderId);
        var path = Path.Combine(_dataRoot, safeGame, "PluginBench");
        Directory.CreateDirectory(path);
        return path;
    }

    public string CreateUniqueProjectDirectory(
        string gameFolderId,
        string displayName,
        PluginBenchProjectId projectId)
    {
        ArgumentNullException.ThrowIfNull(projectId);
        var root = ResolvePluginBenchRoot(gameFolderId);
        var folder = $"{SanitizeSegment(displayName)}-"
            + projectId.Value[..8];
        var path = Path.Combine(root, folder);
        if (Directory.Exists(path))
        {
            throw new PluginBenchException(
                $"PluginBench project directory already exists: '{path}'.");
        }

        return path;
    }

    public string ResolveInternalPath(
        string projectDirectory,
        string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        if (Path.IsPathRooted(relativePath))
        {
            throw new PluginBenchException(
                "PluginBench internal paths must be relative.");
        }

        var root = Path.GetFullPath(projectDirectory)
            .TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new PluginBenchException(
                $"Internal path escapes the PluginBench project: "
                + $"'{relativePath}'.");
        }

        return candidate;
    }

    public static string SanitizeSegment(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (value.Contains("..", StringComparison.Ordinal))
        {
            throw new PluginBenchException(
                "Project names cannot contain path traversal segments.");
        }

        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var sanitized = new string(value.Trim()
            .Select(character =>
                invalid.Contains(character)
                || character is '/' or '\\'
                    ? '_'
                    : character)
            .ToArray()).Trim(' ', '.');
        if (string.IsNullOrWhiteSpace(sanitized)
            || sanitized is "." or "..")
        {
            throw new PluginBenchException(
                "The project name does not contain a safe folder name.");
        }

        return sanitized.Length <= 80
            ? sanitized
            : sanitized[..80];
    }
}
