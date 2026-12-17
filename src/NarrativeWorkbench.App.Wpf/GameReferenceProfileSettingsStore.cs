using System.IO;
using System.Text.Json;

namespace NarrativeWorkbench.App.Wpf;

public sealed record GameReferenceProfileSettings(
    string? DataDirectory,
    DateTimeOffset? LastValidationUtc,
    bool SetupCompleted);

public sealed class GameReferenceProfileSettingsStore
{
    private readonly string _path;

    public GameReferenceProfileSettingsStore(string? path = null)
    {
        _path = Path.GetFullPath(path ?? Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "Narrative Workbench",
            "skyrim-reference-profile.json"));
    }

    public GameReferenceProfileSettings Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<GameReferenceProfileSettings>(
                    File.ReadAllBytes(_path))
                    ?? new(null, null, false)
                : new(null, null, false);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or JsonException)
        {
            return new(null, null, false);
        }
    }

    public async Task SaveAsync(
        GameReferenceProfileSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        var temporary = _path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllBytesAsync(
                temporary,
                JsonSerializer.SerializeToUtf8Bytes(settings),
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
}
