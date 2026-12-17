using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.App.Wpf;

public partial class ActorSearchWindow : Window
{
    private readonly SkyrimActorSearchLoadResult _loadResult;
    private readonly Func<SkyrimActorSearchRecord, string>? _sourceContext;

    public ActorSearchWindow(
        SkyrimActorSearchLoadResult loadResult,
        Func<SkyrimActorSearchRecord, string>? sourceContext = null)
    {
        ArgumentNullException.ThrowIfNull(loadResult);
        InitializeComponent();
        _loadResult = loadResult;
        _sourceContext = sourceContext;
        SourceComboBox.ItemsSource = new[] { "All sources" }
            .Concat(loadResult.LoadedPlugins)
            .ToArray();
        SourceComboBox.SelectedIndex = 0;
        KindComboBox.ItemsSource = new[]
        {
            "All actor records",
            "Actor bases",
            "Placed references",
        };
        KindComboBox.SelectedIndex = 0;
        DiagnosticsTextBlock.Text = loadResult.Diagnostics.Count == 0
            ? "No actor-index diagnostics."
            : string.Join(Environment.NewLine, loadResult.Diagnostics.Select(
                value => $"{value.Severity}: {value.Message}"));
        ApplyFilter();
    }

    public SkyrimActorSearchSelection? Selection { get; private set; }

    private void Filter_Changed(object sender, RoutedEventArgs e) =>
        ApplyFilter();

    private void ApplyFilter()
    {
        if (!IsInitialized || _loadResult is null)
        {
            return;
        }
        var source = SourceComboBox.SelectedIndex > 0
            ? SourceComboBox.SelectedItem as string
            : null;
        var kind = KindComboBox.SelectedIndex switch
        {
            1 => NwrefActorRecordKind.ActorBase,
            2 => NwrefActorRecordKind.PlacedReference,
            _ => (NwrefActorRecordKind?)null,
        };
        var results = _loadResult.Index.Search(new SkyrimActorSearchQuery(
            SearchTextBox.Text,
            source,
            RecordKind: kind,
            UniqueOnly: UniqueOnlyCheckBox.IsChecked == true,
            HasPlacedReference: PlacedOnlyCheckBox.IsChecked == true
                ? true
                : null));
        ActorDataGrid.ItemsSource = results;
        SummaryTextBlock.Text = $"{results.Count:N0} of "
            + $"{_loadResult.Index.Records.Count:N0} actors | "
            + $"{_loadResult.LoadedPlugins.Count:N0} caches | "
            + $"{_loadResult.LoadTime.TotalMilliseconds:N0} ms | "
            + $"estimated {_loadResult.EstimatedMemoryBytes / 1024d:N0} KiB";
    }

    private void ActorDataGrid_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        var record = ActorDataGrid.SelectedItem as SkyrimActorSearchRecord;
        SelectButton.IsEnabled = record is not null;
        DetailsTextBlock.Text = record is null
            ? "Select an actor to inspect its cached identity metadata."
            : FormatDetails(record);
    }

    private void ActorDataGrid_MouseDoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        if (ActorDataGrid.SelectedItem is SkyrimActorSearchRecord)
        {
            CompleteSelection();
        }
    }

    private void Select_Click(object sender, RoutedEventArgs e) =>
        CompleteSelection();

    private void CompleteSelection()
    {
        if (ActorDataGrid.SelectedItem is not SkyrimActorSearchRecord record)
        {
            return;
        }
        Selection = record.ToSelection();
        DialogResult = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private string FormatDetails(SkyrimActorSearchRecord record) =>
        $"{record.DisplayName}{Environment.NewLine}"
        + $"Editor ID: {record.EditorId ?? "(absent)"}{Environment.NewLine}"
        + $"Source identity: {record.SourceIdentity}{Environment.NewLine}"
        + $"Source plugin: {record.SourcePlugin}{Environment.NewLine}"
        + $"Scope: {NarrativeFlowDisplayText.Label(record.SourceScope)}{Environment.NewLine}"
        + $"Representation: {NarrativeFlowDisplayText.Label(record.Representation)}{Environment.NewLine}"
        + $"Record kind: {NarrativeFlowDisplayText.Label(record.RecordKind)}{Environment.NewLine}"
        + $"Uniqueness: {NarrativeFlowDisplayText.Label(record.UniquenessState)}{Environment.NewLine}"
        + $"Actor base: {record.ActorBaseIdentity ?? "(unresolved)"}{Environment.NewLine}"
        + $"Race: {record.RaceDisplayName ?? record.RaceIdentity ?? "(absent)"}{Environment.NewLine}"
        + $"Voice type: {record.VoiceTypeDisplayName ?? record.VoiceTypeIdentity ?? "(absent)"}{Environment.NewLine}"
        + $"Confirmed placed references: {record.PlacedReferenceCount:N0}"
        + (record.RequiresReferenceChoice
            ? Environment.NewLine + "Multiple placements exist; no primary reference is inferred."
            : string.Empty)
        + Environment.NewLine + Environment.NewLine
        + (_sourceContext?.Invoke(record)
            ?? "Selecting this actor creates a draft-owned participant relationship; the source actor remains immutable.");
}
