using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NarrativeWorkbench.App.Avalonia;

public sealed partial class DiagnosticsWindow : Window
{
    public DiagnosticsWindow() => InitializeComponent();

    public event EventHandler? DockRequested;

    private void DockClicked(object? sender, RoutedEventArgs e)
    {
        DockRequested?.Invoke(this, EventArgs.Empty);
        Close();
    }
}
