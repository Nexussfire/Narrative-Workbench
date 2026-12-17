using System.IO;
using NarrativeWorkbench.App.Wpf;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class InspectorLayoutSettingsStoreTests
{
    [Fact]
    public void MissingSettingsUseDefaultInspectorWidth()
    {
        using var temporary = new TemporaryDirectory();
        var store = new InspectorLayoutSettingsStore(
            Path.Combine(temporary.Path, "ui-layout.json"));

        var settings = store.Load();

        Assert.Equal(
            InspectorLayoutSettings.DefaultInspectorWidth,
            settings.InspectorWidth);
        Assert.True(settings.ConfirmDraftNodeDeletion);
        Assert.True(settings.UseEnhancedGraphConnections);
        Assert.False(settings.ShowNarrativeGraphMinimap);
    }

    [Fact]
    public void DraftNodeDeleteConfirmationPreferenceRoundTrips()
    {
        using var temporary = new TemporaryDirectory();
        var store = new InspectorLayoutSettingsStore(
            Path.Combine(temporary.Path, "ui-layout.json"));

        store.Save(new InspectorLayoutSettings(
            InspectorLayoutSettings.DefaultInspectorWidth,
            ConfirmDraftNodeDeletion: false));

        Assert.False(store.Load().ConfirmDraftNodeDeletion);
    }

    [Fact]
    public void LegacySettingsKeepDeleteConfirmationEnabled()
    {
        using var temporary = new TemporaryDirectory();
        var path = Path.Combine(temporary.Path, "ui-layout.json");
        File.WriteAllText(path, "{\"inspectorWidth\":405}");

        var settings = new InspectorLayoutSettingsStore(path).Load();

        Assert.Equal(405, settings.InspectorWidth);
        Assert.True(settings.ConfirmDraftNodeDeletion);
        Assert.True(settings.UseEnhancedGraphConnections);
        Assert.False(settings.ShowNarrativeGraphMinimap);
    }

    [Fact]
    public void EnhancedGraphConnectionPreferenceRoundTrips()
    {
        using var temporary = new TemporaryDirectory();
        var store = new InspectorLayoutSettingsStore(
            Path.Combine(temporary.Path, "ui-layout.json"));

        store.Save(new InspectorLayoutSettings(
            InspectorLayoutSettings.DefaultInspectorWidth,
            UseEnhancedGraphConnections: false));

        Assert.False(store.Load().UseEnhancedGraphConnections);
    }

    [Fact]
    public void NarrativeGraphMinimapPreferenceRoundTrips()
    {
        using var temporary = new TemporaryDirectory();
        var store = new InspectorLayoutSettingsStore(
            Path.Combine(temporary.Path, "ui-layout.json"));

        store.Save(new InspectorLayoutSettings(
            InspectorLayoutSettings.DefaultInspectorWidth,
            ShowNarrativeGraphMinimap: true));

        Assert.True(store.Load().ShowNarrativeGraphMinimap);
    }

    [Fact]
    public void InspectorWidthRoundTripsAndOverwritesAtomically()
    {
        using var temporary = new TemporaryDirectory();
        var path = Path.Combine(temporary.Path, "ui-layout.json");
        var store = new InspectorLayoutSettingsStore(path);

        store.Save(new InspectorLayoutSettings(430));
        store.Save(new InspectorLayoutSettings(405));

        Assert.Equal(405, store.Load().InspectorWidth);
        Assert.Single(Directory.GetFiles(temporary.Path));
    }

    [Theory]
    [InlineData(20, InspectorLayoutSettings.MinimumInspectorWidth)]
    [InlineData(2000, InspectorLayoutSettings.MaximumInspectorWidth)]
    public void LoadedWidthIsClamped(double width, double expected)
    {
        using var temporary = new TemporaryDirectory();
        var store = new InspectorLayoutSettingsStore(
            Path.Combine(temporary.Path, "ui-layout.json"));

        store.Save(new InspectorLayoutSettings(width));

        Assert.Equal(expected, store.Load().InspectorWidth);
    }

    [Fact]
    public void CorruptSettingsFallBackToDefault()
    {
        using var temporary = new TemporaryDirectory();
        var path = Path.Combine(temporary.Path, "ui-layout.json");
        File.WriteAllText(path, "{not-json");
        var store = new InspectorLayoutSettingsStore(path);

        Assert.Equal(
            InspectorLayoutSettings.DefaultInspectorWidth,
            store.Load().InspectorWidth);
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "NarrativeWorkbench.Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                foreach (var file in Directory.GetFiles(Path))
                {
                    File.Delete(file);
                }
                Directory.Delete(Path);
            }
        }
    }
}
