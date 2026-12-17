namespace NarrativeWorkbench.App.Wpf;

public sealed class TimedQuestHighlightState : IDisposable
{
    public static TimeSpan DefaultDuration { get; } =
        TimeSpan.FromSeconds(5);

    private readonly TimeSpan _duration;
    private readonly object _sync = new();
    private HashSet<string> _questSourceIdentifiers =
        new(StringComparer.Ordinal);
    private CancellationTokenSource? _clearCancellation;
    private bool _isDisposed;

    public TimedQuestHighlightState(TimeSpan? duration = null)
    {
        _duration = duration ?? DefaultDuration;
        if (_duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration));
        }
    }

    public event EventHandler? Changed;

    public IReadOnlySet<string> QuestSourceIdentifiers
    {
        get
        {
            lock (_sync)
            {
                return _questSourceIdentifiers.ToHashSet(
                    StringComparer.Ordinal);
            }
        }
    }

    public bool IsHighlighted(string questSourceIdentifier)
    {
        if (string.IsNullOrWhiteSpace(questSourceIdentifier))
        {
            return false;
        }

        lock (_sync)
        {
            return _questSourceIdentifiers.Contains(
                questSourceIdentifier);
        }
    }

    public void Activate(IEnumerable<string> questSourceIdentifiers)
    {
        ArgumentNullException.ThrowIfNull(questSourceIdentifiers);
        ThrowIfDisposed();
        var identifiers = questSourceIdentifiers
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .ToHashSet(StringComparer.Ordinal);

        CancellationTokenSource cancellation;
        lock (_sync)
        {
            _clearCancellation?.Cancel();
            _clearCancellation?.Dispose();
            _clearCancellation = cancellation =
                new CancellationTokenSource();
            _questSourceIdentifiers = identifiers;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        _ = ClearAfterDelayAsync(cancellation);
    }

    public void Clear()
    {
        if (_isDisposed)
        {
            return;
        }

        var changed = false;
        lock (_sync)
        {
            _clearCancellation?.Cancel();
            _clearCancellation?.Dispose();
            _clearCancellation = null;
            if (_questSourceIdentifiers.Count > 0)
            {
                _questSourceIdentifiers =
                    new HashSet<string>(StringComparer.Ordinal);
                changed = true;
            }
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        Clear();
        _isDisposed = true;
        GC.SuppressFinalize(this);
    }

    private async Task ClearAfterDelayAsync(
        CancellationTokenSource cancellation)
    {
        try
        {
            await Task.Delay(_duration, cancellation.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var changed = false;
        lock (_sync)
        {
            if (!ReferenceEquals(_clearCancellation, cancellation))
            {
                return;
            }

            _clearCancellation.Dispose();
            _clearCancellation = null;
            if (_questSourceIdentifiers.Count > 0)
            {
                _questSourceIdentifiers =
                    new HashSet<string>(StringComparer.Ordinal);
                changed = true;
            }
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
    }
}
