using System.IO;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class GameReferenceProfileSettingsStoreTests
{
    [Fact]
    public async Task SettingsRoundTripWithoutUsingCurrentDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"nw-profile-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "profile.json");
        try
        {
            var store = new GameReferenceProfileSettingsStore(path);
            var expected = new GameReferenceProfileSettings(
                Path.Combine(directory, "Data"),
                DateTimeOffset.Parse("2026-08-03T12:00:00Z"),
                true);

            await store.SaveAsync(expected);

            Assert.Equal(expected, store.Load());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    [Fact]
    public void CorruptSettingsFallBackSafely()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"nw-profile-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "not json");

            var result = new GameReferenceProfileSettingsStore(path).Load();

            Assert.False(result.SetupCompleted);
            Assert.Null(result.DataDirectory);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
