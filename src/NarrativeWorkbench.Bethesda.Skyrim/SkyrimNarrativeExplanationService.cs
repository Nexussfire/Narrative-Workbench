namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimNarrativeExplanationService
    : INarrativeExplanationService
{
    private readonly SkyrimConditionExplanationService _conditions = new();
    private readonly SkyrimScriptExplanationService _scripts = new();

    public NarrativeExplanation Explain(
        SkyrimNarrativeNode node,
        SkyrimQuestTopology topology)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(topology);

        var conditionElements = ConditionElements(node, topology).ToArray();
        var conditionExplanations = conditionElements
            .Select(condition => _conditions.Explain(condition, topology))
            .ToArray();
        var scripts = ScriptElements(node, topology).ToArray();
        var scriptExplanations = scripts.Select(_scripts.Explain).ToArray();
        var aliases = AliasElements(node, topology)
            .Select(alias => SkyrimQuestAliasResolver.FromElement(
                topology,
                alias))
            .ToArray();
        var aliasSections = aliases.Select(alias =>
            new NarrativeExplanationSection(
                $"Alias role: {alias.RoleLabel}",
                alias.CreateDetails()))
            .ToArray();
        var primaryCondition = conditionExplanations.FirstOrDefault();
        var sourceContext = node.SourceIdentities.Select(identity =>
            $"{identity.Identifier} [{identity.SourcePlugin}; "
            + $"{identity.Scope}]");
        var warnings = conditionExplanations.SelectMany(item => item.Warnings)
            .Concat(scriptExplanations.SelectMany(item => item.Warnings))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var dialogueText = node.Kind is SkyrimNarrativeNodeKind.NpcResponse
            or SkyrimNarrativeNodeKind.PlayerChoice
            ? node.DisplayLabel
            : null;

        if (node.Kind == SkyrimNarrativeNodeKind.ConditionGate
            && primaryCondition is not null)
        {
            return new NarrativeExplanation(
                conditionExplanations.Length == 1
                    ? primaryCondition.Title
                    : $"Conditions: {conditionExplanations.Length} Requirements",
                conditionExplanations.Length == 1
                    ? primaryCondition.Summary
                    : $"This path is available only when all "
                        + $"{conditionExplanations.Length} recorded conditions "
                        + "pass.",
                NarrativeExplanationCategory.DialogueAvailability,
                LowestConfidence(conditionExplanations),
                conditionExplanations.SelectMany(item => item.Sections)
                    .Concat(aliasSections),
                engineExpression: string.Join(
                    Environment.NewLine,
                    conditionExplanations.Select(item => item.EngineExpression)
                        .Where(value => !string.IsNullOrWhiteSpace(value))),
                rawSourceContext: sourceContext.Concat(
                    conditionExplanations.SelectMany(
                        item => item.RawSourceContext))
                    .Concat(aliases.SelectMany(
                        alias => alias.CreateRawContext())),
                scriptsOrFragments: scriptExplanations.Select(
                    item => item.Summary),
                warnings: warnings);
        }

        var title = SkyrimNodeTitleService.CreateTitle(
            node,
            conditionExplanations,
            scriptExplanations);
        return new NarrativeExplanation(
            title,
            NodeSummary(
                node,
                conditionExplanations,
                scriptExplanations,
                aliases),
            NodeCategory(node),
            NodeConfidence(node, conditionExplanations),
            conditionExplanations.SelectMany(item => item.Sections)
                .Concat(aliasSections),
            dialogueText,
            conditionExplanations.FirstOrDefault()?.EngineExpression,
            sourceContext.Concat(conditionExplanations.SelectMany(
                item => item.RawSourceContext))
                .Concat(aliases.SelectMany(
                    alias => alias.CreateRawContext())),
            scriptExplanations.Select(item => item.Summary),
            warnings);
    }

    private static IEnumerable<SkyrimTopologyElement> ConditionElements(
        SkyrimNarrativeNode node,
        SkyrimQuestTopology topology)
    {
        return RelatedElements(node, topology)
            .Where(element =>
                element.Kind == SkyrimTopologyElementKind.Condition)
            .DistinctBy(element => element.SourceIdentifier, StringComparer.Ordinal)
            .OrderBy(element => element.SourceIdentifier, StringComparer.Ordinal);
    }

    private static IEnumerable<SkyrimTopologyElement> ScriptElements(
        SkyrimNarrativeNode node,
        SkyrimQuestTopology topology)
    {
        return RelatedElements(node, topology)
            .Where(element =>
                element.Kind == SkyrimTopologyElementKind.ScriptOrFragment)
            .DistinctBy(element => element.SourceIdentifier, StringComparer.Ordinal)
            .OrderBy(element => element.SourceIdentifier, StringComparer.Ordinal);
    }

    private static IEnumerable<SkyrimTopologyElement> AliasElements(
        SkyrimNarrativeNode node,
        SkyrimQuestTopology topology)
    {
        return node.SourceIdentities
            .SelectMany(identity => topology.GetOutgoing(identity.Identifier))
            .Where(relationship =>
                relationship.Kind == SkyrimTopologyRelationshipKind.UsesAlias)
            .Select(relationship =>
                topology.FindElement(relationship.TargetIdentifier))
            .Where(element =>
                element?.Kind == SkyrimTopologyElementKind.Alias)
            .Cast<SkyrimTopologyElement>()
            .DistinctBy(
                element => element.SourceIdentifier,
                StringComparer.Ordinal)
            .OrderBy(
                element => element.SourceIdentifier,
                StringComparer.Ordinal);
    }

    private static IEnumerable<SkyrimTopologyElement> RelatedElements(
        SkyrimNarrativeNode node,
        SkyrimQuestTopology topology)
    {
        foreach (var identity in node.SourceIdentities)
        {
            if (topology.FindElement(identity.Identifier) is { } source)
            {
                yield return source;
            }

            foreach (var relationship in topology.GetOutgoing(identity.Identifier))
            {
                if (topology.FindElement(relationship.TargetIdentifier) is { } target)
                {
                    yield return target;
                }
            }
        }
    }

    private static string NodeSummary(
        SkyrimNarrativeNode node,
        IReadOnlyList<NarrativeExplanation> conditions,
        IReadOnlyList<NarrativeExplanation> scripts,
        IReadOnlyList<SkyrimQuestAliasResolution> aliases)
    {
        if (conditions.Count > 0)
        {
            return conditions.Count == 1
                ? conditions[0].Summary
                : $"This node is available only when all {conditions.Count} "
                    + "recorded conditions pass.";
        }

        if (aliases.Count > 0)
        {
            var roles = string.Join(
                ", ",
                aliases.Select(alias => alias.RoleLabel));
            return $"This node uses the following quest alias "
                + $"role{(aliases.Count == 1 ? string.Empty : "s")}: "
                + $"{roles}. A fixed or forced reference identifies a "
                + "possible role filler; it does not replace the role.";
        }

        if (scripts.Count > 0)
        {
            return scripts.Count == 1
                ? scripts[0].Summary
                : $"This node has {scripts.Count} attached scripts or "
                    + "fragments. Their internal behavior is not interpreted.";
        }

        return node.Kind switch
        {
            SkyrimNarrativeNodeKind.DialogueEntry =>
                "This node is an entry point into a mapped dialogue topic.",
            SkyrimNarrativeNodeKind.NpcResponse =>
                "This node contains a response defined by the selected plugin.",
            SkyrimNarrativeNodeKind.PlayerChoice =>
                "This node follows a recorded link to another dialogue topic.",
            SkyrimNarrativeNodeKind.SceneTransition =>
                "This node represents a recorded scene-to-topic relationship.",
            SkyrimNarrativeNodeKind.QuestStageReference =>
                "This node references recorded quest-stage data.",
            SkyrimNarrativeNodeKind.Terminal =>
                "This node marks the end of the currently mapped path.",
            SkyrimNarrativeNodeKind.Unresolved =>
                "The source relationship for this node is not fully resolved.",
            _ => "This node represents imported Skyrim narrative data.",
        };
    }

    private static NarrativeExplanationCategory NodeCategory(
        SkyrimNarrativeNode node) =>
        node.Kind switch
        {
            SkyrimNarrativeNodeKind.ConditionGate =>
                NarrativeExplanationCategory.DialogueAvailability,
            SkyrimNarrativeNodeKind.SceneTransition =>
                NarrativeExplanationCategory.SceneRequirement,
            SkyrimNarrativeNodeKind.QuestStageReference =>
                NarrativeExplanationCategory.StageEffect,
            SkyrimNarrativeNodeKind.Unresolved =>
                NarrativeExplanationCategory.UnknownOrUnsupported,
            _ => NarrativeExplanationCategory.StateCheck,
        };

    private static NarrativeExplanationConfidence NodeConfidence(
        SkyrimNarrativeNode node,
        IReadOnlyList<NarrativeExplanation> conditions)
    {
        if (conditions.Count > 0)
        {
            return LowestConfidence(conditions);
        }

        return node.SourceState switch
        {
            SkyrimNarrativeSourceState.Resolved =>
                NarrativeExplanationConfidence.Resolved,
            SkyrimNarrativeSourceState.PartiallyResolved =>
                NarrativeExplanationConfidence.PartiallyResolved,
            _ => NarrativeExplanationConfidence.Unknown,
        };
    }

    private static NarrativeExplanationConfidence LowestConfidence(
        IReadOnlyList<NarrativeExplanation> explanations)
    {
        return explanations.Max(item => item.Confidence);
    }
}

