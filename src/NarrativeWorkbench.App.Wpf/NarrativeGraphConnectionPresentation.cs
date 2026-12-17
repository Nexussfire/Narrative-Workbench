using System.Windows;
using System.Windows.Media;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public enum NarrativeGraphConnectionZoomTier
{
    Detailed,
    Overview,
    Extreme,
}

/// <summary>
/// Immutable drawing instruction for the batched graph-space edge surface.
/// It may summarize several logical choice routes, but never replaces those
/// authoritative connections or their identities.
/// </summary>
public sealed record NarrativeGraphSimplifiedConnectionViewData(
    string PresentationKey,
    Point Source,
    Point Target,
    Brush Stroke,
    IReadOnlyList<double>? StrokeDashArray,
    double Opacity,
    double StrokeThickness,
    SkyrimNarrativeTurnRelationshipKind? RelationshipKind,
    IReadOnlyList<string> LogicalConnectionIdentifiers)
{
    public int AggregationCount => LogicalConnectionIdentifiers.Count;
}
