using System.Globalization;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimAuthoringConditionPresentation(
    string Expression,
    string Explanation,
    bool IsComplete);

public sealed class SkyrimAuthoringConditionPresenter
{
    private readonly SkyrimConditionExpressionFormatter _formatter;

    public SkyrimAuthoringConditionPresenter(
        IIdentityResolver? identityResolver = null)
    {
        _formatter = new SkyrimConditionExpressionFormatter(
            identityResolver);
    }

    public SkyrimAuthoringConditionPresentation Present(
        AuthoringCondition? condition,
        SkyrimQuestTopology topology)
    {
        ArgumentNullException.ThrowIfNull(topology);
        if (condition is null)
        {
            return new SkyrimAuthoringConditionPresentation(
                "(Incomplete condition preset)",
                "Complete the required preset fields.",
                false);
        }
        if (condition.Instance.DefinitionId.Value.StartsWith(
                "legacy.",
                StringComparison.Ordinal)
            && !AuthoringConditionPresetRegistry.IsComplete(condition))
        {
            return new SkyrimAuthoringConditionPresentation(
                "(Incomplete condition preset)",
                "Complete the required preset fields.",
                false);
        }

        var instance = NormalizeLegacy(condition);
        var result = _formatter.Present(instance, topology);
        return new SkyrimAuthoringConditionPresentation(
            result.EngineExpression,
            result.Summary,
            result.SupportLevel == ConditionSupportLevel.FullyRecognized
                && result.Diagnostics.Count == 0);
    }

    public static ConditionInstance NormalizeLegacy(
        AuthoringCondition condition)
    {
        if (!condition.Instance.DefinitionId.Value.StartsWith(
            "legacy.",
            StringComparison.Ordinal))
        {
            return condition.Instance;
        }
        var definitionId = condition.Preset switch
        {
            AuthoringConditionPreset.SpeakerMatchesQuestAlias =>
                "skyrim.alias.speaker-matches",
            AuthoringConditionPreset.ActorIdentity =>
                "skyrim.identity.actor",
            AuthoringConditionPreset.ItemCount =>
                "skyrim.inventory.item-count",
            AuthoringConditionPreset.QuestStage =>
                "skyrim.quest.stage",
            AuthoringConditionPreset.RelationshipRank =>
                "skyrim.relationship.rank",
            _ => throw new ArgumentOutOfRangeException(),
        };
        var parameterId = condition.Preset switch
        {
            AuthoringConditionPreset.SpeakerMatchesQuestAlias => "alias",
            AuthoringConditionPreset.ActorIdentity => "actor",
            AuthoringConditionPreset.ItemCount => "item",
            AuthoringConditionPreset.QuestStage => "quest",
            AuthoringConditionPreset.RelationshipRank => "otherActor",
            _ => "reference",
        };
        var kind = SkyrimConditionLibrary.Default.Find(
                new ConditionDefinitionId(definitionId))
            ?.Parameters.FirstOrDefault()?.Kind
            ?? ConditionParameterKind.ActorOrReferenceIdentity;
        var raw = condition.AliasId?.ToString(
                CultureInfo.InvariantCulture)
            ?? condition.Reference;
        var parameters = string.IsNullOrWhiteSpace(raw)
            ? []
            : new[]
            {
                new ConditionParameterValue(parameterId, kind, raw),
            };
        return new ConditionInstance(
            new ConditionDefinitionId(definitionId),
            parameters,
            ConditionRunOnTargetKind.Subject,
            condition.Comparison,
            condition.Value
                ?? (condition.Preset is
                    AuthoringConditionPreset.SpeakerMatchesQuestAlias
                    or AuthoringConditionPreset.ActorIdentity
                        ? "1"
                        : null));
    }
}
