using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;

namespace NarrativeWorkbench.ReferenceBuilder.Avalonia;

public sealed partial class ReferenceBuilderViewModel : ObservableObject
{
    private readonly ReferenceBuildService _service;
    private CancellationTokenSource? _cancellation;

    [ObservableProperty]
    private string _sourcePath = string.Empty;

    [ObservableProperty]
    private string _outputPath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanBuild))]
    private bool _isRunning;

    [ObservableProperty]
    private string _status = "Ready";

    [ObservableProperty]
    private string _recordSummary = "Records scanned: 0 | Identities: 0 | Actors: 0 | References: 0";

    [ObservableProperty]
    private string _elapsed = "00:00:00";

    [ObservableProperty]
    private string _diagnostics = string.Empty;

    public ReferenceBuilderViewModel(ReferenceBuildService service)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
    }

    public bool CanBuild => !IsRunning;

    public void SetSourcePath(string path)
    {
        SourcePath = path;
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var directory = string.IsNullOrWhiteSpace(documents)
            ? Path.GetDirectoryName(path) ?? AppContext.BaseDirectory
            : documents;
        OutputPath = Path.Combine(directory, Path.GetFileName(path) + ".nwref");
    }

    public async Task BuildAsync()
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        Diagnostics = string.Empty;
        Status = "Starting reference build...";
        _cancellation = new CancellationTokenSource();
        var stopwatch = Stopwatch.StartNew();
        var elapsedTask = UpdateElapsedAsync(stopwatch, _cancellation.Token);
        var progress = new Progress<ReferenceBuildProgress>(value =>
        {
            Status = value.CurrentRecordType is null
                ? value.Phase
                : $"{value.Phase}: {value.CurrentRecordType}";
            RecordSummary = $"Records scanned: {value.RecordsScanned:N0} | "
                + $"Identities: {value.IdentitiesWritten:N0} | "
                + $"Actors: {value.ActorBaseCount:N0} | "
                + $"References: {value.PlacedReferenceCount:N0}";
        });

        try
        {
            var result = await _service.BuildAsync(
                new ReferenceBuildRequest(SourcePath, OutputPath),
                progress,
                _cancellation.Token);
            Status = "Reference cache created and verified";
            Diagnostics = Success(result);
        }
        catch (OperationCanceledException)
        {
            Status = "Build cancelled";
            Diagnostics = "Cancelled. No output cache was committed.";
        }
        catch (Exception exception)
        {
            Status = "Build failed";
            Diagnostics = exception.ToString();
        }
        finally
        {
            stopwatch.Stop();
            _cancellation.Cancel();
            await elapsedTask;
            Elapsed = stopwatch.Elapsed.ToString("hh\\:mm\\:ss");
            _cancellation.Dispose();
            _cancellation = null;
            IsRunning = false;
        }
    }

    public void Cancel()
    {
        _cancellation?.Cancel();
        Status = "Cancelling...";
    }

    private async Task UpdateElapsedAsync(
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                Elapsed = stopwatch.Elapsed.ToString("hh\\:mm\\:ss");
                await Task.Delay(250, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static string Success(ReferenceBuildResult result)
    {
        var lines = new List<string>
        {
            "Build completed and reopened successfully.",
            $"Source: {result.SourcePluginPath}",
            $"Output: {result.OutputPath}",
            $"Source size: {result.SourceFileSize:N0} bytes",
            $"Output size: {result.OutputFileSize:N0} bytes",
            $"Identity count: {result.IdentityCount:N0}",
            $"Actor-base count: {result.ActorBaseCount:N0}",
            $"Placed-reference count: {result.PlacedReferenceCount:N0}",
            $"Confirmed unique actors: {result.UniqueActorCount:N0}",
            $"Linked base/reference records: {result.LinkedReferenceCount:N0}",
            $"Elapsed: {result.Elapsed:hh\\:mm\\:ss\\.fff}",
            $"Output/source ratio: {result.CompressionRatio * 100:F2}%",
        };
        lines.AddRange(result.Diagnostics.Select(value => $"Omission: {value}"));
        return string.Join(Environment.NewLine, lines);
    }
}
