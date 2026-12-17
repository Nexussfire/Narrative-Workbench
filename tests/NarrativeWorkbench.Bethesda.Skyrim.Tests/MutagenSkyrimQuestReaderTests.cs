using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class MutagenSkyrimQuestReaderTests
{
    private readonly MutagenSkyrimQuestReader _reader = new();

    [Fact]
    public async Task MissingPluginReturnsContextualDiagnostic()
    {
        var pluginPath = Path.Combine(
            Path.GetTempPath(),
            $"{Guid.NewGuid():N}.esp");
        var request = new SkyrimPluginReadRequest(
            pluginPath,
            Path.GetTempPath());

        var result = await _reader.ReadQuestsAsync(request);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(QuestReadDiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("does not exist", diagnostic.Message);
        Assert.Equal(Path.GetFullPath(pluginPath), diagnostic.SourceContext);
    }

    [Fact]
    public async Task MissingDataDirectoryReturnsContextualDiagnostic()
    {
        var pluginPath = Path.Combine(
            Path.GetTempPath(),
            $"{Guid.NewGuid():N}.esp");
        await File.WriteAllBytesAsync(pluginPath, []);

        try
        {
            var dataDirectory = Path.Combine(
                Path.GetTempPath(),
                Guid.NewGuid().ToString("N"));
            var request = new SkyrimPluginReadRequest(
                pluginPath,
                dataDirectory);

            var result = await _reader.ReadQuestsAsync(request);

            var diagnostic = Assert.Single(result.Diagnostics);
            Assert.Equal(QuestReadDiagnosticSeverity.Error, diagnostic.Severity);
            Assert.Contains("Data directory does not exist", diagnostic.Message);
            Assert.Equal(
                Path.GetFullPath(dataDirectory),
                diagnostic.SourceContext);
        }
        finally
        {
            File.Delete(pluginPath);
        }
    }

    [Fact]
    public async Task PreCanceledReadIsCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var request = new SkyrimPluginReadRequest("plugin.esp", "Data");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _reader.ReadQuestsAsync(request, cancellation.Token));
    }
}
