using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace NarrativeWorkbench.App.Avalonia;

public sealed class NarrativeGraphNodeCard : Control
{
    private const double CardWidth = 216d;
    private static readonly IBrush HeaderBackground = Brush.Parse("#242B34");
    private static readonly IBrush BodyBackground = Brush.Parse("#1B2027");
    private static readonly IBrush PrimaryText = Brush.Parse("#F1F4F8");
    private static readonly IBrush SecondaryText = Brush.Parse("#9EABB9");
    private static readonly IBrush BodyText = Brush.Parse("#D6DCE4");
    private static readonly IBrush ResolvedText = Brush.Parse("#78C79A");
    private static readonly IBrush SourceBackground = Brush.Parse("#303946");
    private static readonly FormattedText SourceText = CreateText(
        "SOURCE",
        9d,
        PrimaryText,
        FontWeight.SemiBold,
        42d,
        14d);
    private static readonly FormattedText ResolvedLabel = CreateText(
        "Resolved",
        10d,
        ResolvedText,
        FontWeight.Normal,
        54d,
        16d);

    private NarrativeGraphNodeViewModel? _viewModel;
    private CardText? _text;

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= ViewModelPropertyChanged;
        }

        base.OnDataContextChanged(e);
        _viewModel = DataContext as NarrativeGraphNodeViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += ViewModelPropertyChanged;
        }

        Refresh();
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(CardWidth, CurrentHeight());

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_viewModel is null)
        {
            return;
        }

        _text ??= BuildText(_viewModel);
        if (_viewModel.ShowDetailed)
        {
            RenderDetailed(context, _viewModel, _text);
        }
        else if (_viewModel.ShowCompact)
        {
            RenderCompact(context, _viewModel, _text);
        }
        else
        {
            RenderOverview(context, _viewModel, _text);
        }
    }

    private static void RenderDetailed(
        DrawingContext context,
        NarrativeGraphNodeViewModel viewModel,
        CardText text)
    {
        context.DrawRectangle(BodyBackground, null, new Rect(0, 0, CardWidth, 110));
        context.DrawRectangle(HeaderBackground, null, new Rect(0, 0, CardWidth, 46));
        context.DrawRectangle(viewModel.AccentBrush, null, new Rect(0, 0, 4, 110));
        context.DrawRectangle(SourceBackground, null, new Rect(164, 6, 45, 16), 2, 2);
        context.DrawText(text.TitleDetailed, new Point(10, 5));
        context.DrawText(text.Kind, new Point(10, 27));
        context.DrawText(SourceText, new Point(168, 7));
        context.DrawText(text.Detail, new Point(10, 52));
        context.DrawText(text.Path, new Point(10, 91));
        context.DrawText(ResolvedLabel, new Point(158, 91));
    }

    private static void RenderCompact(
        DrawingContext context,
        NarrativeGraphNodeViewModel viewModel,
        CardText text)
    {
        context.DrawRectangle(HeaderBackground, null, new Rect(0, 0, CardWidth, 54));
        context.DrawRectangle(viewModel.AccentBrush, null, new Rect(0, 0, 4, 54));
        context.DrawText(text.TitleCompact, new Point(10, 6));
        context.DrawText(text.Path, new Point(10, 31));
        context.DrawText(text.KindCode, new Point(166, 19));
    }

    private static void RenderOverview(
        DrawingContext context,
        NarrativeGraphNodeViewModel viewModel,
        CardText text)
    {
        context.DrawRectangle(HeaderBackground, null, new Rect(0, 0, CardWidth, 28));
        context.DrawRectangle(viewModel.AccentBrush, null, new Rect(0, 0, 4, 28));
        context.DrawText(text.KindCode, new Point(10, 7));
        context.DrawText(text.TitleOverview, new Point(62, 7));
    }

    private double CurrentHeight() => _viewModel switch
    {
        { ShowDetailed: true } => 110d,
        { ShowCompact: true } => 54d,
        _ => 28d,
    };

    private static CardText BuildText(NarrativeGraphNodeViewModel viewModel) => new(
        CreateText(viewModel.Title, 13d, PrimaryText, FontWeight.SemiBold, 148d, 36d),
        CreateText(viewModel.Title, 12d, PrimaryText, FontWeight.SemiBold, 150d, 20d),
        CreateText(viewModel.Title, 11d, PrimaryText, FontWeight.SemiBold, 144d, 18d),
        CreateText(viewModel.Kind, 10d, SecondaryText, FontWeight.Normal, 148d, 14d),
        CreateText(viewModel.KindCode, 10d, viewModel.AccentBrush, FontWeight.SemiBold, 46d, 16d),
        CreateText(viewModel.Detail, 12d, BodyText, FontWeight.Normal, 196d, 34d),
        CreateText(viewModel.PathLabel, 10d, SecondaryText, FontWeight.Normal, 130d, 16d));

    private static FormattedText CreateText(
        string value,
        double size,
        IBrush brush,
        FontWeight weight,
        double maxWidth,
        double maxHeight)
    {
        var text = new FormattedText(
            value,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            Typeface.Default,
            size,
            brush)
        {
            MaxTextWidth = maxWidth,
            MaxTextHeight = maxHeight,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        text.SetFontWeight(weight);
        return text;
    }

    private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NarrativeGraphNodeViewModel.ShowDetailed)
            or nameof(NarrativeGraphNodeViewModel.ShowCompact)
            or nameof(NarrativeGraphNodeViewModel.ShowOverview)
            or nameof(NarrativeGraphNodeViewModel.Title)
            or nameof(NarrativeGraphNodeViewModel.Detail))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        _text = null;
        InvalidateMeasure();
        InvalidateVisual();
    }

    private sealed record CardText(
        FormattedText TitleDetailed,
        FormattedText TitleCompact,
        FormattedText TitleOverview,
        FormattedText Kind,
        FormattedText KindCode,
        FormattedText Detail,
        FormattedText Path);
}
