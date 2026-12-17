using System.IO;
using System.Windows;
using System.Windows.Controls;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public partial class ActorSourceContextWindow : Window
{
    private readonly ISkyrimActorSourceContextLoader _loader;
    private readonly SkyrimActorSourceContextRequest _request;
    private CancellationTokenSource? _cancellation;
    private IReadOnlyList<ActorSourceDiagnosticViewData> _resultDiagnostics = [];

    public ActorSourceContextWindow(
        ISkyrimActorSourceContextLoader loader,
        SkyrimActorSourceContextRequest request)
    {
        _loader = loader ?? throw new ArgumentNullException(nameof(loader));
        _request = request ?? throw new ArgumentNullException(nameof(request));
        InitializeComponent();
        ActorIdentityTextBlock.Text =
            $"{request.ActorDisplayName} | {request.ActorIdentity} | "
            + Path.GetFileName(request.SourcePluginPath);
    }

    public SkyrimActorSourceContextResult? Result { get; private set; }

    private async void Load_Click(object sender, RoutedEventArgs e)
    {
        LoadButton.IsEnabled = false;
        CancelLoadButton.IsEnabled = true;
        UseParticipantButton.IsEnabled = false;
        LoadProgressBar.IsIndeterminate = true;
        _cancellation = new CancellationTokenSource();
        try
        {
            var progress = new Progress<SkyrimActorSourceContextProgress>(value =>
            {
                StatusTextBlock.Text = value.CurrentQuest is null
                    ? value.Phase
                    : $"{value.Phase}: {value.CurrentQuest}";
                CountTextBlock.Text =
                    $"{value.QuestsScanned:N0} / {value.TotalQuests:N0} quests | {value.RelevantQuestCount:N0} relevant";
                if (value.TotalQuests > 0)
                {
                    LoadProgressBar.IsIndeterminate = false;
                    LoadProgressBar.Maximum = value.TotalQuests;
                    LoadProgressBar.Value = value.QuestsScanned;
                }
            });
            Result = await _loader.LoadAsync(
                _request,
                progress,
                _cancellation.Token);
            ShowResult(Result);
        }
        catch (OperationCanceledException)
        {
            StatusTextBlock.Text = "Source-context loading cancelled.";
        }
        catch (Exception exception)
        {
            StatusTextBlock.Text = "Source-context loading failed.";
            MessageBox.Show(
                this,
                exception.Message,
                "Participant Source Context",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            LoadProgressBar.IsIndeterminate = false;
            LoadButton.IsEnabled = true;
            CancelLoadButton.IsEnabled = false;
        }
    }

    private void ShowResult(SkyrimActorSourceContextResult result)
    {
        var quests = result.Quests
            .Select(value => new ActorSourceQuestViewData(value))
            .ToArray();
        QuestListBox.ItemsSource = quests;
        _resultDiagnostics = result.Diagnostics
            .Select(value => new ActorSourceDiagnosticViewData(value))
            .ToArray();
        DiagnosticsListBox.ItemsSource = _resultDiagnostics;
        ResultsPanel.Visibility = Visibility.Visible;
        ConsentPanel.Visibility = Visibility.Collapsed;
        StatusTextBlock.Text = result.Diagnostics.Any(value =>
                value.Severity == QuestReadDiagnosticSeverity.Error)
            ? "Source context could not be loaded."
            : result.WasCacheHit
                ? "Source context loaded from the current session cache."
                : $"Source context loaded in {result.Elapsed.TotalSeconds:N1} seconds.";
        CountTextBlock.Text =
            $"{result.QuestsScanned:N0} quests inspected | {result.Quests.Count:N0} relevant";
        UseParticipantButton.IsEnabled = !result.Diagnostics.Any(value =>
            value.Severity == QuestReadDiagnosticSeverity.Error);
        if (quests.Length > 0)
        {
            QuestListBox.SelectedIndex = 0;
        }
    }

    private void QuestListBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        DataContext = QuestListBox.SelectedItem;
        if (QuestListBox.SelectedItem is not ActorSourceQuestViewData selected)
        {
            DiagnosticsListBox.ItemsSource = _resultDiagnostics;
            return;
        }

        var context = selected.Context;
        var selectedDiagnostics = context.AssociationEvidence.Select(value =>
                new ActorSourceDiagnosticViewData(new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Information,
                    "Actor relationship evidence: " + value,
                    context.Quest.SourceIdentifier)))
            .Concat(context.Topology.Completeness.Limitations.Select(value =>
                new ActorSourceDiagnosticViewData(new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    value,
                    context.Quest.SourceIdentifier))))
            .Concat(context.Topology.Diagnostics.Select(value =>
                new ActorSourceDiagnosticViewData(value)))
            .Concat(context.NarrativeProjection.Diagnostics.Select(value =>
                new ActorSourceDiagnosticViewData(new QuestReadDiagnostic(
                    value.Severity,
                    value.Message,
                    value.NodeIdentifier))))
            .ToArray();
        DiagnosticsListBox.ItemsSource = _resultDiagnostics
            .Concat(selectedDiagnostics)
            .ToArray();
    }

    private void CancelLoad_Click(object sender, RoutedEventArgs e) =>
        _cancellation?.Cancel();

    private void UseParticipant_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}

public sealed class ActorSourceQuestViewData
{
    public ActorSourceQuestViewData(SkyrimActorSourceQuestContext context)
    {
        Context = context;
        DialogueRoots = ActorSourceDialogueTreeBuilder.Build(
            context.NarrativeProjection);
    }

    public SkyrimActorSourceQuestContext Context { get; }

    public string DisplayLabel =>
        Context.Quest.EditorId
        ?? Context.Quest.DisplayName
        ?? Context.Quest.SourceIdentifier;

    public IReadOnlyList<ActorSourceDialogueTreeItem> DialogueRoots { get; }
}

public sealed record ActorSourceDiagnosticViewData(QuestReadDiagnostic Diagnostic)
{
    public string Display =>
        $"{Diagnostic.Severity}: {Diagnostic.Message}"
        + (Diagnostic.SourceContext is null
            ? string.Empty
            : $" [{Diagnostic.SourceContext}]");
}
