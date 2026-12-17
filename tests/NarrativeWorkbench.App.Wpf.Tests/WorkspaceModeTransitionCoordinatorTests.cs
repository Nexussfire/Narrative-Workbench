using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class WorkspaceModeTransitionCoordinatorTests
{
    [Fact]
    public void StartsInViewAndAllowsOneTransition()
    {
        var coordinator = new WorkspaceModeTransitionCoordinator();

        Assert.Equal(GraphInteractionMode.View, coordinator.Mode);
        Assert.True(coordinator.CanInteract);
        Assert.True(coordinator.TryBegin());
        Assert.False(coordinator.CanInteract);
        Assert.False(coordinator.TryBegin());
    }

    [Fact]
    public void CommitThenFinishPublishesTheNewMode()
    {
        var coordinator = new WorkspaceModeTransitionCoordinator();

        Assert.True(coordinator.TryBegin());
        coordinator.Commit(GraphInteractionMode.Edit);
        coordinator.Finish();

        Assert.Equal(GraphInteractionMode.Edit, coordinator.Mode);
        Assert.True(coordinator.CanInteract);
    }

    [Fact]
    public void RollbackRestoresTheModeBeforeTheTransition()
    {
        var coordinator = new WorkspaceModeTransitionCoordinator();

        Assert.True(coordinator.TryBegin());
        coordinator.Commit(GraphInteractionMode.Edit);
        coordinator.Rollback();
        coordinator.Finish();

        Assert.Equal(GraphInteractionMode.View, coordinator.Mode);
        Assert.True(coordinator.CanInteract);
    }

    [Fact]
    public void LoadingBlocksNewTransitionsAndRestoresInteractionAfterwards()
    {
        var coordinator = new WorkspaceModeTransitionCoordinator();

        coordinator.SetLoading(true);
        Assert.False(coordinator.CanInteract);
        Assert.False(coordinator.TryBegin());

        coordinator.SetLoading(false);
        Assert.True(coordinator.CanInteract);
        Assert.True(coordinator.TryBegin());
    }

    [Fact]
    public void ResetToViewDoesNotInterruptAnActiveTransition()
    {
        var coordinator = new WorkspaceModeTransitionCoordinator();

        Assert.True(coordinator.TryBegin());
        coordinator.Commit(GraphInteractionMode.Edit);
        coordinator.ResetToView();

        Assert.Equal(GraphInteractionMode.Edit, coordinator.Mode);
        coordinator.Rollback();
        coordinator.Finish();
        Assert.Equal(GraphInteractionMode.View, coordinator.Mode);
    }
}
