using System.Windows;
using System.Windows.Media;
using Nodify;

namespace NarrativeWorkbench.App.Wpf;

public sealed class NarrativeGraphConnection : LineConnection
{
    public static readonly DependencyProperty IsEnhancedProperty =
        DependencyProperty.Register(
            nameof(IsEnhanced),
            typeof(bool),
            typeof(NarrativeGraphConnection),
            new FrameworkPropertyMetadata(
                true,
                FrameworkPropertyMetadataOptions.AffectsRender));

    public bool IsEnhanced
    {
        get => (bool)GetValue(IsEnhancedProperty);
        set => SetValue(IsEnhancedProperty, value);
    }

    protected override ((Point ArrowStartSource, Point ArrowStartTarget),
        (Point ArrowEndSource, Point ArrowEndTarget)) DrawLineGeometry(
        StreamGeometryContext context,
        Point source,
        Point target)
    {
        if (!IsEnhanced)
        {
            return base.DrawLineGeometry(context, source, target);
        }

        var (_, firstControl, secondControl, _) =
            GetControlPoints(source, target);

        context.BeginFigure(source, false, false);
        context.BezierTo(
            firstControl,
            secondControl,
            target,
            isStroked: true,
            isSmoothJoin: true);

        return ((target, source), (source, target));
    }

    protected override void DrawDirectionalArrowsGeometry(
        StreamGeometryContext context,
        Point source,
        Point target)
    {
        if (!IsEnhanced)
        {
            base.DrawDirectionalArrowsGeometry(context, source, target);
            return;
        }

        var (start, firstControl, secondControl, end) =
            GetControlPoints(source, target);
        var spacing = 1d / (DirectionalArrowsCount + 1);
        for (var index = 1; index <= DirectionalArrowsCount; index++)
        {
            var position = Wrap(spacing * index + DirectionalArrowsOffset);
            var point = Interpolate(
                start,
                firstControl,
                secondControl,
                end,
                position);
            var direction = -Derivative(
                start,
                firstControl,
                secondControl,
                end,
                position);
            DrawDirectionalArrowheadGeometry(context, direction, point);
        }
    }

    private (Point Start, Point FirstControl, Point SecondControl, Point End)
        GetControlPoints(Point source, Point target)
    {
        var direction = Direction == ConnectionDirection.Forward ? 1d : -1d;
        var delta = target - source;
        var controlDistance = Math.Clamp(
            Math.Abs(delta.X) * 0.45 + Math.Abs(delta.Y) * 0.12,
            44,
            150);
        var control = new Vector(controlDistance * direction, 0);
        return (source, source + control, target - control, target);
    }

    private static Point Interpolate(
        Point start,
        Point firstControl,
        Point secondControl,
        Point end,
        double position)
    {
        var inverse = 1 - position;
        return (Point)((Vector)start * inverse * inverse * inverse
            + (Vector)firstControl * 3 * position * inverse * inverse
            + (Vector)secondControl * 3 * position * position * inverse
            + (Vector)end * position * position * position);
    }

    private static Vector Derivative(
        Point start,
        Point firstControl,
        Point secondControl,
        Point end,
        double position)
    {
        var inverse = 1 - position;
        return 3 * inverse * inverse * (firstControl - start)
            + 6 * inverse * position * (secondControl - firstControl)
            + 3 * position * position * (end - secondControl);
    }

    private static double Wrap(double value)
    {
        var wrapped = value % 1;
        return wrapped < 0 ? wrapped + 1 : wrapped;
    }
}
