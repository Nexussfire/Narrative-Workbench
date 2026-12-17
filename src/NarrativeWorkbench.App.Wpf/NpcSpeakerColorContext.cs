using System.Windows.Media;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

/// <summary>
/// Transient presentation colors derived from the current NPC Connections
/// association order.  This is deliberately not an authoring or persistence
/// mapping.
/// </summary>
internal sealed class NpcSpeakerColorContext
{
    private readonly IReadOnlyDictionary<string, Color> _colors;

    private NpcSpeakerColorContext(IReadOnlyDictionary<string, Color> colors)
    {
        _colors = colors;
    }

    public static NpcSpeakerColorContext Empty { get; } =
        new(new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase));

    public static NpcSpeakerColorContext Create(
        IEnumerable<SkyrimNpcQuestAssociation>? associations)
    {
        var values = (associations ?? [])
            .ToArray();
        var colors = new Dictionary<string, Color>(
            StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < values.Length; index++)
        {
            colors.TryAdd(
                values[index].SourceIdentity,
                NpcQuestHighlightPalette.TextColorFor(index, values.Length));
        }

        return new NpcSpeakerColorContext(colors);
    }

    public bool TryGetColor(string? sourceIdentity, out Color color) =>
        !string.IsNullOrWhiteSpace(sourceIdentity)
        && _colors.TryGetValue(sourceIdentity, out color);
}
