using System.Windows;
using System.Windows.Controls;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf;

public partial class NarrativeNodeDetailsView : UserControl
{
    public NarrativeNodeDetailsView() => InitializeComponent();

    private void InspectorValidationIssue_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is Button { Tag: AuthoringValidationIssue issue })
        {
            NarrativeGraphInspectorView.FindOwner(this)?
                .OpenValidationIssue(issue);
        }
    }
}
