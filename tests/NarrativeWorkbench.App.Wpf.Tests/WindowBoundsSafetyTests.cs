using System.Windows;
using NarrativeWorkbench.WpfCommon;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class WindowBoundsSafetyTests
{
    [Fact]
    public void OffScreenBoundsAreMovedInsideWorkArea()
    {
        var result = WindowBoundsSafety.CalculateContainedBounds(
            new Rect(2100, -500, 800, 600),
            new Rect(1920, 0, 1920, 1040));

        Assert.Equal(new Rect(2100, 0, 800, 600), result);
    }

    [Fact]
    public void OversizedBoundsAreLimitedToWorkArea()
    {
        var result = WindowBoundsSafety.CalculateContainedBounds(
            new Rect(-400, -300, 2400, 1400),
            new Rect(0, 0, 1920, 1040));

        Assert.Equal(new Rect(0, 0, 1920, 1040), result);
    }

    [Fact]
    public void SafeBoundsRemainUnchanged()
    {
        var bounds = new Rect(120, 80, 860, 520);

        var result = WindowBoundsSafety.CalculateContainedBounds(
            bounds,
            new Rect(0, 0, 1920, 1040));

        Assert.Equal(bounds, result);
    }
}
