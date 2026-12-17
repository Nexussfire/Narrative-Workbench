using System.Windows.Media;

namespace NarrativeWorkbench.App.Wpf;

public static class NpcQuestHighlightPalette
{
    public const int MaximumDistinctColors = 256;

    private const double GoldenAngle = 137.50776405003785;

    public static Color ColorFor(int index, int connectionCount)
        => ColorFor(index, connectionCount, 0.62, 0.45);

    public static Color TextColorFor(int index, int connectionCount)
        => ColorFor(index, connectionCount, 0.62, 0.70);

    private static Color ColorFor(
        int index,
        int connectionCount,
        double saturation,
        double lightness)
    {
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        var paletteSize = Math.Clamp(
            connectionCount,
            1,
            MaximumDistinctColors);
        var paletteIndex = index % paletteSize;
        var hue = paletteIndex * GoldenAngle % 360;
        return FromHsl(hue, saturation, lightness);
    }

    private static Color FromHsl(
        double hue,
        double saturation,
        double lightness)
    {
        var chroma = (1 - Math.Abs((2 * lightness) - 1)) * saturation;
        var segment = hue / 60;
        var intermediate = chroma * (1 - Math.Abs((segment % 2) - 1));
        var (red, green, blue) = segment switch
        {
            < 1 => (chroma, intermediate, 0d),
            < 2 => (intermediate, chroma, 0d),
            < 3 => (0d, chroma, intermediate),
            < 4 => (0d, intermediate, chroma),
            < 5 => (intermediate, 0d, chroma),
            _ => (chroma, 0d, intermediate),
        };
        var match = lightness - (chroma / 2);
        return Color.FromRgb(
            Channel(red + match),
            Channel(green + match),
            Channel(blue + match));
    }

    private static byte Channel(double value) =>
        (byte)Math.Round(Math.Clamp(value, 0, 1) * byte.MaxValue);
}
