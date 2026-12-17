using System.Globalization;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimStageNarrativeSummaryService
{
    private readonly SkyrimConditionExplanationService _conditions = new();

    public StageNarrativeSummary Build(
        int stageNumber,
        SkyrimQuestTopology topology,
        SkyrimNarrativeProjection projection,
        SkyrimNarrativePathCatalog paths,
        string? stageNameOrLogText = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(paths);
        cancellationToken.ThrowIfCancellationRequested();

        var stage = topology.Elements.FirstOrDefault(element =>
            element.Kind == SkyrimTopologyElementKind.Stage
            && ParseInteger(element.Metadata.GetValueOrDefault(
                "StageNumber")) == stageNumber);
        var diagnostics = new List<StageSummaryDiagnostic>();
        if (stage is null)
        {
            diagnostics.Add(new StageSummaryDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                $"Stage {stageNumber} has no mapped source stage record."));
        }

        var associations = FindConditionAssociations(
            stageNumber,
            topology,
            projection,
            cancellationToken).ToArray();
        var directNodeIds = associations
            .Select(value => value.Node.ProjectionIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var active = new List<StageNarrativeItem>();
        foreach (var group in associations.GroupBy(
            value => value.Node.ProjectionIdentifier,
            StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = group.First().Node;
            var conditionSummaries = group.Select(value =>
                value.ConditionSummary).ToArray();
            active.Add(ItemForNode(
                node,
                group.First().Association,
                group.Min(value => value.Confidence),
                "Structured quest-stage condition metadata.",
                paths.Find(node.ProjectionIdentifier),
                topology,
                projection,
                conditionSummaries));
        }

        var relatedIds = projection.Connections
            .Where(connection =>
                directNodeIds.Contains(connection.SourceNodeIdentifier)
                || directNodeIds.Contains(connection.TargetNodeIdentifier))
            .SelectMany(connection => new[]
            {
                connection.SourceNodeIdentifier,
                connection.TargetNodeIdentifier,
            })
            .Where(identifier => !directNodeIds.Contains(identifier))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var related = relatedIds
            .Select(projection.FindNode)
            .Where(node => node is not null)
            .Cast<SkyrimNarrativeNode>()
            .Select(node => ItemForNode(
                node,
                StageNarrativeAssociationKind.StageIndependent,
                StageRelationshipConfidence.StronglyDerived,
                "This node is directly connected to stage-gated content; "
                    + "the source does not prove stage ownership.",
                paths.Find(node.ProjectionIdentifier),
                topology,
                projection,
                []))
            .ToArray();
        cancellationToken.ThrowIfCancellationRequested();

        var entries = ExplicitEntries(
            stageNumber,
            topology,
            projection,
            paths).ToList();
        if (entries.Count == 0)
        {
            entries.Add(new StageNarrativeItem(
                StageNarrativeItemKind.EntryReason,
                stageNumber == 0
                    ? "Initial/default numeric state"
                    : "Entry cause not proven",
                stageNumber == 0
                    ? "No prior stage is recorded, but the source does not "
                        + "prove that the quest starts by setting Stage 0."
                    : "No structured transition in the loaded topology "
                        + $"proves what enters Stage {stageNumber}.",
                StageNarrativeAssociationKind.Unresolved,
                StageRelationshipConfidence.Partial,
                "Stage records and stage checks describe state, not the "
                    + "event that caused it."));
        }

        var outcomes = BuildOutcomes(
            active,
            related,
            topology,
            projection,
            paths).ToList();
        outcomes.AddRange(ExplicitOutcomes(
            stageNumber,
            topology,
            projection,
            paths));
        outcomes = outcomes
            .DistinctBy(
                item => (item.Kind, item.Title,
                    item.NavigationTargetNodeIdentifier))
            .ToList();
        if (!outcomes.Any(item => item.Kind
            == StageNarrativeItemKind.StageTransition))
        {
            diagnostics.Add(new StageSummaryDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                "No structured source evidence proves a transition away "
                    + $"from Stage {stageNumber}. Conversation flow is shown "
                    + "separately and is not treated as a stage change."));
        }
        if (!topology.Completeness.IsComplete)
        {
            diagnostics.Add(new StageSummaryDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                "The summary is limited to the selected-plugin topology; "
                    + "master-only and winning-override relationships are "
                    + "not traversed."));
        }
        if (associations.Any(value => !value.IsCurrentQuest))
        {
            diagnostics.Add(new StageSummaryDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                "Some stage checks target another or unresolved quest and "
                    + "are not presented as ownership by this stage."));
        }
        if (active.Select(item => item.NavigationTargetNodeIdentifier)
            .Where(id => id is not null)
            .Select(id => paths.Find(id!))
            .Any(context => context?.LocalOrderLabel
                == "Response order is not proven"))
        {
            diagnostics.Add(new StageSummaryDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                "Response order is not proven for some related dialogue."));
        }

        return new StageNarrativeSummary(
            topology.QuestSourceIdentifier,
            stageNumber,
            stageNameOrLogText,
            stage?.SourceIdentifier
                ?? $"{topology.QuestSourceIdentifier}/stage/{stageNumber}",
            topology.Completeness.IsComplete && stage is not null,
            entries,
            active,
            related,
            outcomes,
            diagnostics);
    }

    public static IReadOnlySet<string> GetAssociatedConditionSourceIdentifiers(
        int stageNumber,
        SkyrimQuestTopology topology)
    {
        ArgumentNullException.ThrowIfNull(topology);
        return topology.Elements
            .Where(element =>
                element.Kind == SkyrimTopologyElementKind.Condition)
            .Select(condition => EvaluateStageCondition(
                stageNumber,
                topology.QuestSourceIdentifier,
                condition))
            .Where(result => result.IsStageCondition
                && result.IsCurrentQuest
                && result.Association is
                    StageNarrativeAssociationKind.RequiresExactStage
                    or StageNarrativeAssociationKind.RequiresStageRange)
            .GroupBy(result => ConditionOwner(topology, result.Condition))
            .Where(group => group.All(result => result.Matches))
            .SelectMany(group => group.Select(result =>
                result.Condition.SourceIdentifier))
            .ToHashSet(StringComparer.Ordinal);
    }

    private IEnumerable<ConditionAssociation> FindConditionAssociations(
        int selectedStage,
        SkyrimQuestTopology topology,
        SkyrimNarrativeProjection projection,
        CancellationToken cancellationToken)
    {
        var evaluated = new List<EvaluatedCondition>();
        foreach (var condition in topology.Elements.Where(element =>
                     element.Kind == SkyrimTopologyElementKind.Condition))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = EvaluateStageCondition(
                selectedStage,
                topology.QuestSourceIdentifier,
                condition);
            if (!result.IsStageCondition)
            {
                continue;
            }
            var node = projection.Nodes.FirstOrDefault(candidate =>
                candidate.SourceIdentities.Any(identity =>
                    identity.Identifier == condition.SourceIdentifier));
            if (node is null)
            {
                continue;
            }
            evaluated.Add(result with { Node = node });
        }

        foreach (var nodeGroup in evaluated.GroupBy(
                     result => result.Node!.ProjectionIdentifier,
                     StringComparer.Ordinal))
        {
            var currentStageConstraints = nodeGroup.Where(result =>
                    result.IsCurrentQuest
                    && result.Association is
                        StageNarrativeAssociationKind.RequiresExactStage
                        or StageNarrativeAssociationKind.RequiresStageRange)
                .ToArray();
            IEnumerable<EvaluatedCondition> included;
            StageNarrativeAssociationKind? groupAssociation = null;
            StageRelationshipConfidence? groupConfidence = null;
            if (currentStageConstraints.Length > 0)
            {
                if (!currentStageConstraints.All(result => result.Matches))
                {
                    continue;
                }

                var hasOrCondition = currentStageConstraints.Any(result =>
                    result.Condition.Metadata.GetValueOrDefault(
                        "IsOrCondition") == bool.TrueString);
                groupAssociation = hasOrCondition
                    ? StageNarrativeAssociationKind.Ambiguous
                    : currentStageConstraints.Any(result =>
                        result.Association
                            == StageNarrativeAssociationKind.RequiresStageRange)
                        ? StageNarrativeAssociationKind.RequiresStageRange
                        : StageNarrativeAssociationKind.RequiresExactStage;
                groupConfidence = hasOrCondition
                    ? StageRelationshipConfidence.Ambiguous
                    : StageRelationshipConfidence.Proven;
                included = currentStageConstraints;
            }
            else
            {
                included = nodeGroup.Where(result => result.Matches);
            }

            foreach (var result in included)
            {
                var association = groupAssociation ?? result.Association;
                var confidence = groupConfidence ?? result.Confidence;
                var explanation = _conditions.Explain(
                    result.Condition,
                    topology);
                yield return new ConditionAssociation(
                    result.Node!,
                    association,
                    confidence,
                    result.IsCurrentQuest,
                    new StageConditionSummary(
                        explanation.Title,
                        explanation.Summary,
                        association,
                        confidence,
                        result.Condition.SourceIdentifier));
            }
        }
    }

    private static EvaluatedCondition EvaluateStageCondition(
        int selectedStage,
        string currentQuest,
        SkyrimTopologyElement condition)
    {
        var function = condition.Metadata.GetValueOrDefault("Function");
        int? comparedStage = function switch
        {
            "GetStage" => ParseInteger(condition.Metadata.GetValueOrDefault(
                "ComparisonValueRaw")),
            "GetStageDone" => ParseInteger(
                condition.Metadata.GetValueOrDefault("Parameter2Raw")
                ?? condition.Metadata.GetValueOrDefault("Parameter2Display")),
            _ => null,
        };
        if (comparedStage is null)
        {
            return new EvaluatedCondition(condition);
        }
        var questIdentity = condition.Metadata.GetValueOrDefault(
            "Parameter1Identity");
        var isCurrentQuest = questIdentity is null
            || questIdentity.Equals(currentQuest, StringComparison.Ordinal);
        if (!isCurrentQuest)
        {
            var externalAssociation = condition.SourceIdentity.Scope
                    == SkyrimTopologySourceScope.ExternalReferenceUnresolved
                ? StageNarrativeAssociationKind.Unresolved
                : StageNarrativeAssociationKind.ReferencesStage;
            var externalConfidence = externalAssociation
                    == StageNarrativeAssociationKind.Unresolved
                ? StageRelationshipConfidence.Unresolved
                : StageRelationshipConfidence.Partial;
            return new EvaluatedCondition(
                condition,
                true,
                selectedStage == comparedStage,
                false,
                externalAssociation,
                externalConfidence);
        }
        if (function == "GetStageDone")
        {
            return new EvaluatedCondition(
                condition,
                true,
                selectedStage == comparedStage,
                true,
                StageNarrativeAssociationKind.ReferencesStage,
                StageRelationshipConfidence.Proven);
        }
        var symbol = condition.Metadata.GetValueOrDefault(
            "ComparisonOperatorSymbol")
            ?? condition.Metadata.GetValueOrDefault("ComparisonOperator");
        var association = symbol is "==" or "EqualTo" or null
            ? StageNarrativeAssociationKind.RequiresExactStage
            : StageNarrativeAssociationKind.RequiresStageRange;
        var matches = symbol switch
        {
            ">" or "GreaterThan" => selectedStage > comparedStage,
            ">=" or "GreaterThanOrEqualTo" => selectedStage >= comparedStage,
            "<" or "LessThan" => selectedStage < comparedStage,
            "<=" or "LessThanOrEqualTo" => selectedStage <= comparedStage,
            "!=" or "NotEqualTo" => selectedStage != comparedStage,
            _ => selectedStage == comparedStage,
        };
        return new EvaluatedCondition(
            condition,
            true,
            matches,
            true,
            association,
            StageRelationshipConfidence.Proven);
    }

    private static string ConditionOwner(
        SkyrimQuestTopology topology,
        SkyrimTopologyElement condition) => topology
        .GetIncoming(condition.SourceIdentifier)
        .FirstOrDefault(relationship =>
            relationship.Kind == SkyrimTopologyRelationshipKind.GatedBy)
        ?.SourceIdentifier ?? condition.SourceIdentifier;

    private static StageNarrativeItem ItemForNode(
        SkyrimNarrativeNode node,
        StageNarrativeAssociationKind association,
        StageRelationshipConfidence confidence,
        string evidence,
        SkyrimNarrativeNodePathContext? path,
        SkyrimQuestTopology topology,
        SkyrimNarrativeProjection projection,
        IEnumerable<StageConditionSummary> conditions)
    {
        var (purpose, _, purposeEvidence) =
            ClassifyDialoguePurpose(node, topology, projection);
        var kind = node.Kind switch
        {
            SkyrimNarrativeNodeKind.DialogueEntry =>
                StageNarrativeItemKind.DialogueEntry,
            SkyrimNarrativeNodeKind.NpcResponse =>
                StageNarrativeItemKind.NpcResponse,
            SkyrimNarrativeNodeKind.PlayerChoice =>
                StageNarrativeItemKind.PlayerChoice,
            SkyrimNarrativeNodeKind.ConditionGate =>
                StageNarrativeItemKind.ConditionGroup,
            SkyrimNarrativeNodeKind.SceneTransition =>
                StageNarrativeItemKind.Scene,
            SkyrimNarrativeNodeKind.Terminal =>
                StageNarrativeItemKind.EndConversation,
            SkyrimNarrativeNodeKind.Unresolved =>
                StageNarrativeItemKind.Unresolved,
            _ => StageNarrativeItemKind.Unresolved,
        };
        var title = purpose == SkyrimDialoguePurpose.UnknownOrUnclassified
            ? node.Kind.ToString()
            : PurposeLabel(purpose);
        return new StageNarrativeItem(
            kind,
            title,
            node.DisplayLabel,
            association,
            confidence,
            evidence + " " + purposeEvidence,
            node.ProjectionIdentifier,
            path?.PathLabel,
            purpose,
            conditions);
    }

    public static (
        SkyrimDialoguePurpose Purpose,
        StageRelationshipConfidence Confidence,
        string Evidence) ClassifyDialoguePurpose(
            SkyrimNarrativeNode node,
            SkyrimQuestTopology topology,
            SkyrimNarrativeProjection projection)
    {
        if (node.Kind == SkyrimNarrativeNodeKind.SceneTransition)
        {
            return (
                SkyrimDialoguePurpose.SceneDialogue,
                StageRelationshipConfidence.Proven,
                "The projection identifies a scene-to-topic transition.");
        }
        var elements = node.SourceIdentities
            .Select(identity => topology.FindElement(identity.Identifier))
            .Where(element => element is not null)
            .Cast<SkyrimTopologyElement>()
            .ToArray();
        var topic = elements.FirstOrDefault(element =>
            element.Kind == SkyrimTopologyElementKind.DialogueTopic);
        var branch = elements.FirstOrDefault(element =>
            element.Kind == SkyrimTopologyElementKind.DialogueBranch)
            ?? (topic is null
                ? null
                : topology.GetIncoming(topic.SourceIdentifier)
                    .Select(relationship =>
                        topology.FindElement(relationship.SourceIdentifier))
                    .FirstOrDefault(element => element?.Kind
                        == SkyrimTopologyElementKind.DialogueBranch));
        if (topic?.Metadata.GetValueOrDefault("TopicCategory") == "Scene"
            || topic?.Metadata.GetValueOrDefault("TopicSubtype") == "Scene")
        {
            return (
                SkyrimDialoguePurpose.SceneDialogue,
                StageRelationshipConfidence.Proven,
                "The source topic category or subtype is Scene.");
        }
        if (topic?.Metadata.GetValueOrDefault("TopicSubtype") == "Hello")
        {
            return (
                SkyrimDialoguePurpose.Greeting,
                StageRelationshipConfidence.Proven,
                "The source topic subtype is Hello.");
        }
        if (branch?.Metadata.GetValueOrDefault("BranchFlags")
            ?.Split(',').Any(value => value.Trim() == "Blocking") == true)
        {
            return (
                SkyrimDialoguePurpose.BlockingTopic,
                StageRelationshipConfidence.Proven,
                "The source branch has the Blocking flag.");
        }
        if (branch?.Metadata.GetValueOrDefault("BranchCategory") == "Player")
        {
            return (
                SkyrimDialoguePurpose.PlayerInitiatedTopic,
                StageRelationshipConfidence.Proven,
                "The source branch category is Player.");
        }
        if (topic?.Metadata.GetValueOrDefault("TopicCategory") == "Misc")
        {
            return (
                SkyrimDialoguePurpose.BanterOrMiscellaneous,
                StageRelationshipConfidence.Proven,
                "The source topic category is Misc.");
        }
        if (node.Kind == SkyrimNarrativeNodeKind.DialogueEntry
            && projection.Connections.Any(connection =>
                connection.TargetNodeIdentifier == node.ProjectionIdentifier
                && connection.Kind
                    == SkyrimNarrativeConnectionKind.ReturnOrLink))
        {
            return (
                SkyrimDialoguePurpose.ReturnTopic,
                StageRelationshipConfidence.StronglyDerived,
                "An explicit topic link enters this dialogue topic.");
        }
        if (node.Kind == SkyrimNarrativeNodeKind.ConditionGate)
        {
            return (
                SkyrimDialoguePurpose.AmbientOrConditionalTopic,
                StageRelationshipConfidence.Partial,
                "The node is condition-gated; no stronger purpose metadata "
                    + "is available.");
        }
        return (
            SkyrimDialoguePurpose.UnknownOrUnclassified,
            StageRelationshipConfidence.Partial,
            "No source category, subtype, flag, or structural relationship "
                + "proves a narrative purpose.");
    }

    private static IEnumerable<StageNarrativeItem> BuildOutcomes(
        IEnumerable<StageNarrativeItem> active,
        IEnumerable<StageNarrativeItem> related,
        SkyrimQuestTopology topology,
        SkyrimNarrativeProjection projection,
        SkyrimNarrativePathCatalog paths)
    {
        var nodeIds = active.Concat(related)
            .Select(item => item.NavigationTargetNodeIdentifier)
            .Where(id => id is not null)
            .Cast<string>()
            .ToHashSet(StringComparer.Ordinal);
        foreach (var connection in projection.Connections.Where(connection =>
            nodeIds.Contains(connection.SourceNodeIdentifier)))
        {
            var target = projection.FindNode(connection.TargetNodeIdentifier)!;
            var (kind, title, association, confidence) = connection.Kind switch
            {
                SkyrimNarrativeConnectionKind.ReturnOrLink => (
                    StageNarrativeItemKind.TopicLink,
                    "Return or topic link",
                    StageNarrativeAssociationKind.StageIndependent,
                    StageRelationshipConfidence.Proven),
                SkyrimNarrativeConnectionKind.Scene => (
                    StageNarrativeItemKind.Scene,
                    "Scene transition",
                    StageNarrativeAssociationKind.StageIndependent,
                    StageRelationshipConfidence.Proven),
                SkyrimNarrativeConnectionKind.Unresolved => (
                    StageNarrativeItemKind.Unresolved,
                    "Unresolved continuation",
                    StageNarrativeAssociationKind.Unresolved,
                    StageRelationshipConfidence.Unresolved),
                _ when target.Kind == SkyrimNarrativeNodeKind.Terminal => (
                    StageNarrativeItemKind.EndConversation,
                    "End conversation",
                    StageNarrativeAssociationKind.StageIndependent,
                    StageRelationshipConfidence.Proven),
                _ => (
                    StageNarrativeItemKind.ContinueDialogue,
                    "Continue dialogue",
                    StageNarrativeAssociationKind.StageIndependent,
                    StageRelationshipConfidence.StronglyDerived),
            };
            yield return new StageNarrativeItem(
                kind,
                title,
                connection.DisplayLabel ?? target.DisplayLabel,
                association,
                confidence,
                "This is a mapped narrative connection, not a claimed "
                    + "quest-stage transition.",
                target.ProjectionIdentifier,
                paths.Find(target.ProjectionIdentifier)?.PathLabel);
        }
    }

    private static IEnumerable<StageNarrativeItem> ExplicitEntries(
        int stageNumber,
        SkyrimQuestTopology topology,
        SkyrimNarrativeProjection projection,
        SkyrimNarrativePathCatalog paths) =>
        ExplicitTransitions(
            stageNumber,
            topology,
            projection,
            paths,
            enters: true);

    private static IEnumerable<StageNarrativeItem> ExplicitOutcomes(
        int stageNumber,
        SkyrimQuestTopology topology,
        SkyrimNarrativeProjection projection,
        SkyrimNarrativePathCatalog paths) =>
        ExplicitTransitions(
            stageNumber,
            topology,
            projection,
            paths,
            enters: false);

    private static IEnumerable<StageNarrativeItem> ExplicitTransitions(
        int stageNumber,
        SkyrimQuestTopology topology,
        SkyrimNarrativeProjection projection,
        SkyrimNarrativePathCatalog paths,
        bool enters)
    {
        foreach (var element in topology.Elements)
        {
            var target = ParseInteger(element.Metadata.GetValueOrDefault(
                "TargetStageNumber"));
            var source = ParseInteger(element.Metadata.GetValueOrDefault(
                "SourceStageNumber"));
            var isMatch = enters ? target == stageNumber : source == stageNumber;
            if (!isMatch)
            {
                continue;
            }
            var node = projection.Nodes.FirstOrDefault(candidate =>
                candidate.SourceIdentities.Any(identity =>
                    identity.Identifier == element.SourceIdentifier));
            var unresolved = element.SourceIdentity.Scope
                == SkyrimTopologySourceScope.ExternalReferenceUnresolved;
            yield return new StageNarrativeItem(
                StageNarrativeItemKind.StageTransition,
                enters ? $"Enter Stage {stageNumber}" :
                    $"Advance to Stage {target?.ToString() ?? "unknown"}",
                element.DisplayLabel,
                enters
                    ? StageNarrativeAssociationKind.EntersStage
                    : StageNarrativeAssociationKind.SetsStage,
                unresolved
                    ? StageRelationshipConfidence.Unresolved
                    : StageRelationshipConfidence.Proven,
                "Structured source metadata identifies the stage transition.",
                node?.ProjectionIdentifier,
                node is null
                    ? null
                    : paths.Find(node.ProjectionIdentifier)?.PathLabel);
        }
    }

    private static string PurposeLabel(SkyrimDialoguePurpose purpose) =>
        purpose switch
        {
            SkyrimDialoguePurpose.PlayerInitiatedTopic =>
                "Player-Initiated Topic",
            SkyrimDialoguePurpose.BanterOrMiscellaneous =>
                "Banter / Miscellaneous",
            SkyrimDialoguePurpose.BlockingTopic => "Blocking Topic",
            SkyrimDialoguePurpose.ReturnTopic => "Return Topic",
            SkyrimDialoguePurpose.SceneDialogue => "Scene Dialogue",
            SkyrimDialoguePurpose.AmbientOrConditionalTopic =>
                "Ambient / Conditional Topic",
            SkyrimDialoguePurpose.UnknownOrUnclassified =>
                "Unknown / Unclassified",
            _ => string.Concat(purpose.ToString().Select((character, index) =>
                index > 0 && char.IsUpper(character)
                    ? $" {character}"
                    : character.ToString())),
        };

    private static int? ParseInteger(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !double.TryParse(
                value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var number)
            || number < int.MinValue
            || number > int.MaxValue
            || Math.Abs(number - Math.Round(number)) > 0.0001)
        {
            return null;
        }
        return (int)Math.Round(number);
    }

    private sealed record ConditionAssociation(
        SkyrimNarrativeNode Node,
        StageNarrativeAssociationKind Association,
        StageRelationshipConfidence Confidence,
        bool IsCurrentQuest,
        StageConditionSummary ConditionSummary);

    private sealed record EvaluatedCondition(
        SkyrimTopologyElement Condition,
        bool IsStageCondition = false,
        bool Matches = false,
        bool IsCurrentQuest = true,
        StageNarrativeAssociationKind Association =
            StageNarrativeAssociationKind.Unresolved,
        StageRelationshipConfidence Confidence =
            StageRelationshipConfidence.Unresolved,
        SkyrimNarrativeNode? Node = null);
}
