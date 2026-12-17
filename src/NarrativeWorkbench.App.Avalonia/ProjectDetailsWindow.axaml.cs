using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NarrativeWorkbench.App.Avalonia;

public sealed partial class ProjectDetailsWindow : Window
{
    public ProjectDetailsWindow() => InitializeComponent();

    private void CloseClicked(object? sender, RoutedEventArgs e) => Close();
}
