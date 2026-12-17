using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using NarrativeWorkbench.ReferenceBuilder;

namespace NarrativeWorkbench.ReferenceBuilder.Wpf;

public partial class MainWindow : Window
{
    private readonly ReferenceBuildService _buildService = new();
    private readonly DispatcherTimer _elapsedTimer;
    private CancellationTokenSource? _cancellation;
    private Stopwatch? _stopwatch;

    public MainWindow(
        string? initialSourcePath = null,
        string? initialOutputPath = null)
    {
        InitializeComponent();
        SourcePathTextBox.Text = initialSourcePath ?? string.Empty;
        OutputPathTextBox.Text = initialOutputPath
            ?? (string.IsNullOrWhiteSpace(initialSourcePath)
                ? string.Empty
                : Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.MyDocuments),
                    Path.GetFileName(initialSourcePath) + ".nwref"));
        _elapsedTimer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(250),
            DispatcherPriority.Background,
            (_, _) => UpdateElapsed(),
            Dispatcher);
        _elapsedTimer.Stop();
    }

    private void BrowseSource_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Skyrim Special Edition plugin",
            Filter = "Bethesda plugins (*.esm;*.esp;*.esl)|*.esm;*.esp;*.esl",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        SourcePathTextBox.Text = dialog.FileName;
        var documents = Environment.GetFolderPath(
            Environment.SpecialFolder.MyDocuments);
        OutputPathTextBox.Text = Path.Combine(
            documents,
            Path.GetFileName(dialog.FileName) + ".nwref");
    }

    private void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var proposed = OutputPathTextBox.Text.Trim();
        var dialog = new SaveFileDialog
        {
            Title = "Save NWREF identity cache",
            Filter = "Narrative Workbench reference (*.nwref)|*.nwref",
            DefaultExt = ".nwref",
            AddExtension = true,
            FileName = string.IsNullOrWhiteSpace(proposed)
                ? "plugin.nwref"
                : Path.GetFileName(proposed),
            InitialDirectory = string.IsNullOrWhiteSpace(proposed)
                ? null
                : Path.GetDirectoryName(proposed),
        };
        if (dialog.ShowDialog(this) == true)
        {
            OutputPathTextBox.Text = dialog.FileName;
        }
    }

    private async void Build_Click(object sender, RoutedEventArgs e)
    {
        var outputPath = OutputPathTextBox.Text.Trim();
        if (File.Exists(outputPath))
        {
            var overwrite = MessageBox.Show(
                this,
                $"Replace the existing cache?{Environment.NewLine}{outputPath}",
                "Confirm overwrite",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (overwrite != MessageBoxResult.Yes)
            {
                return;
            }
        }

        SetRunning(true);
        DiagnosticsTextBox.Clear();
        _cancellation = new CancellationTokenSource();
        _stopwatch = Stopwatch.StartNew();
        _elapsedTimer.Start();
        var progress = new Progress<ReferenceBuildProgress>(UpdateProgress);

        try
        {
            var result = await _buildService.BuildAsync(
                new ReferenceBuildRequest(
                    SourcePathTextBox.Text,
                    outputPath),
                progress,
                _cancellation.Token);
            AppendSuccess(result);
            BuildProgressBar.IsIndeterminate = false;
            BuildProgressBar.Value = 100;
            StatusTextBlock.Text = "Reference cache created and verified";
        }
        catch (OperationCanceledException)
        {
            StatusTextBlock.Text = "Build cancelled";
            AppendDiagnostic("Cancelled. No output cache was committed.");
        }
        catch (Exception exception)
        {
            StatusTextBlock.Text = "Build failed";
            AppendDiagnostic(exception.ToString());
            MessageBox.Show(
                this,
                exception.Message,
                "Reference build failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _stopwatch?.Stop();
            _elapsedTimer.Stop();
            UpdateElapsed();
            _cancellation?.Dispose();
            _cancellation = null;
            SetRunning(false);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cancellation?.Cancel();
        StatusTextBlock.Text = "Cancelling...";
    }

    private void UpdateProgress(ReferenceBuildProgress progress)
    {
        StatusTextBlock.Text = progress.CurrentRecordType is null
            ? progress.Phase
            : $"{progress.Phase}: {progress.CurrentRecordType}";
        RecordCountTextBlock.Text =
            $"Records scanned: {progress.RecordsScanned:N0}"
            + $"  |  Identities: {progress.IdentitiesWritten:N0}"
            + $"  |  Actors: {progress.ActorBaseCount:N0}"
            + $"  |  References: {progress.PlacedReferenceCount:N0}";
    }

    private void SetRunning(bool running)
    {
        BuildButton.IsEnabled = !running;
        CancelButton.IsEnabled = running;
        SourcePathTextBox.IsEnabled = !running;
        OutputPathTextBox.IsEnabled = !running;
        BuildProgressBar.IsIndeterminate = running;
        if (running)
        {
            BuildProgressBar.Value = 0;
        }
    }

    private void UpdateElapsed()
    {
        ElapsedTextBlock.Text =
            $"Elapsed: {(_stopwatch?.Elapsed ?? TimeSpan.Zero):hh\\:mm\\:ss}";
    }

    private void AppendSuccess(ReferenceBuildResult result)
    {
        var ratio = result.CompressionRatio * 100;
        AppendDiagnostic("Build completed and reopened successfully.");
        AppendDiagnostic($"Source: {result.SourcePluginPath}");
        AppendDiagnostic($"Output: {result.OutputPath}");
        AppendDiagnostic($"Source size: {result.SourceFileSize:N0} bytes");
        AppendDiagnostic($"Output size: {result.OutputFileSize:N0} bytes");
        AppendDiagnostic($"Identity count: {result.IdentityCount:N0}");
        AppendDiagnostic($"Actor-base count: {result.ActorBaseCount:N0}");
        AppendDiagnostic(
            $"Placed-reference count: {result.PlacedReferenceCount:N0}");
        AppendDiagnostic(
            $"Confirmed unique actors: {result.UniqueActorCount:N0}");
        AppendDiagnostic(
            $"Linked base/reference records: {result.LinkedReferenceCount:N0}");
        AppendDiagnostic(
            $"Unresolved actor-like records: "
            + $"{result.UnresolvedActorLikeCount:N0}");
        AppendDiagnostic($"Elapsed: {result.Elapsed:hh\\:mm\\:ss\\.fff}");
        AppendDiagnostic($"Output/source ratio: {ratio:F2}%");
        foreach (var diagnostic in result.Diagnostics)
        {
            AppendDiagnostic($"Omission: {diagnostic}");
        }
    }

    private void AppendDiagnostic(string message)
    {
        DiagnosticsTextBox.AppendText(message + Environment.NewLine);
        DiagnosticsTextBox.ScrollToEnd();
    }
}
