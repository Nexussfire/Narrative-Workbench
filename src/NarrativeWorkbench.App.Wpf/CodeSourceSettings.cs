using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace NarrativeWorkbench.App.Wpf;

public sealed class CodeSourceSettings
{
    public CodeSourceSettings(
        string? papyrusCatalogPath = null,
        IReadOnlyList<string>? papyrusSourceDirectories = null,
        DateTimeOffset? lastScanUtc = null,
        int lastPapyrusSourceCount = 0,
        string? papyrusKnowledgeLibraryPath = null,
        string? papyrusCompilerPath = null,
        string? papyrusFlagsPath = null,
        IReadOnlyList<string>? papyrusCompilerImportDirectories = null,
        int papyrusCompilerTimeoutSeconds = 30)
    {
        PapyrusCatalogPath = NormalizeOptionalPath(papyrusCatalogPath);
        PapyrusSourceDirectories = Array.AsReadOnly(
            (papyrusSourceDirectories ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray());
        LastScanUtc = lastScanUtc;
        LastPapyrusSourceCount = Math.Max(0, lastPapyrusSourceCount);
        PapyrusKnowledgeLibraryPath = NormalizeOptionalPath(
            papyrusKnowledgeLibraryPath);
        PapyrusCompilerPath = NormalizeOptionalPath(papyrusCompilerPath);
        PapyrusFlagsPath = NormalizeOptionalPath(papyrusFlagsPath);
        PapyrusCompilerImportDirectories = Array.AsReadOnly(
            (papyrusCompilerImportDirectories ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray());
        PapyrusCompilerTimeoutSeconds = Math.Clamp(
            papyrusCompilerTimeoutSeconds, 5, 300);
    }

    public string? PapyrusCatalogPath { get; }

    public IReadOnlyList<string> PapyrusSourceDirectories { get; }

    public DateTimeOffset? LastScanUtc { get; }

    public int LastPapyrusSourceCount { get; }

    public string? PapyrusKnowledgeLibraryPath { get; }

    public string? PapyrusCompilerPath { get; }

    public string? PapyrusFlagsPath { get; }

    public IReadOnlyList<string> PapyrusCompilerImportDirectories { get; }

    public int PapyrusCompilerTimeoutSeconds { get; }

    public static CodeSourceSettings Empty { get; } = new();

    private static string? NormalizeOptionalPath(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value);
}

public sealed class CodeSourceSettingsStore
{
    public const string OverrideEnvironmentVariable =
        "NARRATIVE_WORKBENCH_CODE_SOURCE_SETTINGS";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private readonly string _path;

    public CodeSourceSettingsStore(string? path = null)
    {
        _path = Path.GetFullPath(path ?? DefaultPath());
    }

    public CodeSourceSettings Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<CodeSourceSettings>(
                    File.ReadAllBytes(_path),
                    JsonOptions) ?? CodeSourceSettings.Empty
                : CodeSourceSettings.Empty;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or JsonException
            or ArgumentException
            or InvalidOperationException
            or NotSupportedException)
        {
            return CodeSourceSettings.Empty;
        }
    }

    public async Task SaveAsync(
        CodeSourceSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException(
                "The code-source settings path has no parent directory.");
        Directory.CreateDirectory(directory);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(
                temporary,
                JsonSerializer.SerializeToUtf8Bytes(settings, JsonOptions),
                cancellationToken);
            File.Move(temporary, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    private static string DefaultPath()
    {
        var overridePath = Environment.GetEnvironmentVariable(
            OverrideEnvironmentVariable);
        return string.IsNullOrWhiteSpace(overridePath)
            ? Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "Narrative Workbench",
                "code-sources.json")
            : overridePath;
    }
}

public sealed record CodeSourceDirectoryScanResult(
    string DirectoryPath,
    int PapyrusSourceCount,
    TimeSpan Duration);

public sealed class CodeSourceDirectoryScanner
{
    public Task<CodeSourceDirectoryScanResult> ScanAsync(
        string directory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var root = Path.GetFullPath(directory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException(
                $"Code-source directory '{root}' does not exist.");
        }

        return Task.Run(() =>
        {
            var timer = Stopwatch.StartNew();
            var count = 0;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                MatchCasing = MatchCasing.CaseInsensitive,
            };
            foreach (var path in Directory.EnumerateFiles(root, "*.psc", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                count++;
            }
            timer.Stop();
            return new CodeSourceDirectoryScanResult(root, count, timer.Elapsed);
        }, cancellationToken);
    }
}
