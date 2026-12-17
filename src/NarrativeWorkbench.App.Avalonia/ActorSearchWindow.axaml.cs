using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NarrativeWorkbench.App.Avalonia;

public sealed partial class ActorSearchWindow : Window
{
    public event EventHandler<string>? HighlightRequested;

    public ActorSearchWindow() => InitializeComponent();

    private void HighlightClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ActorSearchViewModel { SelectedActor: { } actor })
        {
            HighlightRequested?.Invoke(this, actor.SourceIdentity);
        }
    }

    private void CloseClicked(object? sender, RoutedEventArgs e) => Close();
}
