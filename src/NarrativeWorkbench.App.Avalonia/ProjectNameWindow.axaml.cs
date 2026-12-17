using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NarrativeWorkbench.App.Avalonia;

public sealed partial class ProjectNameWindow : Window
{
    public ProjectNameWindow() => InitializeComponent();

    public string ProposedName
    {
        set => ProjectNameTextBox.Text = value;
    }

    private void CancelClicked(object? sender, RoutedEventArgs e) => Close(null);

    private void ImportClicked(object? sender, RoutedEventArgs e)
    {
        var value = ProjectNameTextBox.Text?.Trim();
        if (!string.IsNullOrWhiteSpace(value))
        {
            Close(value);
        }
    }
}
