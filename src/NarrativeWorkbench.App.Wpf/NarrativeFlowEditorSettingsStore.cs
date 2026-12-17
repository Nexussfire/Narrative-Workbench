using System.IO;
using System.Text.Json;

namespace NarrativeWorkbench.App.Wpf;

public sealed record NarrativeFlowEditorSettings(bool IsGuideExpanded = true)
{
    public static NarrativeFlowEditorSettings Default { get; } = new();
}

public sealed class NarrativeFlowEditorSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private readonly string _path;

    public NarrativeFlowEditorSettingsStore(string? path = null)
    {
        _path = System.IO.Path.GetFullPath(path ?? DefaultPath());
    }

    public string Path => _path;

    public NarrativeFlowEditorSettings Load()
    {
        try
        {
            if (!File.Exists(_path)) return NarrativeFlowEditorSettings.Default;
            return JsonSerializer.Deserialize<NarrativeFlowEditorSettings>(
                File.ReadAllText(_path), JsonOptions)
                ?? NarrativeFlowEditorSettings.Default;
        }
        catch (IOException)
        {
            return NarrativeFlowEditorSettings.Default;
        }
        catch (UnauthorizedAccessException)
        {
            return NarrativeFlowEditorSettings.Default;
        }
        catch (JsonException)
        {
            return NarrativeFlowEditorSettings.Default;
        }
    }

    public void Save(NarrativeFlowEditorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var directory = System.IO.Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("The Narrative Flow settings path has no parent directory.");
        Directory.CreateDirectory(directory);
        var temporaryPath = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temporaryPath, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static string DefaultPath() => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Narrative Workbench",
        "narrative-flow-ui.json");
}
