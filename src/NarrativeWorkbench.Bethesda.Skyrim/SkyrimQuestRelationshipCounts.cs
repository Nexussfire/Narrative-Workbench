using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal sealed record SkyrimQuestRelationshipCounts(
    int DialogueBranchCount,
    int DialogueTopicCount,
    int ReferencedSceneCount)
{
    public static SkyrimQuestRelationshipCounts Empty { get; } = new(0, 0, 0);
}

internal static class SkyrimQuestRelationshipCounter
{
    public static IReadOnlyDictionary<FormKey, SkyrimQuestRelationshipCounts> Count(
        ISkyrimModGetter skyrimMod)
    {
        ArgumentNullException.ThrowIfNull(skyrimMod);

        var counts = new Dictionary<FormKey, MutableCounts>();

        foreach (var branch in skyrimMod.DialogBranches)
        {
            Get(counts, branch.Quest.FormKey).DialogueBranches++;
        }

        foreach (var topic in skyrimMod.DialogTopics)
        {
            Get(counts, topic.Quest.FormKey).DialogueTopics++;
        }

        foreach (var scene in skyrimMod.Scenes)
        {
            Get(counts, scene.Quest.FormKey).Scenes++;
        }

        return counts.ToDictionary(
            pair => pair.Key,
            pair => new SkyrimQuestRelationshipCounts(
                pair.Value.DialogueBranches,
                pair.Value.DialogueTopics,
                pair.Value.Scenes));
    }

    private static MutableCounts Get(
        IDictionary<FormKey, MutableCounts> counts,
        FormKey formKey)
    {
        if (!counts.TryGetValue(formKey, out var value))
        {
            value = new MutableCounts();
            counts.Add(formKey, value);
        }

        return value;
    }

    private sealed class MutableCounts
    {
        public int DialogueBranches { get; set; }

        public int DialogueTopics { get; set; }

        public int Scenes { get; set; }
    }
}
