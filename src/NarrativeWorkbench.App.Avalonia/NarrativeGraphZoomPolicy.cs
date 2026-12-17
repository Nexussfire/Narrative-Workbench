namespace NarrativeWorkbench.App.Avalonia;

public static class NarrativeGraphZoomPolicy
{
    public const double MinimumZoom = 0.10d;
    public const double NormalMaximumZoom = 1.50d;
    public const double AccessibilityMaximumZoom = 3.00d;

    public static double MaximumZoom(bool accessibilityZoomEnabled) =>
        accessibilityZoomEnabled
            ? AccessibilityMaximumZoom
            : NormalMaximumZoom;

    public static double Clamp(double zoom, bool accessibilityZoomEnabled) =>
        Math.Clamp(zoom, MinimumZoom, MaximumZoom(accessibilityZoomEnabled));
}
