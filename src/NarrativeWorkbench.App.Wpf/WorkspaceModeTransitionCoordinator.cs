using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf;

/// <summary>
/// Owns the transient workspace mode state used by the WPF shell.
/// It deliberately does not own or persist authoring state.
/// </summary>
internal sealed class WorkspaceModeTransitionCoordinator
{
    private GraphInteractionMode _previousMode = GraphInteractionMode.View;

    public GraphInteractionMode Mode { get; private set; } =
        GraphInteractionMode.View;

    public GraphInteractionMode PreviousMode => _previousMode;

    public bool IsTransitionRunning { get; private set; }

    public bool IsLoading { get; private set; }

    public bool CanInteract => !IsTransitionRunning && !IsLoading;

    public bool TryBegin()
    {
        if (IsTransitionRunning || IsLoading)
        {
            return false;
        }

        _previousMode = Mode;
        IsTransitionRunning = true;
        return true;
    }

    public void Commit(GraphInteractionMode mode)
    {
        if (!IsTransitionRunning)
        {
            throw new InvalidOperationException(
                "A workspace mode transition is not running.");
        }

        Mode = mode;
    }

    public void Rollback()
    {
        if (!IsTransitionRunning)
        {
            return;
        }

        Mode = _previousMode;
    }

    public void Finish()
    {
        IsTransitionRunning = false;
    }

    public void SetLoading(bool isLoading)
    {
        IsLoading = isLoading;
    }

    public void ResetToView()
    {
        if (IsTransitionRunning)
        {
            return;
        }

        Mode = GraphInteractionMode.View;
    }

    public void SetCommittedMode(GraphInteractionMode mode)
    {
        if (IsTransitionRunning)
        {
            return;
        }

        Mode = mode;
    }
}
