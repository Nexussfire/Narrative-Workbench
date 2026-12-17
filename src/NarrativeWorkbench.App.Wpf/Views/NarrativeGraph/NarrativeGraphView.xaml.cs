using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Nodify;
using Nodify.Events;

namespace NarrativeWorkbench.App.Wpf;

public partial class NarrativeGraphView : UserControl
{
    private readonly DispatcherTimer _viewportRealizationTimer;
    private INarrativeGraphViewportRealization? _pendingViewportGraph;
    private Rect _pendingLogicalViewport;

    public NarrativeGraphView()
    {
        InitializeComponent();
        _viewportRealizationTimer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(32),
            DispatcherPriority.Render,
            ViewportRealizationTimer_Tick,
            Dispatcher)
        {
            IsEnabled = false,
        };
        DataContextChanged += NarrativeGraphView_DataContextChanged;
        Unloaded += NarrativeGraphView_Unloaded;
    }

    public event EventHandler<NarrativeGraphPointerPressedEventArgs>?
        GraphPointerPressed;

    public event EventHandler<NarrativeGraphMenuChoiceRequestedEventArgs>?
        MenuChoiceRequested;

    public Size ViewportSize => NarrativeGraphEditor.ViewportSize;

    public void FitToScreen(Rect bounds) =>
        NarrativeGraphEditor.FitToScreen(bounds);

    public void BringGraphPointIntoView(Point point, bool animated = false) =>
        NarrativeGraphEditor.BringIntoView(point, animated);

    public void UpdateEditorLayout() => NarrativeGraphEditor.UpdateLayout();

    public void ResetZoom() => NarrativeGraphEditor.ViewportZoom = 1;

    private void NarrativeGraphEditor_Loaded(
        object sender,
        RoutedEventArgs e) => ScheduleViewportRealization(immediate: true);

    private void NarrativeGraphEditor_ViewportUpdated(
        object sender,
        RoutedEventArgs e) => ScheduleViewportRealization(immediate: false);

    private void NarrativeGraphView_DataContextChanged(
        object sender,
        DependencyPropertyChangedEventArgs e)
    {
        _viewportRealizationTimer.Stop();
        _pendingViewportGraph = null;
        if (IsLoaded)
        {
            ScheduleViewportRealization(immediate: true);
        }
    }

    private void NarrativeGraphView_Unloaded(
        object sender,
        RoutedEventArgs e)
    {
        _viewportRealizationTimer.Stop();
        _pendingViewportGraph = null;
    }

    private void ScheduleViewportRealization(bool immediate)
    {
        if (DataContext is not INarrativeGraphViewportRealization graph
            || NarrativeGraphEditor.ViewportSize.Width <= 0
            || NarrativeGraphEditor.ViewportSize.Height <= 0)
        {
            return;
        }

        _pendingViewportGraph = graph;
        _pendingLogicalViewport = new Rect(
            NarrativeGraphEditor.ViewportLocation,
            NarrativeGraphEditor.ViewportSize);
        if (immediate)
        {
            ApplyPendingViewportRealization();
        }
        else if (!_viewportRealizationTimer.IsEnabled)
        {
            _viewportRealizationTimer.Start();
        }
    }

    private void ViewportRealizationTimer_Tick(object? sender, EventArgs e)
    {
        _viewportRealizationTimer.Stop();
        ApplyPendingViewportRealization();
    }

    private void ApplyPendingViewportRealization()
    {
        if (_pendingViewportGraph is not { } graph
            || !ReferenceEquals(DataContext, graph))
        {
            return;
        }

        var zoomTier = graph switch
        {
            NarrativeGraphViewData source => source.ConnectionZoomTier,
            DraftNarrativeGraphViewData draft => draft.ConnectionZoomTier,
            _ => NarrativeGraphConnectionZoomTier.Detailed,
        };
        graph.UpdateViewport(_pendingLogicalViewport, zoomTier);
    }

    private void NarrativeGraphEditor_PreviewMouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        var isNodeOrConnector = e.OriginalSource is DependencyObject source
            && (FindVisualParent<ItemContainer>(source) is not null
                || FindVisualParent<Connector>(source) is not null);
        var args = new NarrativeGraphPointerPressedEventArgs(
            NarrativeGraphEditor.GetLocationInsideEditor(e),
            isNodeOrConnector);
        GraphPointerPressed?.Invoke(this, args);
        if (args.Handled)
        {
            e.Handled = true;
        }
    }

    private void DialogueMenuChoice_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement
            { DataContext: NarrativeGraphMenuChoiceViewData choice })
        {
            return;
        }

        var args = new NarrativeGraphMenuChoiceRequestedEventArgs(choice);
        MenuChoiceRequested?.Invoke(this, args);
        if (args.Handled)
        {
            e.Handled = true;
        }
    }

    private void NarrativeGraphMinimap_Zoom(
        object sender,
        ZoomEventArgs e) =>
        NarrativeGraphEditor.ZoomAtPosition(e.Zoom, e.Location);

    private static T? FindVisualParent<T>(DependencyObject? current)
        where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}

public sealed class NarrativeGraphPointerPressedEventArgs(
    Point graphLocation,
    bool isNodeOrConnector) : EventArgs
{
    public Point GraphLocation { get; } = graphLocation;

    public bool IsNodeOrConnector { get; } = isNodeOrConnector;

    public bool Handled { get; set; }
}

public sealed class NarrativeGraphMenuChoiceRequestedEventArgs : EventArgs
{
    internal NarrativeGraphMenuChoiceRequestedEventArgs(
        NarrativeGraphMenuChoiceViewData choice) => Choice = choice;

    internal NarrativeGraphMenuChoiceViewData Choice { get; }

    public bool Handled { get; set; }
}
