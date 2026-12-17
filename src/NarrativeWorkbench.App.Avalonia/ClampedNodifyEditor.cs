using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using NodifyM.Avalonia.Controls;
using VisualTreeExtensions = global::Avalonia.VisualTree.VisualExtensions;

namespace NarrativeWorkbench.App.Avalonia;

public sealed class ClampedNodifyEditor : NodifyEditor
{
    public static readonly StyledProperty<double> MinimumZoomProperty =
        AvaloniaProperty.Register<ClampedNodifyEditor, double>(
            nameof(MinimumZoom),
            NarrativeGraphZoomPolicy.MinimumZoom);

    public static readonly StyledProperty<double> MaximumZoomProperty =
        AvaloniaProperty.Register<ClampedNodifyEditor, double>(
            nameof(MaximumZoom),
            NarrativeGraphZoomPolicy.NormalMaximumZoom);

    private bool _isCoercingZoom;
    private bool _viewportRepaintQueued;

    protected override Type StyleKeyOverride => typeof(NodifyEditor);

    public double MinimumZoom
    {
        get => GetValue(MinimumZoomProperty);
        set => SetValue(MinimumZoomProperty, value);
    }

    public double MaximumZoom
    {
        get => GetValue(MaximumZoomProperty);
        set => SetValue(MaximumZoomProperty, value);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (e.Handled || Math.Abs(e.Delta.Y) < double.Epsilon)
        {
            return;
        }

        var scaleFactor = e.Delta.Y < 0d ? 0.9d : 1.1d;
        ZoomCenter = new RelativePoint(e.GetPosition(this), RelativeUnit.Absolute);
        Zoom = Math.Clamp(Zoom * scaleFactor, MinimumZoom, MaximumZoom);
        e.Handled = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == OffsetXProperty ||
            change.Property == OffsetYProperty ||
            change.Property == ZoomProperty)
        {
            QueueViewportRepaint();
        }

        if (_isCoercingZoom ||
            (change.Property != ZoomProperty &&
             change.Property != MinimumZoomProperty &&
             change.Property != MaximumZoomProperty))
        {
            return;
        }

        var clamped = Math.Clamp(Zoom, MinimumZoom, MaximumZoom);
        if (Math.Abs(clamped - Zoom) < double.Epsilon)
        {
            return;
        }

        _isCoercingZoom = true;
        try
        {
            Zoom = clamped;
        }
        finally
        {
            _isCoercingZoom = false;
        }
    }

    private void QueueViewportRepaint()
    {
        if (_viewportRepaintQueued || !VisualTreeExtensions.IsAttachedToVisualTree(this))
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        _viewportRepaintQueued = true;
        topLevel.RequestAnimationFrame(_ =>
        {
            _viewportRepaintQueued = false;
            if (!VisualTreeExtensions.IsAttachedToVisualTree(this))
            {
                return;
            }

            // NodifyM pans nodes and connections on separate transformed layers.
            // Repainting their shared opaque canvas prevents stale compositor pixels
            // without invalidating every node and connection individually.
            VisualTreeExtensions.GetVisualDescendants(this)
                .OfType<Canvas>()
                .FirstOrDefault()?
                .InvalidateVisual();
            InvalidateVisual();
        });
    }
}