public sealed class SkyrimScriptExplanationService
{
    public NarrativeExplanation Explain(SkyrimTopologyElement script)
    {
        ArgumentNullException.ThrowIfNull(script);
        if (script.Kind != SkyrimTopologyElementKind.ScriptOrFragment)
        {
            throw new ArgumentException(
                "Only script or fragment topology elements can be explained.",
                nameof(script));
        }

        var label = script.DisplayLabel;
        var summary = label.Contains("OnBegin", StringComparison.OrdinalIgnoreCase)
            ? "Runs an OnBegin dialogue fragment."
            : label.Contains("OnEnd", StringComparison.OrdinalIgnoreCase)
                ? "Runs an OnEnd dialogue fragment."
                : label.Equals("VMAD present", StringComparison.Ordinal)
                    ? "This source record contains VMAD data."
                    : $"Attached script or fragment: {label}.";
        return new NarrativeExplanation(
            label.Contains("OnBegin", StringComparison.OrdinalIgnoreCase)
                ? "Script: OnBegin Fragment"
                : label.Contains("OnEnd", StringComparison.OrdinalIgnoreCase)
                    ? "Script: OnEnd Fragment"
                    : $"Script: {label}",
            summary,
            NarrativeExplanationCategory.ScriptAction,
            NarrativeExplanationConfidence.PartiallyResolved,
            scriptsOrFragments: [label],
            rawSourceContext: [script.SourceIdentifier],
            warnings:
            [
                "Narrative Workbench does not interpret arbitrary Papyrus "
                    + "behavior.",
            ]);
    }
}

