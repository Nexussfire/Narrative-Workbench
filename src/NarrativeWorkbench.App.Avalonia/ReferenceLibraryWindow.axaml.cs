using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace NarrativeWorkbench.App.Avalonia;

public sealed partial class ReferenceLibraryWindow : Window
{
    public ReferenceLibraryWindow()
    {
        InitializeComponent();
    }

    private async void RefreshClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkbenchShellViewModel shell)
        {
            await shell.RefreshReferenceLibraryAsync();
        }
    }

    private async void OpenFolderClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not WorkbenchShellViewModel shell)
        {
            return;
        }

        Directory.CreateDirectory(shell.ReferenceLibraryPath);
        var opened = await Launcher.LaunchDirectoryInfoAsync(
            new DirectoryInfo(shell.ReferenceLibraryPath));
        if (!opened)
        {
            shell.Status = $"The platform could not open {shell.ReferenceLibraryPath}.";
        }
    }
}
