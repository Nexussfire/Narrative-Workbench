using System.IO;
using System.Text.Json;

namespace NarrativeWorkbench.App.Wpf;

public sealed record InspectorLayoutSettings(
    double InspectorWidth,
    bool ConfirmDraftNodeDeletion = true,
    bool UseEnhancedGraphConnections = true,
    bool ShowNarrativeGraphMinimap = false)
{
    public const double DefaultInspectorWidth = 420;
    public const double MinimumInspectorWidth = 280;
    public const double MaximumInspectorWidth = 900;

    public static InspectorLayoutSettings Default { get; } =
        new(DefaultInspectorWidth, true);

    public InspectorLayoutSettings Normalize() =>
        new(
            Math.Clamp(
                double.IsFinite(InspectorWidth)
                    ? InspectorWidth
                    : DefaultInspectorWidth,
                MinimumInspectorWidth,
                MaximumInspectorWidth),
            ConfirmDraftNodeDeletion,
            UseEnhancedGraphConnections,
            ShowNarrativeGraphMinimap);
}

public sealed class InspectorLayoutSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private readonly string _path;

    public InspectorLayoutSettingsStore(string? path = null)
    {
        _path = System.IO.Path.GetFullPath(path ?? DefaultPath());
    }

    public string Path => _path;

    public InspectorLayoutSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return InspectorLayoutSettings.Default;
            }

            var json = File.ReadAllText(_path);
            return (JsonSerializer.Deserialize<InspectorLayoutSettings>(
                json,
                JsonOptions)
                ?? InspectorLayoutSettings.Default).Normalize();
        }
        catch (IOException)
        {
            return InspectorLayoutSettings.Default;
        }
        catch (UnauthorizedAccessException)
        {
            return InspectorLayoutSettings.Default;
        }
        catch (JsonException)
        {
            return InspectorLayoutSettings.Default;
        }
    }

    public void Save(InspectorLayoutSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = settings.Normalize();
        var directory = System.IO.Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException(
                "The Inspector settings path has no parent directory.");
        Directory.CreateDirectory(directory);
        var temporaryPath = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(
                temporaryPath,
                JsonSerializer.Serialize(normalized, JsonOptions));
            File.Move(temporaryPath, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static string DefaultPath()
    {
        var overridePath = Environment.GetEnvironmentVariable(
            "NARRATIVE_WORKBENCH_UI_SETTINGS");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath;
        }

        return System.IO.Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "Narrative Workbench",
            "ui-layout.json");
    }
}
