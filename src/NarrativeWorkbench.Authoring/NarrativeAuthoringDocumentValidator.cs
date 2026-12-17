namespace NarrativeWorkbench.Authoring;

public sealed class NarrativeAuthoringDraftException : IOException
{
    public NarrativeAuthoringDraftException(string message)
        : base(message)
    {
    }

    public NarrativeAuthoringDraftException(
        string message,
        Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class NarrativeAuthoringDocumentValidator
{
    public void Validate(NarrativeAuthoringDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.FormatVersion
                < NarrativeAuthoringFormatVersion.OldestSupported
            || document.FormatVersion
                > NarrativeAuthoringFormatVersion.Current)
        {
            throw new NarrativeAuthoringDraftException(
                $"Unsupported .nwdraft format version "
                + $"'{document.FormatVersion}'. This application supports "
                + $"version {NarrativeAuthoringFormatVersion.Current}.");
        }

        RequireText(document.DocumentId, "document ID");
        RequireText(document.SourceAdapterId, "source adapter ID");
        RequireText(
            document.SourcePluginFilename,
            "source plugin filename");
        if (document.Origin == AuthoringQuestOrigin.SourceBacked)
        {
            RequireText(
                document.SourceQuestIdentity!,
                "source quest identity");
        }
        else if (document.SourceQuestIdentity is not null)
        {
            throw new NarrativeAuthoringDraftException(
                "A new quest draft cannot claim an imported source quest "
                + "identity.");
        }
        if (document.Origin == AuthoringQuestOrigin.NewQuest)
        {
            RequireText(document.AuthoringKey!, "AuthoringKey");
            RequireText(
                document.PluginBenchProjectId!,
                "PluginBench project association");
        }
        if (document.PluginBenchProjectId is not null
            && (document.PluginBenchManifestPath is null
                || document.PluginBenchBaselineRelativePath is null))
        {
            throw new NarrativeAuthoringDraftException(
                "A PluginBench-associated draft must retain its manifest "
                + "path and project-relative baseline path.");
        }
        if (document.ScriptEdits.Count > 0
            && document.PluginBenchProjectId is null)
        {
            throw new NarrativeAuthoringDraftException(
                "Papyrus source edits require a PluginBench-associated draft.");
        }
        var duplicateScript = document.ScriptEdits
            .GroupBy(edit => edit.ScriptIdentity, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateScript is not null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Duplicate script edit identity '{duplicateScript.Key}'.");
        }

        var duplicateNode = document.Nodes
            .GroupBy(node => node.AuthoringNodeId, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateNode is not null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Duplicate authoring node ID '{duplicateNode.Key}'.");
        }

        ValidateAliasFoundation(document);
        ValidateQuestIntent(document);
        ValidateNarrativeFlow(document);

        var nodeIds = document.Nodes
            .Select(node => node.AuthoringNodeId)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var node in document.Nodes)
        {
            RequireText(node.AuthoringNodeId, "authoring node ID");
            RequireText(node.Title, "authoring node title");
            if (node.IsSourceBacked
                && (string.IsNullOrWhiteSpace(node.SourceProjectionId)
                    || node.SourceLinks.Count == 0))
            {
                throw new NarrativeAuthoringDraftException(
                    $"Source-backed node '{node.AuthoringNodeId}' must retain "
                    + "its source projection ID and source links.");
            }

            var duplicatePin = node.Pins
                .GroupBy(pin => pin.PinId, StringComparer.Ordinal)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicatePin is not null)
            {
                throw new NarrativeAuthoringDraftException(
                    $"Node '{node.AuthoringNodeId}' has duplicate pin ID "
                    + $"'{duplicatePin.Key}'.");
            }
        }

