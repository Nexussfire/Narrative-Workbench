using System.Collections;
using System.Windows;
using System.Windows.Controls;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public partial class DiagnosticsWindow : Window
{
    public DiagnosticsWindow()
    {
        InitializeComponent();
    }

    public event EventHandler? DockRequested;

    public event EventHandler<DiagnosticSelectedEventArgs>? DiagnosticSelected;

    public void SetDiagnostics(IEnumerable diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        DiagnosticsListBox.ItemsSource = diagnostics;
    }

    private void DockButton_Click(object sender, RoutedEventArgs e)
    {
        DockRequested?.Invoke(this, EventArgs.Empty);
    }

    private void DiagnosticsListBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (DiagnosticsListBox.SelectedItem is QuestReadDiagnostic diagnostic)
        {
            DiagnosticSelected?.Invoke(
                this,
                new DiagnosticSelectedEventArgs(diagnostic));
        }
    }
}

public sealed class DiagnosticSelectedEventArgs : EventArgs
{
    public DiagnosticSelectedEventArgs(QuestReadDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        Diagnostic = diagnostic;
    }

    public QuestReadDiagnostic Diagnostic { get; }
}
