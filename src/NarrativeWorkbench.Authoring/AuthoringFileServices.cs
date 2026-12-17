using System.Security.Cryptography;

namespace NarrativeWorkbench.Authoring;

public static class AuthoringSourceFingerprinter
{
    public static async Task<AuthoringSourceFingerprint> CalculateAsync(
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var fullPath = Path.GetFullPath(sourcePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
        {
            throw new FileNotFoundException(
                $"The source plugin does not exist: '{fullPath}'.",
                fullPath);
        }

        await using var stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return new AuthoringSourceFingerprint(
            info.Length,
            new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
            Convert.ToHexString(hash));
    }
}

public sealed class AuthoringDraftPathResolver
{
    private readonly string? _overrideDirectory;

    public AuthoringDraftPathResolver(string? overrideDirectory = null)
    {
        _overrideDirectory = string.IsNullOrWhiteSpace(overrideDirectory)
            ? null
            : Path.GetFullPath(overrideDirectory);
    }

    public string ResolveDraftDirectory()
    {
        var path = _overrideDirectory
            ?? Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.MyDocuments),
                "Narrative Workbench",
                "Drafts");
        Directory.CreateDirectory(path);
        return path;
    }

    public string SuggestPath(
        string sourcePluginFilename,
        string sourceQuestIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePluginFilename);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceQuestIdentity);
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var quest = new string(sourceQuestIdentity
            .Select(character => invalid.Contains(character)
                ? '_'
                : character)
            .ToArray());
        return Path.Combine(
            ResolveDraftDirectory(),
            $"{Path.GetFileName(sourcePluginFilename)}.{quest}.nwdraft");
    }
}
