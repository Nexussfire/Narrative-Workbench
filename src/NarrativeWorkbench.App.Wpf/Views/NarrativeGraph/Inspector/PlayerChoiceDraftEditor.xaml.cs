using System.Windows;
using System.Windows.Controls;

namespace NarrativeWorkbench.App.Wpf;

public partial class PlayerChoiceDraftEditor : UserControl
{
    public PlayerChoiceDraftEditor() => InitializeComponent();

    private NarrativeGraphInspectorView? Inspector =>
        NarrativeGraphInspectorView.FindOwner(this);

    private void MoveSelectedChoiceUp_Click(object sender, RoutedEventArgs e) =>
        Inspector?.Request(
            NarrativeGraphInspectorActionKind.MoveSelectedChoiceUp);

    private void MoveSelectedChoiceDown_Click(object sender, RoutedEventArgs e) =>
        Inspector?.Request(
            NarrativeGraphInspectorActionKind.MoveSelectedChoiceDown);
}
