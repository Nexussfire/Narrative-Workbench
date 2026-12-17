using System.IO;
using System.Text.Json;

namespace NarrativeWorkbench.App.Wpf;

public sealed class ScribePresentationSettings
{
    public ScribePresentationSettings(
        string? fontFamily = null,
        double fontSize = 13,
        bool isBold = false,
        bool isItalic = false)
    {
        FontFamily = string.IsNullOrWhiteSpace(fontFamily)
            ? "Consolas" : fontFamily.Trim();
        FontSize = double.IsFinite(fontSize)
            ? Math.Clamp(fontSize, 8, 72) : 13;
        IsBold = isBold;
        IsItalic = isItalic;
    }

    public string FontFamily { get; }
    public double FontSize { get; }
    public bool IsBold { get; }
    public bool IsItalic { get; }
}

public sealed class ScribePresentationSettingsStore
{
    public const string OverrideEnvironmentVariable =
        "NARRATIVE_WORKBENCH_SCRIBE_PRESENTATION_SETTINGS";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };
    private readonly string _path;

    public ScribePresentationSettingsStore(string? path = null) =>
        _path = Path.GetFullPath(path ?? DefaultPath());

    public ScribePresentationSettings Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<ScribePresentationSettings>(
                    File.ReadAllBytes(_path), JsonOptions)
                    ?? new ScribePresentationSettings()
                : new ScribePresentationSettings();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException or JsonException
            or ArgumentException or InvalidOperationException
            or NotSupportedException)
        {
            return new ScribePresentationSettings();
        }
    }

    public async Task SaveAsync(
        ScribePresentationSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException(
                "The Scribe presentation settings path has no parent directory.");
        Directory.CreateDirectory(directory);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary,
                JsonSerializer.SerializeToUtf8Bytes(settings, JsonOptions),
                cancellationToken);
            File.Move(temporary, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static string DefaultPath()
    {
        var overridePath = Environment.GetEnvironmentVariable(
            OverrideEnvironmentVariable);
        return string.IsNullOrWhiteSpace(overridePath)
            ? Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "Narrative Workbench", "scribe-presentation.json")
            : overridePath;
    }
}
