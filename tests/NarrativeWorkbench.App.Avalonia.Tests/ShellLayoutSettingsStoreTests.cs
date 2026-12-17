using NarrativeWorkbench.App.Avalonia;

namespace NarrativeWorkbench.App.Avalonia.Tests;

public sealed class ShellLayoutSettingsStoreTests
{
    [Fact]
    public void MissingSettingsUseDefaults()
    {
        var path = TemporaryPath();

        var loaded = new ShellLayoutSettingsStore(path).Load();

        Assert.Equal(ShellLayoutSettings.Default, loaded);
    }

    [Fact]
    public void SettingsRoundTripWithNormalizedDimensions()
    {
        var path = TemporaryPath();
        try
        {
            var store = new ShellLayoutSettingsStore(path);

            store.Save(new ShellLayoutSettings(10d, 4_000d, double.NaN));
            var loaded = store.Load();

            Assert.Equal(220d, loaded.ExplorerWidth);
            Assert.Equal(900d, loaded.InspectorWidth);
            Assert.Equal(ShellLayoutSettings.DefaultDiagnosticsHeight, loaded.DiagnosticsHeight);
        }
        finally
        {
            DeleteTemporaryDirectory(path);
        }
    }

    [Fact]
    public void CorruptSettingsFallBackWithoutThrowing()
    {
        var path = TemporaryPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{ truncated");

            var loaded = new ShellLayoutSettingsStore(path).Load();

            Assert.Equal(ShellLayoutSettings.Default, loaded);
        }
        finally
        {
            DeleteTemporaryDirectory(path);
        }
    }

    [Fact]
    public void LegacyDefaultDimensionsUpgradeWithoutReplacingCustomValues()
    {
        var path = TemporaryPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(
                path,
                "{\"explorerWidth\":250,\"inspectorWidth\":500,\"diagnosticsHeight\":150}");

            var loaded = new ShellLayoutSettingsStore(path).Load();

            Assert.Equal(260d, loaded.ExplorerWidth);
            Assert.Equal(500d, loaded.InspectorWidth);
            Assert.Equal(ShellLayoutSettings.CurrentFormatVersion, loaded.FormatVersion);
        }
        finally
        {
            DeleteTemporaryDirectory(path);
        }
    }

    private static string TemporaryPath() => Path.Combine(
        Path.GetTempPath(),
        "NarrativeWorkbench.Avalonia.Tests",
        Guid.NewGuid().ToString("N"),
        "ui-layout.json");

    private static void DeleteTemporaryDirectory(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (directory is not null && Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