public static class SkyrimNodeTitleService
{
    public static string CreateTitle(
        SkyrimNarrativeNode node,
        IReadOnlyList<NarrativeExplanation> conditions,
        IReadOnlyList<NarrativeExplanation> scripts)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(scripts);

        if (node.Kind == SkyrimNarrativeNodeKind.ConditionGate)
        {
            return conditions.Count == 1
                ? conditions[0].Title
                : conditions.Count > 1
                    ? $"Conditions: {conditions.Count} Requirements"
                    : "Condition: Recorded Requirement";
        }

        var prefix = node.Kind switch
        {
            SkyrimNarrativeNodeKind.DialogueEntry => "Dialogue Entry",
            SkyrimNarrativeNodeKind.NpcResponse => "NPC Response",
            SkyrimNarrativeNodeKind.PlayerChoice => "Player Choice",
            SkyrimNarrativeNodeKind.SceneTransition => "Scene Transition",
            SkyrimNarrativeNodeKind.QuestStageReference => "Quest Stage",
            SkyrimNarrativeNodeKind.Terminal => "Terminal",
            SkyrimNarrativeNodeKind.Unresolved => "Unresolved",
            _ => "Narrative Node",
        };
        var purpose = NormalizeWhitespace(node.DisplayLabel);
        return string.IsNullOrWhiteSpace(purpose)
            ? prefix
            : $"{prefix}: {purpose}";
    }

    private static string NormalizeWhitespace(string value)
    {
        return string.Join(
            " ",
            value.Split(
                (char[]?)null,
                StringSplitOptions.RemoveEmptyEntries
                    | StringSplitOptions.TrimEntries));
    }
}

public static class SkyrimDiagnosticPresentationService
{
    public static string Present(SkyrimNarrativeProjectionDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        var message = diagnostic.Message;
        if (message.Contains(
            "does not traverse winning overrides or master-only records",
            StringComparison.OrdinalIgnoreCase))
        {
            return "Informational context: Selected-plugin view. This graph "
                + "shows narrative records defined in the selected plugin; "
                + "external load-order overrides are intentionally outside "
                + "the current scope.";
        }

        if (message.Contains("unresolved", StringComparison.OrdinalIgnoreCase)
            || message.Contains("not resolved", StringComparison.OrdinalIgnoreCase))
        {
            return $"Unresolved identity: {message}";
        }

        if (message.Contains("reference cache", StringComparison.OrdinalIgnoreCase))
        {
            return $"Missing reference cache: {message}";
        }

        if (message.Contains("localized", StringComparison.OrdinalIgnoreCase)
            || message.Contains("string resource", StringComparison.OrdinalIgnoreCase))
        {
            return $"Missing localized text: {message}";
        }

        if (message.Contains("corrupt", StringComparison.OrdinalIgnoreCase))
        {
            return $"Corrupt source data: {message}";
        }

        return diagnostic.Severity switch
        {
            QuestReadDiagnosticSeverity.Information =>
                $"Informational context: {message}",
            QuestReadDiagnosticSeverity.Warning =>
                $"Known limitation: {message}",
            _ => $"Load failure: {message}",
        };
    }
}
