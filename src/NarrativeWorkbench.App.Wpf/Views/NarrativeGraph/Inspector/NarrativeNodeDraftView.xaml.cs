using System.Windows;
using System.Windows.Controls;

namespace NarrativeWorkbench.App.Wpf;

public partial class NarrativeNodeDraftView : UserControl
{
    public NarrativeNodeDraftView() => InitializeComponent();

    private NarrativeGraphInspectorView? Inspector =>
        NarrativeGraphInspectorView.FindOwner(this);

    private void DialogueMenuChoice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement
            { DataContext: NarrativeGraphMenuChoiceViewData choice })
        {
            Inspector?.Request(
                NarrativeGraphInspectorActionKind.SelectDialogueMenuChoice,
                choice: choice);
            e.Handled = true;
        }
    }

    private void DeleteDraftConnection_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is Button { Tag: string connectionId })
        {
            Inspector?.Request(
                NarrativeGraphInspectorActionKind.DeleteDraftConnection,
                connectionId: connectionId);
        }
    }

    private void InspectorValidationIssue_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is Button
            { Tag: NarrativeWorkbench.Authoring.AuthoringValidationIssue issue })
        {
            Inspector?.OpenValidationIssue(issue);
        }
    }
}
