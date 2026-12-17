using System.Text.Json;

namespace NarrativeWorkbench.App.Avalonia;

public sealed record ShellLayoutSettings(
    double ExplorerWidth,
    double InspectorWidth,
    double DiagnosticsHeight,
    int FormatVersion = 0)
{
    public const int CurrentFormatVersion = 2;
    public const double DefaultExplorerWidth = 260d;
    public const double DefaultInspectorWidth = 420d;
    public const double DefaultDiagnosticsHeight = 150d;
    private const double LegacyDefaultExplorerWidth = 250d;
    private const double LegacyDefaultInspectorWidth = 360d;

    public static ShellLayoutSettings Default { get; } = new(
        DefaultExplorerWidth,
        DefaultInspectorWidth,
        DefaultDiagnosticsHeight,
        CurrentFormatVersion);

    public ShellLayoutSettings Upgrade()
    {
        if (FormatVersion >= CurrentFormatVersion)
        {
            return this;
        }

        return this with
        {
            ExplorerWidth = Math.Abs(ExplorerWidth - LegacyDefaultExplorerWidth) < 0.01
                ? DefaultExplorerWidth
                : ExplorerWidth,
            InspectorWidth = Math.Abs(InspectorWidth - LegacyDefaultInspectorWidth) < 0.01
                ? DefaultInspectorWidth
                : InspectorWidth,
            FormatVersion = CurrentFormatVersion,
        };
    }

    public ShellLayoutSettings Normalize() => new(
        NormalizeDimension(ExplorerWidth, DefaultExplorerWidth, 220d, 520d),
        NormalizeDimension(InspectorWidth, DefaultInspectorWidth, 280d, 900d),
        NormalizeDimension(DiagnosticsHeight, DefaultDiagnosticsHeight, 80d, 500d),
        CurrentFormatVersion);

    private static double NormalizeDimension(
        double value,
        double fallback,
        double minimum,
        double maximum) =>
        Math.Clamp(double.IsFinite(value) ? value : fallback, minimum, maximum);
}

public sealed class ShellLayoutSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private readonly string _path;

    public ShellLayoutSettingsStore(string? path = null)
    {
        _path = System.IO.Path.GetFullPath(path ?? DefaultPath());
    }

    public string Path => _path;

    public ShellLayoutSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return ShellLayoutSettings.Default;
            }

            var settings = JsonSerializer.Deserialize<ShellLayoutSettings>(
                File.ReadAllText(_path),
                JsonOptions);
            return (settings ?? ShellLayoutSettings.Default).Upgrade().Normalize();
        }
        catch (IOException)
        {
            return ShellLayoutSettings.Default;
        }
        catch (UnauthorizedAccessException)
        {
            return ShellLayoutSettings.Default;
        }
        catch (JsonException)
        {
            return ShellLayoutSettings.Default;
        }
    }

    public void Save(ShellLayoutSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var directory = System.IO.Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("The UI settings path has no parent directory.");
        Directory.CreateDirectory(directory);
        var temporaryPath = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(
                temporaryPath,
                JsonSerializer.Serialize(settings.Normalize(), JsonOptions));
            File.Move(temporaryPath, _path, overwrite: true);
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException)
        {
            // UI settings cleanup is best effort.
        }
    }

    private static string DefaultPath()
    {
        var overridePath = Environment.GetEnvironmentVariable(
            "NARRATIVE_WORKBENCH_AVALONIA_UI_SETTINGS");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath;
        }

        return System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Narrative Workbench",
            "Avalonia",
            "ui-layout.json");
    }
}
