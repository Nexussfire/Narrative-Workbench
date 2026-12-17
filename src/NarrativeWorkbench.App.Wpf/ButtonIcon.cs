using System.Windows;
using System.Windows.Media;

namespace NarrativeWorkbench.App.Wpf;

public static class ButtonIcon
{
    public static readonly DependencyProperty GeometryProperty =
        DependencyProperty.RegisterAttached(
            "Geometry",
            typeof(Geometry),
            typeof(ButtonIcon),
            new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty BrushProperty =
        DependencyProperty.RegisterAttached(
            "Brush",
            typeof(Brush),
            typeof(ButtonIcon),
            new FrameworkPropertyMetadata(Brushes.LightGray));

    public static void SetGeometry(DependencyObject element, Geometry? value) =>
        element.SetValue(GeometryProperty, value);

    public static Geometry? GetGeometry(DependencyObject element) =>
        (Geometry?)element.GetValue(GeometryProperty);

    public static void SetBrush(DependencyObject element, Brush? value) =>
        element.SetValue(BrushProperty, value);

    public static Brush? GetBrush(DependencyObject element) =>
        (Brush?)element.GetValue(BrushProperty);
}
