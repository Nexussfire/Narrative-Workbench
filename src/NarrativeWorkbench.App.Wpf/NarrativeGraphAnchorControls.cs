using System.Windows;
using Nodify;

namespace NarrativeWorkbench.App.Wpf;

public class NarrativeGraphPinConnector : Connector
{
    public static readonly DependencyProperty HasMeasuredAnchorProperty =
        DependencyProperty.Register(
            nameof(HasMeasuredAnchor),
            typeof(bool),
            typeof(NarrativeGraphPinConnector),
            new FrameworkPropertyMetadata(false));

    private ItemContainer? _trackedContainer;

    public NarrativeGraphPinConnector()
    {
        DataContextChanged += (_, args) =>
        {
            if (args.OldValue is AuthoringGraphPinViewData oldPin)
            {
                oldPin.InvalidateInteractiveAnchor(this);
            }

            RefreshAnchor();
        };
        IsVisibleChanged += (_, args) =>
        {
            if (!(bool)args.NewValue)
            {
                if (DataContext is AuthoringGraphPinViewData pin)
                {
                    pin.InvalidateInteractiveAnchor(this);
                }
                HasMeasuredAnchor = false;
            }
            else
            {
                RefreshAnchor();
            }
        };
        Loaded += (_, _) =>
        {
            AttachContainer();
            RefreshAnchor();
        };
        Unloaded += (_, _) =>
        {
            if (DataContext is AuthoringGraphPinViewData pin)
            {
                pin.InvalidateInteractiveAnchor(this);
            }
            HasMeasuredAnchor = false;
            DetachContainer();
        };
    }

    public bool HasMeasuredAnchor
    {
        get => (bool)GetValue(HasMeasuredAnchorProperty);
        set => SetValue(HasMeasuredAnchorProperty, value);
    }

    public override void OnApplyTemplate()
    {
        DetachContainer();
        base.OnApplyTemplate();
        AttachContainer();
        RefreshAnchor();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (sizeInfo.NewSize.Width <= 0 || sizeInfo.NewSize.Height <= 0)
        {
            if (DataContext is AuthoringGraphPinViewData pin)
            {
                pin.InvalidateInteractiveAnchor(this);
            }
            HasMeasuredAnchor = false;
            return;
        }
        RefreshAnchor();
    }

    private void AttachContainer()
    {
        if (ReferenceEquals(_trackedContainer, Container))
        {
            return;
        }

        DetachContainer();
        _trackedContainer = Container;
        if (_trackedContainer is null)
        {
            return;
        }

        _trackedContainer.PreviewLocationChanged += Container_PreviewLocationChanged;
        _trackedContainer.LocationChanged += Container_LocationChanged;
        _trackedContainer.SizeChanged += Container_SizeChanged;
    }

    private void DetachContainer()
    {
        if (_trackedContainer is null)
        {
            return;
        }

        _trackedContainer.PreviewLocationChanged -= Container_PreviewLocationChanged;
        _trackedContainer.LocationChanged -= Container_LocationChanged;
        _trackedContainer.SizeChanged -= Container_SizeChanged;
        _trackedContainer = null;
    }

    private void Container_PreviewLocationChanged(Point location) =>
        RefreshAnchor(location);

    private void Container_LocationChanged(object sender, RoutedEventArgs e) =>
        RefreshAnchor();

    private void Container_SizeChanged(object sender, SizeChangedEventArgs e) =>
        RefreshAnchor();

