using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace NarrativeWorkbench.ReferenceBuilder.Avalonia;

internal sealed class OverwriteConfirmationWindow : Window
{
    public OverwriteConfirmationWindow(string outputPath)
    {
        Title = "Confirm overwrite";
        Width = 520;
        Height = 180;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var replace = new Button { Content = "Replace" };
        var cancel = new Button { Content = "Cancel" };
        replace.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);
        Content = new StackPanel
        {
            Margin = new Thickness(14),
            Spacing = 14,
            Children =
            {
                new TextBlock
                {
                    Text = $"Replace the existing cache?{Environment.NewLine}{outputPath}",
                    TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { cancel, replace },
                },
            },
        };
    }
}
