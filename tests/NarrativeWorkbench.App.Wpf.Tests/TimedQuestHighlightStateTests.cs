using NarrativeWorkbench.App.Wpf;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class TimedQuestHighlightStateTests
{
    [Fact]
    public async Task ActivationUsesStableIdsAndClearsAfterDuration()
    {
        using var state = new TimedQuestHighlightState(
            TimeSpan.FromMilliseconds(40));
        var cleared = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        state.Changed += (_, _) =>
        {
            if (state.QuestSourceIdentifiers.Count == 0)
            {
                cleared.TrySetResult();
            }
        };

        state.Activate(["quest-a", "quest-b", "quest-a", " "]);

        Assert.True(state.IsHighlighted("quest-a"));
        Assert.True(state.IsHighlighted("quest-b"));
        Assert.False(state.IsHighlighted("quest-c"));
        Assert.Equal(2, state.QuestSourceIdentifiers.Count);

        await cleared.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Empty(state.QuestSourceIdentifiers);
    }

    [Fact]
    public async Task ReactivationRestartsTheFiveSecondWindow()
    {
        using var state = new TimedQuestHighlightState(
            TimeSpan.FromMilliseconds(80));

        state.Activate(["first"]);
        await Task.Delay(45);
        state.Activate(["second"]);
        await Task.Delay(45);

        Assert.False(state.IsHighlighted("first"));
        Assert.True(state.IsHighlighted("second"));

        await Task.Delay(70);
        Assert.Empty(state.QuestSourceIdentifiers);
    }

    [Fact]
    public async Task ReactivatingSameQuestSetRestartsTheWindow()
    {
        using var state = new TimedQuestHighlightState(
            TimeSpan.FromMilliseconds(90));

        state.Activate(["quest-a"]);
        await Task.Delay(55);
        state.Activate(["quest-a"]);
        await Task.Delay(55);

        Assert.True(state.IsHighlighted("quest-a"));

        await Task.Delay(60);
        Assert.Empty(state.QuestSourceIdentifiers);
    }

    [Fact]
    public void NpcPaletteProvidesDeterministicColorsForFirst256Connections()
    {
        var colors = Enumerable.Range(
                0,
                NpcQuestHighlightPalette.MaximumDistinctColors)
            .Select(index => NpcQuestHighlightPalette.ColorFor(
                index,
                NpcQuestHighlightPalette.MaximumDistinctColors))
            .ToArray();

        Assert.Equal(colors.Length, colors.Distinct().Count());
        Assert.Equal(
            colors[42],
            NpcQuestHighlightPalette.ColorFor(42, colors.Length));
    }
}
