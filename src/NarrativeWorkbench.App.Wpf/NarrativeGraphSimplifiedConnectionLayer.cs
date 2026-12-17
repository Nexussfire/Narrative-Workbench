using System.Collections.Specialized;
using System.Windows;
using System.Windows.Media;

namespace NarrativeWorkbench.App.Wpf;

/// <summary>
/// Draws culled/overview connections in one lightweight visual instead of
/// generating a Nodify connection control for every logical edge.
/// Coordinates are graph-space; the owning view applies Nodify's viewport
/// transform to this element.
/// </summary>
public sealed class NarrativeGraphSimplifiedConnectionLayer : FrameworkElement
{
    public static readonly DependencyProperty ConnectionsProperty =
        DependencyProperty.Register(
            nameof(Connections),
            typeof(IEnumerable<NarrativeGraphSimplifiedConnectionViewData>),
            typeof(NarrativeGraphSimplifiedConnectionLayer),
            new FrameworkPropertyMetadata(
                null,
                FrameworkPropertyMetadataOptions.AffectsRender,
                ConnectionsChanged));

    private INotifyCollectionChanged? _collection;
    public IEnumerable<NarrativeGraphSimplifiedConnectionViewData>? Connections
    {
        get => (IEnumerable<NarrativeGraphSimplifiedConnectionViewData>?)
            GetValue(ConnectionsProperty);
        set => SetValue(ConnectionsProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (Connections is null)
        {
            return;
        }

        foreach (var connection in Connections)
        {
            var brush = connection.Stroke.CloneCurrentValue();
            brush.Opacity = Math.Min(0.55, connection.Opacity);
            if (brush.CanFreeze)
            {
                brush.Freeze();
            }
            var pen = new Pen(brush, connection.StrokeThickness);
            if (connection.StrokeDashArray is { Count: > 0 } dash)
            {
                pen.DashStyle = new DashStyle(dash, 0);
            }
            if (pen.CanFreeze)
            {
                pen.Freeze();
            }
            drawingContext.DrawLine(
                pen,
                connection.Source,
                connection.Target);
        }
    }

    private static void ConnectionsChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        var layer = (NarrativeGraphSimplifiedConnectionLayer)dependencyObject;
        layer.Detach();
        layer.Attach(
            args.NewValue as IEnumerable<NarrativeGraphSimplifiedConnectionViewData>);
        layer.InvalidateVisual();
    }

    private void Attach(
        IEnumerable<NarrativeGraphSimplifiedConnectionViewData>? values)
    {
        if (values is INotifyCollectionChanged collection)
        {
            _collection = collection;
            _collection.CollectionChanged += CollectionChanged;
        }
    }

    private void Detach()
    {
        if (_collection is not null)
        {
            _collection.CollectionChanged -= CollectionChanged;
            _collection = null;
        }
    }

    private void CollectionChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e)
    {
        InvalidateVisual();
    }
}
