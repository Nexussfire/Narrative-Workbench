using System.Windows;
using System.Windows.Media;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public sealed record TopologyTreeNode(
    string Label,
    SkyrimTopologyElement? Element,
    IReadOnlyList<TopologyTreeNode> Children)
{
    public VisualSemantic? Semantic => Element is null
        ? null
        : VisualSemantics.ForTopologyElement(Element.Kind);

    public Geometry? IconGeometry => Semantic is null
        ? null
        : Application.Current.TryFindResource(Semantic.IconResourceKey)
            as Geometry;

    public Brush CategoryBrush => Semantic is null
        ? Brushes.Transparent
        : Application.Current.TryFindResource(Semantic.BrushResourceKey)
            as Brush
        ?? Brushes.White;
}

public sealed record TopologyRelationshipRow(
    string Source,
    SkyrimTopologyRelationshipKind Kind,
    string Target);

public sealed record TopologyElementViewData(
    SkyrimTopologyElement Element,
    IReadOnlyList<string> Incoming,
    IReadOnlyList<string> Outgoing);
