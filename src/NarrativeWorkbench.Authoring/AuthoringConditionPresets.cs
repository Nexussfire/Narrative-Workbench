namespace NarrativeWorkbench.Authoring;

public sealed record AuthoringConditionPresetDefinition(
    AuthoringConditionPreset Preset,
    string DisplayName,
    bool RequiresReference,
    bool RequiresValue,
    bool RequiresAliasId,
    string ReferenceLabel,
    string ValueLabel);

public static class AuthoringConditionPresetRegistry
{
    public static IReadOnlyList<AuthoringConditionPresetDefinition>
        Definitions { get; } =
    [
        new(
            AuthoringConditionPreset.SpeakerMatchesQuestAlias,
            "Speaker matches quest alias",
            false,
            false,
            true,
            "Reference",
            "Value"),
        new(
            AuthoringConditionPreset.ActorIdentity,
            "Actor identity check",
            true,
            false,
            false,
            "Actor identity",
            "Value"),
        new(
            AuthoringConditionPreset.ItemCount,
            "Item count requirement",
            true,
            true,
            false,
            "Item identity",
            "Required count or global"),
        new(
            AuthoringConditionPreset.QuestStage,
            "Quest stage check",
            true,
            true,
            false,
            "Quest identity",
            "Stage number"),
        new(
            AuthoringConditionPreset.RelationshipRank,
            "Relationship rank check",
            true,
            true,
            false,
            "Other actor identity",
            "Relationship rank"),
    ];

    public static AuthoringConditionPresetDefinition Get(
        AuthoringConditionPreset preset) =>
        Definitions.Single(definition => definition.Preset == preset);

    public static bool IsComplete(AuthoringCondition? condition)
    {
        if (condition is null)
        {
            return false;
        }

        var definition = Get(condition.Preset);
        return (!definition.RequiresReference
                || !string.IsNullOrWhiteSpace(condition.Reference))
            && (!definition.RequiresValue
                || !string.IsNullOrWhiteSpace(condition.Value))
            && (!definition.RequiresAliasId
                || condition.AliasId is not null);
    }
}
