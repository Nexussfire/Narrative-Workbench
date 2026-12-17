using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace NarrativeWorkbench.ReferenceBuilder.Avalonia;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private ReferenceBuilderViewModel? ViewModel =>
        DataContext as ReferenceBuilderViewModel;

    private async void BrowseSourceClicked(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Skyrim Special Edition plugin",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Skyrim plugins")
                {
                    Patterns = ["*.esm", "*.esp", "*.esl"],
                },
            ],
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            ViewModel?.SetSourcePath(path);
        }
    }

    private async void BrowseOutputClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save NWREF identity cache",
            SuggestedFileName = Path.GetFileName(viewModel.OutputPath),
            DefaultExtension = "nwref",
            FileTypeChoices =
            [
                new FilePickerFileType("Narrative Workbench reference")
                {
                    Patterns = ["*.nwref"],
                },
            ],
        });
        var path = file?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            viewModel.OutputPath = path;
        }
    }

    private async void BuildClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        if (File.Exists(viewModel.OutputPath))
        {
            var confirmation = new OverwriteConfirmationWindow(viewModel.OutputPath);
            if (!await confirmation.ShowDialog<bool>(this))
            {
                return;
            }
        }

        await viewModel.BuildAsync();
    }

    private void CancelClicked(object? sender, RoutedEventArgs e) =>
        ViewModel?.Cancel();
}
