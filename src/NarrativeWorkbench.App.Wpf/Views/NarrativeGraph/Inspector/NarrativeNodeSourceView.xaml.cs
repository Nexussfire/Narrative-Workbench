using System.Windows;
using System.Windows.Controls;

namespace NarrativeWorkbench.App.Wpf;

public partial class NarrativeNodeSourceView : UserControl
{
    public NarrativeNodeSourceView() => InitializeComponent();

    private void OpenSelectedTopicInfo_Click(
        object sender,
        RoutedEventArgs e) =>
        NarrativeGraphInspectorView.FindOwner(this)?.Request(
            NarrativeGraphInspectorActionKind.OpenSelectedTopicInfo);

    internal void OpenSection(InspectorSourceSectionKind section)
    {
        var expander = section switch
        {
            InspectorSourceSectionKind.SourceRecords =>
                InspectorSourceRecordsSection,
            InspectorSourceSectionKind.RawContext =>
                InspectorRawContextSection,
            InspectorSourceSectionKind.RawConditionData =>
                InspectorRawConditionSection,
            InspectorSourceSectionKind.ScriptsOrFragments =>
                InspectorScriptsSection,
            _ => InspectorDiagnosticsSection,
        };
        expander.IsExpanded = true;
        expander.BringIntoView();
    }
}