        var duplicateConnection = document.Connections
            .GroupBy(
                connection => connection.AuthoringConnectionId,
                StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateConnection is not null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Duplicate authoring connection ID "
                + $"'{duplicateConnection.Key}'.");
        }

        foreach (var connection in document.Connections)
        {
            if (!nodeIds.Contains(connection.SourceNodeId)
                || !nodeIds.Contains(connection.TargetNodeId))
            {
                throw new NarrativeAuthoringDraftException(
                    $"Connection '{connection.AuthoringConnectionId}' "
                    + "references a missing node.");
            }

            ValidatePin(
                document.FindNode(connection.SourceNodeId)!,
                connection.SourcePinId,
                AuthoringPinDirection.Output,
                connection.AuthoringConnectionId);
            ValidatePin(
                document.FindNode(connection.TargetNodeId)!,
                connection.TargetPinId,
                AuthoringPinDirection.Input,
                connection.AuthoringConnectionId);
        }
    }

    private static void ValidateNarrativeFlow(
        NarrativeAuthoringDocument document)
    {
        var flow = document.NarrativeFlow;
        RejectDuplicate(flow.Conversations, value => value.ConversationId.Value, "conversation");
        RejectDuplicate(flow.AvailabilityPredicates, value => value.PredicateId.Value, "availability predicate");
        RejectDuplicate(flow.DialogueEffects, value => value.EffectId.Value, "dialogue effect");
        RejectDuplicate(flow.ActionIntents, value => value.ActionIntentId.Value, "action intent");
        RejectDuplicate(flow.SceneIntents, value => value.SceneIntentId.Value, "scene intent");
        RejectDuplicate(flow.ResetTriggers, value => value.ResetTriggerId.Value, "reset trigger");
        RejectDuplicate(flow.DialogueMenus, value => value.MenuId.Value, "dialogue menu");

        var conversations = flow.Conversations.ToDictionary(value => value.ConversationId);
        var nodeMembership = new HashSet<string>(StringComparer.Ordinal);
        foreach (var conversation in flow.Conversations)
        {
            RequireOwner(document, conversation.OwningQuestId, "Conversation");
            foreach (var nodeId in conversation.OrderedNodeIds)
            {
                if (document.FindNode(nodeId) is null)
                {
                    throw new NarrativeAuthoringDraftException(
                        $"Conversation '{conversation.ConversationId}' references missing node '{nodeId}'.");
                }
                if (!nodeMembership.Add(nodeId))
                {
                    throw new NarrativeAuthoringDraftException(
                        $"Dialogue node '{nodeId}' belongs to more than one authored conversation.");
                }
            }
        }

        var menuChoiceMembership = new HashSet<string>(StringComparer.Ordinal);
        foreach (var menu in flow.DialogueMenus)
        {
            RequireOwner(document, menu.OwningQuestId, "Dialogue menu");
            RequireConversation(conversations, menu.ConversationId, "Dialogue menu");
            var menuNode = document.FindNode(menu.MenuNodeId);
            if (menuNode?.Kind != AuthoringNodeKind.DialogueMenu)
            {
                throw new NarrativeAuthoringDraftException(
                    $"Dialogue menu '{menu.MenuId}' has no matching menu node.");
            }
            var conversation = conversations[menu.ConversationId];
            if (!conversation.OrderedNodeIds.Contains(menu.MenuNodeId,
                    StringComparer.Ordinal))
            {
                throw new NarrativeAuthoringDraftException(
                    $"Dialogue menu '{menu.MenuId}' is not a member of its conversation.");
            }

            var localChoices = new HashSet<string>(StringComparer.Ordinal);
            foreach (var choice in menu.Choices)
            {
                if (!localChoices.Add(choice.ChoiceNodeId))
                {
                    throw new NarrativeAuthoringDraftException(
                        $"Dialogue menu '{menu.MenuId}' contains duplicate choice '{choice.ChoiceNodeId}'.");
                }
                if (!menuChoiceMembership.Add(choice.ChoiceNodeId))
                {
                    throw new NarrativeAuthoringDraftException(
                        $"Dialogue choice '{choice.ChoiceNodeId}' belongs to more than one menu.");
                }
                if (document.FindNode(choice.ChoiceNodeId)?.Kind
                    != AuthoringNodeKind.PlayerChoice)
                {
                    throw new NarrativeAuthoringDraftException(
                        $"Dialogue menu '{menu.MenuId}' references missing or invalid choice '{choice.ChoiceNodeId}'.");
                }
                if (!conversation.OrderedNodeIds.Contains(choice.ChoiceNodeId,
                        StringComparer.Ordinal))
                {
                    throw new NarrativeAuthoringDraftException(
                        $"Dialogue choice '{choice.ChoiceNodeId}' is not a member of menu conversation '{conversation.ConversationId}'.");
                }
                foreach (var predicateId in choice.AvailabilityPredicateIds)
                {
                    var predicate = flow.AvailabilityPredicates.FirstOrDefault(
                        value => value.PredicateId == predicateId);
                    if (predicate?.ConversationId != menu.ConversationId)
                    {
                        throw new NarrativeAuthoringDraftException(
                            $"Dialogue choice '{choice.ChoiceNodeId}' references a predicate outside its conversation.");
                    }
                }
                if (choice.ReofferPolicy
                        == DialogueChoiceReofferPolicy.ReofferAfterReset
                    && (choice.ResetTriggerId is null
                        || !flow.ResetTriggers.Any(value =>
                            value.ResetTriggerId == choice.ResetTriggerId)))
                {
                    throw new NarrativeAuthoringDraftException(
                        $"Dialogue choice '{choice.ChoiceNodeId}' requires a valid reset trigger.");
                }
            }
        }

        foreach (var predicate in flow.AvailabilityPredicates)
        {
            RequireOwner(document, predicate.OwningQuestId, "Availability predicate");
            RequireConversation(conversations, predicate.ConversationId, "Availability predicate");
        }
        foreach (var effect in flow.DialogueEffects)
        {
            RequireOwner(document, effect.OwningQuestId, "Dialogue effect");
            RequireConversation(conversations, effect.ConversationId, "Dialogue effect");
        }
        foreach (var action in flow.ActionIntents)
        {
            RequireOwner(document, action.OwningQuestId, "Action intent");
            RequireConversation(conversations, action.ConversationId, "Action intent");
        }
        foreach (var scene in flow.SceneIntents)
        {
            RequireOwner(document, scene.OwningQuestId, "Scene intent");
            if (scene.ConversationId is { } conversationId)
            {
                RequireConversation(conversations, conversationId, "Scene intent");
            }
        }
        foreach (var reset in flow.ResetTriggers)
        {
            RequireOwner(document, reset.OwningQuestId, "Reset trigger");
        }
    }

    private static void RejectDuplicate<T>(
        IEnumerable<T> values,
        Func<T, string> key,
        string subject)
    {
        var duplicate = values.GroupBy(key, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Duplicate {subject} ID '{duplicate.Key}'.");
        }
    }

    private static void RequireConversation(
        IReadOnlyDictionary<ConversationId, AuthoringConversation> conversations,
        ConversationId conversationId,
        string subject)
    {
        if (!conversations.ContainsKey(conversationId))
        {
            throw new NarrativeAuthoringDraftException(
                $"{subject} references missing conversation '{conversationId}'.");
        }
    }

    private static void ValidateAliasFoundation(
        NarrativeAuthoringDocument document)
    {
        var duplicateCast = document.CastMembers
            .GroupBy(value => value.CastMemberId)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateCast is not null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Duplicate cast member ID '{duplicateCast.Key}'.");
        }

        var duplicateRole = document.Roles
            .GroupBy(value => value.RoleId)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateRole is not null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Duplicate narrative role ID '{duplicateRole.Key}'.");
        }

        var duplicateAlias = document.BindingSlots
            .GroupBy(value => value.AliasId)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateAlias is not null)
        {
            throw new NarrativeAuthoringDraftException(
                $"Duplicate Quest Alias ID '{duplicateAlias.Key}'.");
        }

        foreach (var castMember in document.CastMembers)
        {
            RequireOwner(
                document,
                castMember.OwningQuestId,
                $"Cast member '{castMember.CastMemberId}'");
            foreach (var roleId in castMember.RoleIds)
            {
                var role = document.Roles.FirstOrDefault(value =>
                    value.RoleId == roleId);
                if (role is null || role.CastMemberId != castMember.CastMemberId)
                {
                    throw new NarrativeAuthoringDraftException(
                        $"Cast member '{castMember.CastMemberId}' references "
                        + $"missing or foreign role '{roleId}'.");
                }
            }
        }

        foreach (var role in document.Roles)
        {
            RequireOwner(
                document,
                role.OwningQuestId,
                $"Narrative role '{role.RoleId}'");
            var castMember = document.CastMembers.FirstOrDefault(value =>
                value.CastMemberId == role.CastMemberId);
            if (castMember is null
                || !castMember.RoleIds.Contains(role.RoleId))
            {
                throw new NarrativeAuthoringDraftException(
                    $"Narrative role '{role.RoleId}' references a missing "
                    + "cast member or is absent from that cast member's roles.");
            }
        }

        foreach (var alias in document.BindingSlots)
        {
            RequireOwner(
                document,
                alias.OwningQuestId,
                $"Quest Alias '{alias.AliasId}'");
            if (alias.Ownership == NarrativeBindingOwnership.SourceBacked
                && alias.SourceAlias is null)
            {
                throw new NarrativeAuthoringDraftException(
                    $"Source-backed Quest Alias '{alias.AliasName}' must "
                    + "retain its source alias reference.");
            }

            if (alias.Ownership == NarrativeBindingOwnership.DraftOwned
                && alias.SourceAlias is not null)
            {
                throw new NarrativeAuthoringDraftException(
                    $"Draft Quest Alias '{alias.AliasName}' cannot claim a "
                    + "source alias reference.");
            }

            if (alias.LinkedCastMemberId is { } castId
                && !document.CastMembers.Any(value =>
                    value.CastMemberId == castId))
            {
                throw new NarrativeAuthoringDraftException(
                    $"Quest Alias '{alias.AliasName}' references missing "
                    + $"cast member '{castId}'.");
            }

            if (alias.PrimaryRoleId is { } roleId)
            {
                var role = document.Roles.FirstOrDefault(value =>
                    value.RoleId == roleId);
                if (role is null
                    || (alias.LinkedCastMemberId is { } linkedCastId
                        && role.CastMemberId != linkedCastId))
                {
                    throw new NarrativeAuthoringDraftException(
                        $"Quest Alias '{alias.AliasName}' references missing "
                        + $"or incompatible role '{roleId}'.");
                }
            }

            ValidateBindingIntent(alias);
        }
    }

    private static void ValidateQuestIntent(NarrativeAuthoringDocument document)
    {
        var beats = Unique(document.StoryBeats, value => value.StoryBeatId, "story beat");
        var objectives = Unique(document.ObjectiveIntents, value => value.ObjectiveId, "objective intent");
        var journals = Unique(document.JournalIntents, value => value.JournalIntentId, "journal intent");
        var requirements = Unique(document.NarrativeRequirements, value => value.RequirementId, "narrative requirement");
        var bindings = Unique(document.BindingRequirements, value => value.BindingRequirementId, "binding requirement");
        var outcomes = Unique(document.OutcomePlaceholders, value => value.OutcomeId, "outcome placeholder");

        foreach (var value in document.StoryBeats) RequireOwner(document, value.OwningQuestId, $"Story beat '{value.StoryBeatId}'");
        foreach (var value in document.ObjectiveIntents) RequireOwner(document, value.OwningQuestId, $"Objective '{value.ObjectiveId}'");
        foreach (var value in document.JournalIntents) RequireOwner(document, value.OwningQuestId, $"Journal intent '{value.JournalIntentId}'");
        foreach (var value in document.NarrativeRequirements) RequireOwner(document, value.OwningQuestId, $"Requirement '{value.RequirementId}'");
        foreach (var value in document.BindingRequirements) RequireOwner(document, value.OwningQuestId, $"Binding requirement '{value.BindingRequirementId}'");
        foreach (var value in document.OutcomePlaceholders) RequireOwner(document, value.OwningQuestId, $"Outcome '{value.OutcomeId}'");

        foreach (var beat in document.StoryBeats)
        {
            RequireAll(beat.RequiredBindingIds, bindings, $"Story beat '{beat.Title}' binding requirement");
            RequireAll(beat.ObjectiveIds, objectives, $"Story beat '{beat.Title}' objective");
            RequireAll(beat.JournalIntentIds, journals, $"Story beat '{beat.Title}' journal intent");
            RequireAll(beat.EntryRequirementIds, requirements, $"Story beat '{beat.Title}' entry requirement");
            RequireAll(beat.CompletionRequirementIds, requirements, $"Story beat '{beat.Title}' completion requirement");
            RequireAll(beat.OutcomeIds, outcomes, $"Story beat '{beat.Title}' outcome");
        }
        foreach (var objective in document.ObjectiveIntents)
        {
            RequireAll(objective.StoryBeatIds, beats, $"Objective '{objective.Title}' story beat");
            RequireAll(objective.RequiredBindingIds, bindings, $"Objective '{objective.Title}' binding requirement");
            RequireAll(objective.CompletionRequirementIds, requirements, $"Objective '{objective.Title}' completion requirement");
        }
        foreach (var journal in document.JournalIntents)
        {
            RequireAll(journal.StoryBeatIds, beats, "Journal story beat");
            RequireAll(journal.ObjectiveIds, objectives, "Journal objective");
            RequireAll(journal.OutcomeIds, outcomes, "Journal outcome");
        }
        foreach (var outcome in document.OutcomePlaceholders)
        {
            RequireAll(outcome.StoryBeatIds, beats, $"Outcome '{outcome.Title}' story beat");
        }
        foreach (var binding in document.BindingRequirements)
        {
            if (binding.CastMemberId is { } castId && !document.CastMembers.Any(value => value.CastMemberId == castId)
                || binding.RoleId is { } roleId && !document.Roles.Any(value => value.RoleId == roleId)
                || binding.AliasId is { } aliasId && !document.BindingSlots.Any(value => value.AliasId == aliasId))
            {
                throw new NarrativeAuthoringDraftException($"Binding requirement '{binding.Purpose}' has a dangling authoring reference.");
            }
        }

        var relationshipKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var relationship in document.StoryBeatRelationships)
        {
            RequireAll([relationship.SourceId, relationship.TargetId], beats, "Story beat relationship");
            var left = relationship.SourceId.Value;
            var right = relationship.TargetId.Value;
            if (relationship.Kind == StoryBeatRelationshipKind.AlternativeTo
                && StringComparer.Ordinal.Compare(left, right) > 0) (left, right) = (right, left);
            if (!relationshipKeys.Add($"{relationship.Kind}:{left}:{right}"))
            {
                throw new NarrativeAuthoringDraftException("Duplicate story-beat relationship.");
            }
        }
        EnsureAcyclic(document.StoryBeatRelationships.Where(value => value.Kind != StoryBeatRelationshipKind.AlternativeTo));
    }

    private static HashSet<TId> Unique<T, TId>(IEnumerable<T> values, Func<T, TId> id, string subject)
        where TId : notnull
    {
        var result = new HashSet<TId>();
        foreach (var value in values)
        {
            if (!result.Add(id(value))) throw new NarrativeAuthoringDraftException($"Duplicate {subject} ID '{id(value)}'.");
        }
        return result;
    }

    private static void RequireAll<TId>(IEnumerable<TId> values, IReadOnlySet<TId> known, string subject)
        where TId : notnull
    {
        foreach (var value in values)
        {
            if (!known.Contains(value)) throw new NarrativeAuthoringDraftException($"{subject} references missing identity '{value}'.");
        }
    }

    private static void EnsureAcyclic(IEnumerable<StoryBeatRelationship> relationships)
    {
        var outgoing = relationships.GroupBy(value => value.SourceId)
            .ToDictionary(group => group.Key, group => group.Select(value => value.TargetId).ToArray());
        var visiting = new HashSet<StoryBeatId>();
        var visited = new HashSet<StoryBeatId>();
        bool Visit(StoryBeatId id)
        {
            if (visiting.Contains(id)) return false;
            if (!visited.Add(id)) return true;
            visiting.Add(id);
            if (outgoing.TryGetValue(id, out var targets) && targets.Any(target => !Visit(target))) return false;
            visiting.Remove(id);
            return true;
        }
        if (outgoing.Keys.Any(id => !Visit(id))) throw new NarrativeAuthoringDraftException("Story-beat progression contains a cycle.");
    }

    private static void ValidateBindingIntent(NarrativeBindingSlot alias)
    {
        var compatible = alias.BindingIntent switch
        {
            NarrativeBindingIntent.ExistingActorIdentity =>
                alias.BoundIdentity?.Kind
                    == NarrativeIdentityKind.ActorIdentity,
            NarrativeBindingIntent.ExistingPlacedReference =>
                alias.BoundIdentity?.Kind
                    == NarrativeIdentityKind.PlacedReference,
            NarrativeBindingIntent.Player =>
                alias.BoundIdentity?.Kind == NarrativeIdentityKind.Player,
            NarrativeBindingIntent.RuntimeAssigned =>
                alias.BoundIdentity is null,
            NarrativeBindingIntent.Unspecified => true,
            _ => false,
        };
        if (!compatible)
        {
            throw new NarrativeAuthoringDraftException(
                $"Quest Alias '{alias.AliasName}' has an incompatible "
                + $"binding intent '{alias.BindingIntent}'.");
        }
    }

    private static void RequireOwner(
        NarrativeAuthoringDocument document,
        AuthoringQuestId owner,
        string subject)
    {
        if (owner != document.AuthoringQuestId)
        {
            throw new NarrativeAuthoringDraftException(
                $"{subject} belongs to a different authoring quest.");
        }
    }

    public void ValidateOutputPath(
        string draftPath,
        string? sourcePluginPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(draftPath);
        var fullDraftPath = Path.GetFullPath(draftPath);
        if (!string.IsNullOrWhiteSpace(sourcePluginPath)
            && string.Equals(
                fullDraftPath,
                Path.GetFullPath(sourcePluginPath),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new NarrativeAuthoringDraftException(
                "A Workbench draft cannot overwrite the source plugin.");
        }

        if (!string.Equals(
            Path.GetExtension(fullDraftPath),
            ".nwdraft",
            StringComparison.OrdinalIgnoreCase))
        {
            throw new NarrativeAuthoringDraftException(
                "Workbench drafts must use the .nwdraft extension.");
        }
    }

    private static void ValidatePin(
        NarrativeAuthoringNode node,
        string pinId,
        AuthoringPinDirection expectedDirection,
        string connectionId)
    {
        var pin = node.Pins.FirstOrDefault(candidate =>
            candidate.PinId == pinId);
        if (pin is null || pin.Direction != expectedDirection)
        {
            throw new NarrativeAuthoringDraftException(
                $"Connection '{connectionId}' references invalid "
                + $"{expectedDirection.ToString().ToLowerInvariant()} pin "
                + $"'{pinId}' on node '{node.AuthoringNodeId}'.");
        }
    }

    private static void RequireText(string value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new NarrativeAuthoringDraftException(
                $"The {fieldName} is required.");
        }
    }
}
