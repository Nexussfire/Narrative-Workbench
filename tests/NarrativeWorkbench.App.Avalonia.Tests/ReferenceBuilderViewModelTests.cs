using NarrativeWorkbench.ReferenceBuilder;
using NarrativeWorkbench.ReferenceBuilder.Avalonia;

namespace NarrativeWorkbench.App.Avalonia.Tests;

public sealed class ReferenceBuilderViewModelTests
{
    [Fact]
    public void SelectingSourceProposesNwrefOutputName()
    {
        var viewModel = new ReferenceBuilderViewModel(
            new ReferenceBuildService());

        viewModel.SetSourcePath(Path.Combine("plugins", "Example.esl"));

        Assert.EndsWith("Example.esl.nwref", viewModel.OutputPath);
        Assert.Equal(Path.Combine("plugins", "Example.esl"), viewModel.SourcePath);
    }

    [Fact]
    public async Task InvalidSourceIsReportedWithoutLeavingRunningState()
    {
        var viewModel = new ReferenceBuilderViewModel(
            new ReferenceBuildService())
        {
            SourcePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".esp"),
            OutputPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".nwref"),
        };

        await viewModel.BuildAsync();

        Assert.False(viewModel.IsRunning);
        Assert.Equal("Build failed", viewModel.Status);
        Assert.Contains("does not exist", viewModel.Diagnostics, StringComparison.OrdinalIgnoreCase);
    }
}
