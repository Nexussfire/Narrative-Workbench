using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public static class SkyrimRelationshipRank
{
    private static readonly IReadOnlyDictionary<int, string> Labels =
        new ReadOnlyDictionary<int, string>(
            new Dictionary<int, string>
            {
                [-4] = "Archnemesis",
                [-3] = "Enemy",
                [-2] = "Foe",
                [-1] = "Rival",
                [0] = "Acquaintance",
                [1] = "Friend",
                [2] = "Confidant",
                [3] = "Ally",
                [4] = "Lover",
            });

    public static IReadOnlyDictionary<int, string> KnownRanks => Labels;

    public static bool TryGetLabel(int rank, out string? label) =>
        Labels.TryGetValue(rank, out label);
}
