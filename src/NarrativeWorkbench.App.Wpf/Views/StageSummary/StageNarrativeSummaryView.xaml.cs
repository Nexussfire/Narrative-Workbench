using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public enum StageNarrativeSummaryDisplayMode
{
    Compact,
    Full,
}

public sealed class QuestStageFocusChangedEventArgs(int? stageNumber) : EventArgs
{
    public int? StageNumber { get; } = stageNumber;
}

public sealed class StageNarrativeItemActivatedEventArgs(StageNarrativeItem item) : EventArgs
{
    public StageNarrativeItem Item { get; } = item;
}

public partial class StageNarrativeSummaryView : UserControl
{
    public static readonly DependencyProperty DisplayModeProperty =
        DependencyProperty.Register(
            nameof(DisplayMode),
            typeof(StageNarrativeSummaryDisplayMode),
            typeof(StageNarrativeSummaryView),
            new PropertyMetadata(StageNarrativeSummaryDisplayMode.Full));

    public StageNarrativeSummaryView() => InitializeComponent();

    public StageNarrativeSummaryDisplayMode DisplayMode
    {
        get => (StageNarrativeSummaryDisplayMode)GetValue(DisplayModeProperty);
        set => SetValue(DisplayModeProperty, value);
    }

    public event EventHandler<QuestStageFocusChangedEventArgs>? StageFocusChanged;

    public event EventHandler<StageNarrativeItemActivatedEventArgs>? ItemActivated;

    public void ResetListScrollPositions()
    {
        foreach (var list in new[]
        {
            CompactEntriesList,
            CompactActiveList,
            CompactRelatedList,
            CompactOutcomesList,
            FullEntriesList,
            FullActiveList,
            FullRelatedList,
            FullOutcomesList,
        })
        {
            if (list.Items.Count > 0)
                list.ScrollIntoView(list.Items[0]);
        }
    }

    private void QuestStageFocus_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedItem: QuestStageFocusOption option })
        {
            StageFocusChanged?.Invoke(
                this,
                new QuestStageFocusChangedEventArgs(option.StageNumber));
        }
    }

    private void StageNarrativeItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBox { SelectedItem: StageNarrativeItem item })
        {
            ItemActivated?.Invoke(
                this,
                new StageNarrativeItemActivatedEventArgs(item));
            e.Handled = true;
        }
    }
}