    private void RefreshAnchor(Point? previewLocation = null)
    {
        if (!IsLoaded || !IsVisible || Container is null
            || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        if (previewLocation is { } location)
        {
            UpdateAnchor(location);
        }
        else
        {
            UpdateAnchor();
        }
        HasMeasuredAnchor = true;
        if (DataContext is AuthoringGraphPinViewData pin)
        {
            pin.SetInteractiveAnchor(this, Anchor);
            OnAnchorPublished(pin, Anchor);
        }
    }

    protected virtual void OnAnchorPublished(
        AuthoringGraphPinViewData pin,
        Point anchor)
    {
    }
}

public sealed class NarrativeGraphMenuChoicePinConnector
    : NarrativeGraphPinConnector
{
    public static readonly DependencyProperty MenuChoiceProperty =
        DependencyProperty.Register(
            nameof(MenuChoice),
            typeof(NarrativeGraphMenuChoiceViewData),
            typeof(NarrativeGraphMenuChoicePinConnector),
            new FrameworkPropertyMetadata(
                null,
                static (dependencyObject, args) =>
                {
                    var connector =
                        (NarrativeGraphMenuChoicePinConnector)dependencyObject;
                    if (args.NewValue is NarrativeGraphMenuChoiceViewData choice
                        && connector.HasMeasuredAnchor
                        && connector.DataContext is AuthoringGraphPinViewData pin)
                    {
                        choice.PublishRowAnchor(pin, connector.Anchor);
                    }
                }));

    public NarrativeGraphMenuChoiceViewData? MenuChoice
    {
        get => (NarrativeGraphMenuChoiceViewData?)GetValue(MenuChoiceProperty);
        set => SetValue(MenuChoiceProperty, value);
    }

    protected override void OnAnchorPublished(
        AuthoringGraphPinViewData pin,
        Point anchor)
    {
        MenuChoice?.PublishRowAnchor(pin, anchor);
    }
}

public sealed class NarrativeGraphPassivePinAnchor : FrameworkElement
{
    public static readonly DependencyProperty AnchorProperty =
        DependencyProperty.Register(
            nameof(Anchor),
            typeof(Point),
            typeof(NarrativeGraphPassivePinAnchor),
            new FrameworkPropertyMetadata(default(Point)));

    public static readonly DependencyProperty HasMeasuredAnchorProperty =
        DependencyProperty.Register(
            nameof(HasMeasuredAnchor),
            typeof(bool),
            typeof(NarrativeGraphPassivePinAnchor),
            new FrameworkPropertyMetadata(false));

    private ItemContainer? _container;

    public NarrativeGraphPassivePinAnchor()
    {
        DataContextChanged += (_, args) =>
        {
            if (args.OldValue is AuthoringGraphPinViewData oldPin)
            {
                oldPin.InvalidatePassiveAnchor(this);
            }
            RefreshAnchor();
        };
        Loaded += (_, _) =>
        {
            AttachContainer();
            RefreshAnchor();
        };
        Unloaded += (_, _) =>
        {
            if (DataContext is AuthoringGraphPinViewData pin)
            {
                pin.InvalidatePassiveAnchor(this);
            }
            HasMeasuredAnchor = false;
            DetachContainer();
        };
    }

    public Point Anchor
    {
        get => (Point)GetValue(AnchorProperty);
        set => SetValue(AnchorProperty, value);
    }

    public bool HasMeasuredAnchor
    {
        get => (bool)GetValue(HasMeasuredAnchorProperty);
        set => SetValue(HasMeasuredAnchorProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(1, 1);

    protected override Size ArrangeOverride(Size finalSize)
    {
        AttachContainer();
        RefreshAnchor();
        return finalSize;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        RefreshAnchor();
    }

    private void AttachContainer()
    {
        var container = FindAncestor<ItemContainer>(this);
        if (ReferenceEquals(container, _container))
        {
            return;
        }

        if (_container is not null)
        {
            _container.PreviewLocationChanged -= Container_PreviewLocationChanged;
            _container.LocationChanged -= Container_LocationChanged;
            _container.SizeChanged -= Container_SizeChanged;
        }

        _container = container;
        if (_container is not null)
        {
            _container.PreviewLocationChanged += Container_PreviewLocationChanged;
            _container.LocationChanged += Container_LocationChanged;
            _container.SizeChanged += Container_SizeChanged;
        }
    }

    private void DetachContainer()
    {
        if (_container is null)
        {
            return;
        }

        _container.PreviewLocationChanged -= Container_PreviewLocationChanged;
        _container.LocationChanged -= Container_LocationChanged;
        _container.SizeChanged -= Container_SizeChanged;
        _container = null;
    }

    private void Container_PreviewLocationChanged(Point location) =>
        RefreshAnchor(location);

    private void Container_LocationChanged(object sender, RoutedEventArgs e) =>
        RefreshAnchor();

    private void Container_SizeChanged(object sender, SizeChangedEventArgs e) =>
        RefreshAnchor();

    private void RefreshAnchor(Point? previewLocation = null)
    {
        if (_container is null || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var relative = TranslatePoint(
            new Point(ActualWidth / 2, ActualHeight / 2),
            _container);
        Anchor = new Point(
            (previewLocation?.X ?? _container.Location.X) + relative.X,
            (previewLocation?.Y ?? _container.Location.Y) + relative.Y);
        HasMeasuredAnchor = true;
        if (DataContext is AuthoringGraphPinViewData pin)
        {
            pin.SetPassiveAnchor(this, Anchor);
        }
    }

    private static T? FindAncestor<T>(DependencyObject? current)
        where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}
