using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Authoring;

public sealed class NarrativeAuthoringDocument
{
    private readonly List<NarrativeAuthoringNode> _nodes;
    private readonly Dictionary<string, NarrativeAuthoringNode> _nodesById;
    private readonly List<NarrativeAuthoringConnection> _connections;
    private readonly List<AuthoringValidationIssue> _validationIssues;
    private readonly List<ConditionGroup> _conditionGroups;
    private readonly List<AuthoringScriptEdit> _scriptEdits;
    private readonly List<NarrativeCastMember> _castMembers;
    private readonly List<NarrativeRole> _roles;
    private readonly List<NarrativeBindingSlot> _bindingSlots;
    private readonly List<StoryBeat> _storyBeats;
    private readonly List<StoryBeatRelationship> _storyBeatRelationships;
    private readonly List<ObjectiveIntent> _objectiveIntents;
    private readonly List<JournalIntent> _journalIntents;
    private readonly List<NarrativeRequirement> _narrativeRequirements;
    private readonly List<NarrativeBindingRequirement> _bindingRequirements;
    private readonly List<OutcomePlaceholder> _outcomePlaceholders;

    public NarrativeAuthoringDocument(
        string documentId,
        string sourceAdapterId,
        string sourcePluginFilename,
        string? sourcePluginPath,
        AuthoringSourceFingerprint? sourcePluginFingerprint,
        string? sourceQuestIdentity,
        DateTimeOffset createdUtc,
        DateTimeOffset modifiedUtc,
        IEnumerable<NarrativeAuthoringNode> nodes,
        IEnumerable<NarrativeAuthoringConnection> connections,
        IEnumerable<AuthoringValidationIssue>? validationIssues = null,
        bool isDirty = false,
        int formatVersion = NarrativeAuthoringFormatVersion.Current,
        string? workbenchVersion = null,
        AuthoringWorkspaceState? workspaceState = null,
        string? pluginBenchProjectId = null,
        string? pluginBenchManifestPath = null,
        string? pluginBenchBaselineRelativePath = null,
        IEnumerable<ConditionGroup>? conditionGroups = null,
        IEnumerable<AuthoringScriptEdit>? scriptEdits = null,
        AuthoringQuestId? authoringQuestId = null,
        AuthoringQuestOrigin origin = AuthoringQuestOrigin.SourceBacked,
        IEnumerable<NarrativeCastMember>? castMembers = null,
        IEnumerable<NarrativeRole>? roles = null,
        IEnumerable<NarrativeBindingSlot>? bindingSlots = null,
        AuthoringImportAudit? importAudit = null,
        string? authoringKey = null,
        string? displayTitle = null,
        QuestIntentMetadata? questIntent = null,
        IEnumerable<StoryBeat>? storyBeats = null,
        IEnumerable<StoryBeatRelationship>? storyBeatRelationships = null,
        IEnumerable<ObjectiveIntent>? objectiveIntents = null,
        IEnumerable<JournalIntent>? journalIntents = null,
        IEnumerable<NarrativeRequirement>? narrativeRequirements = null,
        IEnumerable<NarrativeBindingRequirement>? bindingRequirements = null,
        IEnumerable<OutcomePlaceholder>? outcomePlaceholders = null,
        NarrativeFlowState? narrativeFlow = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceAdapterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePluginFilename);
        if (origin == AuthoringQuestOrigin.SourceBacked)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sourceQuestIdentity);
        }
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(connections);

        DocumentId = documentId;
        SourceAdapterId = sourceAdapterId;
        SourcePluginFilename = sourcePluginFilename;
        SourcePluginPath = string.IsNullOrWhiteSpace(sourcePluginPath)
            ? null
            : Path.GetFullPath(sourcePluginPath);
        SourcePluginFingerprint = sourcePluginFingerprint;
        SourceQuestIdentity = string.IsNullOrWhiteSpace(sourceQuestIdentity)
            ? null
            : sourceQuestIdentity.Trim();
        Origin = origin;
        AuthoringKey = Normalize(authoringKey);
        DisplayTitle = Normalize(displayTitle);
        AuthoringQuestId = authoringQuestId
            ?? (SourceQuestIdentity is not null
                ? AuthoringQuestId.FromSource(
                    sourceAdapterId,
                    sourcePluginFilename,
                    SourceQuestIdentity)
                : throw new ArgumentNullException(
                    nameof(authoringQuestId),
                    "New quest documents require an authoring quest ID."));
        CreatedUtc = createdUtc.ToUniversalTime();
        ModifiedUtc = modifiedUtc.ToUniversalTime();
        FormatVersion = formatVersion;
        WorkbenchVersion = string.IsNullOrWhiteSpace(workbenchVersion)
            ? null
            : workbenchVersion;
        State = AuthoringDocumentState.Draft;
        _nodes = nodes
            .OrderBy(node => node.AuthoringNodeId, StringComparer.Ordinal)
            .ToList();
        _nodesById = _nodes.ToDictionary(
            node => node.AuthoringNodeId,
            StringComparer.Ordinal);
        _connections = connections
            .OrderBy(
                connection => connection.AuthoringConnectionId,
                StringComparer.Ordinal)
            .ToList();
        _validationIssues = (validationIssues ?? []).ToList();
        _conditionGroups = (conditionGroups ?? [])
            .OrderBy(group => group.TargetNodeId, StringComparer.Ordinal)
            .ToList();
        _scriptEdits = (scriptEdits ?? [])
            .OrderBy(edit => edit.ScriptIdentity, StringComparer.Ordinal)
            .ToList();
        _castMembers = (castMembers ?? [])
            .OrderBy(value => value.CastMemberId.Value, StringComparer.Ordinal)
            .ToList();
        _roles = (roles ?? [])
            .OrderBy(value => value.RoleId.Value, StringComparer.Ordinal)
            .ToList();
        _bindingSlots = (bindingSlots ?? [])
            .OrderBy(value => value.AliasId.Value, StringComparer.Ordinal)
            .ToList();
        QuestIntent = questIntent ?? QuestIntentMetadata.Empty;
        _storyBeats = (storyBeats ?? []).OrderBy(value => value.PresentationOrder)
            .ThenBy(value => value.StoryBeatId.Value, StringComparer.Ordinal).ToList();
        _storyBeatRelationships = (storyBeatRelationships ?? [])
            .OrderBy(value => value.SourceId.Value, StringComparer.Ordinal)
            .ThenBy(value => value.Kind)
            .ThenBy(value => value.TargetId.Value, StringComparer.Ordinal).ToList();
        _objectiveIntents = OrderById(objectiveIntents, value => value.ObjectiveId.Value);
        _journalIntents = OrderById(journalIntents, value => value.JournalIntentId.Value);
        _narrativeRequirements = OrderById(narrativeRequirements, value => value.RequirementId.Value);
        _bindingRequirements = OrderById(bindingRequirements, value => value.BindingRequirementId.Value);
        _outcomePlaceholders = OrderById(outcomePlaceholders, value => value.OutcomeId.Value);
        NarrativeFlow = narrativeFlow ?? NarrativeFlowState.Empty;
        IsDirty = isDirty;
        WorkspaceState = workspaceState ?? new AuthoringWorkspaceState(
            null,
            new AuthoringPoint(0, 0),
            1,
            false,
            GraphInteractionMode.View);
        PluginBenchProjectId = Normalize(pluginBenchProjectId);
        PluginBenchManifestPath = NormalizeFullPath(pluginBenchManifestPath);
        PluginBenchBaselineRelativePath =
            Normalize(pluginBenchBaselineRelativePath);
        ImportAudit = importAudit ?? new AuthoringImportAudit(0, 0, 0, 0);
    }

    public string DocumentId { get; }

    public int FormatVersion { get; }

    public string? WorkbenchVersion { get; }

    public string SourceAdapterId { get; }

    public string SourcePluginFilename { get; }

    public string? SourcePluginPath { get; }

    public AuthoringSourceFingerprint? SourcePluginFingerprint { get; }

    public AuthoringQuestId AuthoringQuestId { get; }

    public AuthoringQuestOrigin Origin { get; }

    public string? AuthoringKey { get; private set; }

    public string? DisplayTitle { get; private set; }

    public string? SourceQuestIdentity { get; }

    public AuthoringDocumentState State { get; }

    public DateTimeOffset CreatedUtc { get; }

    public DateTimeOffset ModifiedUtc { get; private set; }

    public IReadOnlyList<NarrativeAuthoringNode> Nodes => _nodes;

    public IReadOnlyList<NarrativeAuthoringConnection> Connections =>
        _connections;

    public IReadOnlyList<AuthoringValidationIssue> ValidationIssues =>
        _validationIssues;

    public IReadOnlyList<ConditionGroup> ConditionGroups => _conditionGroups;

    public IReadOnlyList<AuthoringScriptEdit> ScriptEdits => _scriptEdits;

    public IReadOnlyList<NarrativeCastMember> CastMembers => _castMembers;

    public IReadOnlyList<NarrativeRole> Roles => _roles;

    public IReadOnlyList<NarrativeBindingSlot> BindingSlots => _bindingSlots;

    public QuestIntentMetadata QuestIntent { get; private set; }
    public IReadOnlyList<StoryBeat> StoryBeats => _storyBeats;
    public IReadOnlyList<StoryBeatRelationship> StoryBeatRelationships => _storyBeatRelationships;
    public IReadOnlyList<ObjectiveIntent> ObjectiveIntents => _objectiveIntents;
    public IReadOnlyList<JournalIntent> JournalIntents => _journalIntents;
    public IReadOnlyList<NarrativeRequirement> NarrativeRequirements => _narrativeRequirements;
    public IReadOnlyList<NarrativeBindingRequirement> BindingRequirements => _bindingRequirements;
    public IReadOnlyList<OutcomePlaceholder> OutcomePlaceholders => _outcomePlaceholders;
    public NarrativeFlowState NarrativeFlow { get; private set; }

    public bool IsDirty { get; private set; }

    public AuthoringWorkspaceState WorkspaceState { get; private set; }

    public string? PluginBenchProjectId { get; }

    public string? PluginBenchManifestPath { get; }

    public string? PluginBenchBaselineRelativePath { get; }

    public AuthoringImportAudit ImportAudit { get; }

    public AuthoringQuest Quest => new(
        AuthoringQuestId,
        Origin,
        PluginBenchProjectId,
        AuthoringKey,
        DisplayTitle,
        _castMembers,
        _roles,
        _bindingSlots,
        QuestIntent,
        _storyBeats,
        _storyBeatRelationships,
        _objectiveIntents,
        _journalIntents,
        _narrativeRequirements,
        _bindingRequirements,
        _outcomePlaceholders,
        NarrativeFlow,
        State,
        _validationIssues);

    public bool SetNarrativeFlow(
        NarrativeFlowState narrativeFlow,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(narrativeFlow);
        if (NarrativeFlow == narrativeFlow)
        {
            return false;
        }

        NarrativeFlow = narrativeFlow;
        MarkDirty(modifiedUtc);
        return true;
    }

    public void RenameQuest(
        string authoringKey,
        string? displayTitle,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authoringKey);
        var normalizedKey = authoringKey.Trim();
        var normalizedTitle = Normalize(displayTitle);
        if (string.Equals(AuthoringKey, normalizedKey, StringComparison.Ordinal)
            && string.Equals(DisplayTitle, normalizedTitle, StringComparison.Ordinal))
        {
            return;
        }

        AuthoringKey = normalizedKey;
        DisplayTitle = normalizedTitle;
        MarkDirty(modifiedUtc);
    }

    public bool SetQuestIntent(QuestIntentMetadata intent, DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(intent);
        if (QuestIntent == intent) return false;
        QuestIntent = intent;
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool AddStoryBeat(StoryBeat value, DateTimeOffset? modifiedUtc = null) =>
        AddOwned(_storyBeats, value, value.StoryBeatId, item => item.StoryBeatId,
            item => item.OwningQuestId, modifiedUtc, SortStoryBeats);

    public bool ReplaceStoryBeat(StoryBeat value, DateTimeOffset? modifiedUtc = null) =>
        ReplaceOwned(_storyBeats, value, value.StoryBeatId, item => item.StoryBeatId,
            item => item.OwningQuestId, modifiedUtc, SortStoryBeats);

    public bool RemoveStoryBeat(StoryBeatId id, DateTimeOffset? modifiedUtc = null)
    {
        var existing = _storyBeats.FirstOrDefault(value => value.StoryBeatId == id);
        if (existing is null) return false;
        if (_storyBeatRelationships.Any(value => value.SourceId == id || value.TargetId == id)
            || _objectiveIntents.Any(value => value.StoryBeatIds.Contains(id))
            || _journalIntents.Any(value => value.StoryBeatIds.Contains(id))
            || _outcomePlaceholders.Any(value => value.StoryBeatIds.Contains(id)))
        {
            throw new InvalidOperationException("Remove references to the story beat before deleting it.");
        }
        _storyBeats.Remove(existing);
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool AddStoryBeatRelationship(StoryBeatRelationship relationship, DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        RequireStoryBeat(relationship.SourceId);
        RequireStoryBeat(relationship.TargetId);
        if (HasEquivalentRelationship(relationship)) return false;
        if (relationship.Kind != StoryBeatRelationshipKind.AlternativeTo
            && WouldCreateProgressionCycle(relationship))
        {
            throw new InvalidOperationException("The story-beat relationship would create a progression cycle.");
        }
        _storyBeatRelationships.Add(relationship);
        SortStoryBeatRelationships();
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool RemoveStoryBeatRelationship(StoryBeatRelationship relationship, DateTimeOffset? modifiedUtc = null)
    {
        var existing = _storyBeatRelationships.FirstOrDefault(value =>
            value == relationship || (relationship.Kind == StoryBeatRelationshipKind.AlternativeTo
                && value.Kind == relationship.Kind && value.SourceId == relationship.TargetId
                && value.TargetId == relationship.SourceId));
        if (existing is null) return false;
        _storyBeatRelationships.Remove(existing);
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool AddObjectiveIntent(ObjectiveIntent value, DateTimeOffset? modifiedUtc = null) =>
        AddOwned(_objectiveIntents, value, value.ObjectiveId, item => item.ObjectiveId,
            item => item.OwningQuestId, modifiedUtc);
    public bool ReplaceObjectiveIntent(ObjectiveIntent value, DateTimeOffset? modifiedUtc = null) =>
        ReplaceOwned(_objectiveIntents, value, value.ObjectiveId, item => item.ObjectiveId,
            item => item.OwningQuestId, modifiedUtc);
    public bool AddJournalIntent(JournalIntent value, DateTimeOffset? modifiedUtc = null) =>
        AddOwned(_journalIntents, value, value.JournalIntentId, item => item.JournalIntentId,
            item => item.OwningQuestId, modifiedUtc);
    public bool ReplaceJournalIntent(JournalIntent value, DateTimeOffset? modifiedUtc = null) =>
        ReplaceOwned(_journalIntents, value, value.JournalIntentId, item => item.JournalIntentId,
            item => item.OwningQuestId, modifiedUtc);
    public bool AddNarrativeRequirement(NarrativeRequirement value, DateTimeOffset? modifiedUtc = null) =>
        AddOwned(_narrativeRequirements, value, value.RequirementId, item => item.RequirementId,
            item => item.OwningQuestId, modifiedUtc);
    public bool ReplaceNarrativeRequirement(NarrativeRequirement value, DateTimeOffset? modifiedUtc = null) =>
        ReplaceOwned(_narrativeRequirements, value, value.RequirementId, item => item.RequirementId,
            item => item.OwningQuestId, modifiedUtc);
    public bool AddBindingRequirement(NarrativeBindingRequirement value, DateTimeOffset? modifiedUtc = null) =>
        AddOwned(_bindingRequirements, value, value.BindingRequirementId, item => item.BindingRequirementId,
            item => item.OwningQuestId, modifiedUtc);
    public bool ReplaceBindingRequirement(NarrativeBindingRequirement value, DateTimeOffset? modifiedUtc = null) =>
        ReplaceOwned(_bindingRequirements, value, value.BindingRequirementId, item => item.BindingRequirementId,
            item => item.OwningQuestId, modifiedUtc);
    public bool AddOutcomePlaceholder(OutcomePlaceholder value, DateTimeOffset? modifiedUtc = null) =>
        AddOwned(_outcomePlaceholders, value, value.OutcomeId, item => item.OutcomeId,
            item => item.OwningQuestId, modifiedUtc);
    public bool ReplaceOutcomePlaceholder(OutcomePlaceholder value, DateTimeOffset? modifiedUtc = null) =>
        ReplaceOwned(_outcomePlaceholders, value, value.OutcomeId, item => item.OutcomeId,
            item => item.OwningQuestId, modifiedUtc);

    public NarrativeAuthoringNode? FindNode(string authoringNodeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authoringNodeId);
        return _nodesById.GetValueOrDefault(authoringNodeId);
    }

    public AuthoringScriptEdit? FindScriptEdit(string scriptIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptIdentity);
        return _scriptEdits.FirstOrDefault(edit =>
            string.Equals(
                edit.ScriptIdentity,
                scriptIdentity,
                StringComparison.Ordinal));
    }

    public NarrativeBindingSlot? FindBindingSlot(AuthoringAliasId aliasId)
    {
        ArgumentNullException.ThrowIfNull(aliasId);
        return _bindingSlots.FirstOrDefault(value => value.AliasId == aliasId);
    }

    public bool AddBindingSlot(
        NarrativeBindingSlot slot,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (_bindingSlots.Any(value => value.AliasId == slot.AliasId))
        {
            return false;
        }

        _bindingSlots.Add(slot);
        _bindingSlots.Sort((left, right) => StringComparer.Ordinal.Compare(
            left.AliasId.Value,
            right.AliasId.Value));
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool ReplaceBindingSlot(
        NarrativeBindingSlot slot,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var existing = FindBindingSlot(slot.AliasId);
        if (existing is null || existing == slot)
        {
            return false;
        }

        if (existing.Ownership == NarrativeBindingOwnership.SourceBacked)
        {
            throw new InvalidOperationException(
                "Imported source aliases are immutable.");
        }

        _bindingSlots[_bindingSlots.IndexOf(existing)] = slot;
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool RemoveBindingSlot(
        AuthoringAliasId aliasId,
        DateTimeOffset? modifiedUtc = null)
    {
        var existing = FindBindingSlot(aliasId);
        if (existing is null)
        {
            return false;
        }

        if (existing.Ownership == NarrativeBindingOwnership.SourceBacked)
        {
            throw new InvalidOperationException(
                "Imported source aliases are immutable.");
        }

        _bindingSlots.Remove(existing);
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool AddCastMember(
        NarrativeCastMember castMember,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(castMember);
        if (_castMembers.Any(value =>
            value.CastMemberId == castMember.CastMemberId))
        {
            return false;
        }

        _castMembers.Add(castMember);
        _castMembers.Sort((left, right) => StringComparer.Ordinal.Compare(
            left.CastMemberId.Value,
            right.CastMemberId.Value));
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool ReplaceCastMember(
        NarrativeCastMember castMember,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(castMember);
        RequireIntentOwner(castMember.OwningQuestId);
        var index = _castMembers.FindIndex(value => value.CastMemberId == castMember.CastMemberId);
        if (index < 0 || _castMembers[index] == castMember) return false;
        _castMembers[index] = castMember;
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool AddRole(
        NarrativeRole role,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(role);
        if (_roles.Any(value => value.RoleId == role.RoleId))
        {
            return false;
        }

        var castIndex = _castMembers.FindIndex(value =>
            value.CastMemberId == role.CastMemberId);
        if (castIndex < 0)
        {
            throw new InvalidOperationException(
                "A narrative role requires an existing cast member.");
        }

        _roles.Add(role);
        _roles.Sort((left, right) => StringComparer.Ordinal.Compare(
            left.RoleId.Value,
            right.RoleId.Value));
        _castMembers[castIndex] = _castMembers[castIndex].WithRole(role.RoleId);
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool SetNodeSpeakerAlias(
        string nodeId,
        AuthoringAliasReference? reference,
        DateTimeOffset? modifiedUtc = null)
    {
        var node = FindNode(nodeId);
        if (node is null
            || node.Kind is not (AuthoringNodeKind.NpcResponse
                or AuthoringNodeKind.PlayerChoice)
            || !node.SetSpeakerAlias(reference))
        {
            return false;
        }

        MarkDirty(modifiedUtc);
        return true;
    }

    public bool SetScriptEdit(
        AuthoringScriptEdit edit,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var existing = FindScriptEdit(edit.ScriptIdentity);
        if (existing == edit)
        {
            return false;
        }

        if (existing is not null)
        {
            _scriptEdits.Remove(existing);
        }
        _scriptEdits.Add(edit);
        _scriptEdits.Sort((left, right) => StringComparer.Ordinal.Compare(
            left.ScriptIdentity,
            right.ScriptIdentity));
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool RemoveScriptEdit(
        string scriptIdentity,
        DateTimeOffset? modifiedUtc = null)
    {
        var existing = FindScriptEdit(scriptIdentity);
        if (existing is null)
        {
            return false;
        }

        _scriptEdits.Remove(existing);
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool MoveNode(
        string authoringNodeId,
        AuthoringPoint position,
        DateTimeOffset? modifiedUtc = null)
    {
        var node = FindNode(authoringNodeId)
            ?? throw new KeyNotFoundException(
                $"Authoring node '{authoringNodeId}' does not exist.");
        if (!node.MoveTo(position))
        {
            return false;
        }

        IsDirty = true;
        ModifiedUtc = (modifiedUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        return true;
    }

    public NarrativeAuthoringNode CreateNode(
        AuthoringNodeKind kind,
        AuthoringPoint position,
        IAuthoringPinRegistry? pinRegistry = null,
        string? authoringNodeId = null,
        DateTimeOffset? modifiedUtc = null)
    {
        if (kind is AuthoringNodeKind.QuestStageReference
            or AuthoringNodeKind.SceneTransition
            or AuthoringNodeKind.ScriptOrFragment
            or AuthoringNodeKind.Unresolved)
        {
            throw new InvalidOperationException(
                $"Creating {kind} nodes is not supported in the current "
                + "authoring milestone.");
        }

        pinRegistry ??= AuthoringPinRegistry.Default;
        var entryRoles = kind == AuthoringNodeKind.DialogueEntry
            ? DialogueEntryRole.BranchRoot
            : DialogueEntryRole.Unknown;
        var node = new NarrativeAuthoringNode(
            authoringNodeId ?? $"draft-node:{Guid.NewGuid():N}",
            null,
            kind,
            DefaultTitle(kind),
            position,
            false,
            AuthoringChangeState.New,
            [],
            pinRegistry.GetPins(
                kind,
                false,
                false,
                entryRoles: entryRoles),
            dialogueText: kind is AuthoringNodeKind.NpcResponse
                or AuthoringNodeKind.PlayerChoice
                    ? string.Empty
                    : null,
            condition: kind == AuthoringNodeKind.Condition
                ? new AuthoringCondition(
                    AuthoringConditionPreset.ActorIdentity)
                : null,
            isEditableInDraft: true,
            entryRoles: entryRoles);
        AddNode(node, modifiedUtc);
        return node;
    }

    public void AddNode(
        NarrativeAuthoringNode node,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (_nodesById.ContainsKey(node.AuthoringNodeId))
        {
            throw new InvalidOperationException(
                $"Authoring node '{node.AuthoringNodeId}' already exists.");
        }

        _nodes.Add(node);
        _nodes.Sort((left, right) => StringComparer.Ordinal.Compare(
            left.AuthoringNodeId,
            right.AuthoringNodeId));
        _nodesById.Add(node.AuthoringNodeId, node);
        MarkDirty(modifiedUtc);
    }

    public bool DeleteDraftNode(
        string authoringNodeId,
        DateTimeOffset? modifiedUtc = null)
    {
        var node = FindNode(authoringNodeId)
            ?? throw new KeyNotFoundException(
                $"Authoring node '{authoringNodeId}' does not exist.");
        if (node.IsSourceBacked)
        {
            throw new InvalidOperationException(
                "Deleting imported source nodes is not supported in this milestone.");
        }

        _connections.RemoveAll(connection =>
            !connection.IsSourceBacked
            && (connection.SourceNodeId == authoringNodeId
                || connection.TargetNodeId == authoringNodeId));
        _conditionGroups.RemoveAll(group =>
            group.TargetNodeId == authoringNodeId);
        for (var index = _conditionGroups.Count - 1; index >= 0; index--)
        {
            var group = _conditionGroups[index];
            if (!group.OrderedConditionNodeIds.Contains(
                authoringNodeId,
                StringComparer.Ordinal))
            {
                continue;
            }
            var remaining = group.OrderedConditionNodeIds
                .Where(nodeId => nodeId != authoringNodeId)
                .ToArray();
            if (remaining.Length == 0)
            {
                _conditionGroups.RemoveAt(index);
            }
            else
            {
                _conditionGroups[index] = new ConditionGroup(
                    group.TargetNodeId,
                    group.Operator,
                    remaining);
            }
        }
        _nodes.Remove(node);
        _nodesById.Remove(authoringNodeId);
        MarkDirty(modifiedUtc);
        return true;
    }

    public void AddConnection(
        NarrativeAuthoringConnection connection,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (_connections.Any(candidate =>
            candidate.AuthoringConnectionId
                == connection.AuthoringConnectionId))
        {
            throw new InvalidOperationException(
                $"Authoring connection "
                + $"'{connection.AuthoringConnectionId}' already exists.");
        }

        _connections.Add(connection);
        _connections.Sort((left, right) => StringComparer.Ordinal.Compare(
            left.AuthoringConnectionId,
            right.AuthoringConnectionId));
        if (connection.Kind == ConditionConnectionKind.Gate)
        {
            AddConditionToGroup(
                connection.TargetNodeId,
                connection.SourceNodeId);
        }
        MarkDirty(modifiedUtc);
    }

    public bool DeleteDraftConnection(
        string authoringConnectionId,
        DateTimeOffset? modifiedUtc = null)
    {
        var connection = _connections.FirstOrDefault(candidate =>
            candidate.AuthoringConnectionId == authoringConnectionId)
            ?? throw new KeyNotFoundException(
                $"Authoring connection '{authoringConnectionId}' "
                + "does not exist.");
        if (connection.IsSourceBacked)
        {
            throw new InvalidOperationException(
                "Deleting imported source connections is not supported in this milestone.");
        }

        _connections.Remove(connection);
        if (connection.Kind == ConditionConnectionKind.Gate)
        {
            RemoveConditionFromGroup(
                connection.TargetNodeId,
                connection.SourceNodeId);
        }
        MarkDirty(modifiedUtc);
        return true;
    }

    public bool ModifySourceBackedNode(
        string authoringNodeId,
        DateTimeOffset? modifiedUtc = null)
    {
        var node = GetNode(authoringNodeId);
        if (node.Kind is not (AuthoringNodeKind.NpcResponse
            or AuthoringNodeKind.PlayerChoice
            or AuthoringNodeKind.Condition))
        {
            throw new InvalidOperationException(
                "Only imported dialogue nodes and fully recognized "
                + "conditions can be modified in a draft.");
        }
        if (node.Kind == AuthoringNodeKind.Condition
            && node.Condition?.Instance.SupportLevel
                != ConditionSupportLevel.FullyRecognized)
        {
            throw new InvalidOperationException(
                "This imported condition is not fully recognized and remains "
                + "read-only.");
        }

        var changed = node.BeginDraftModification();
        if (changed)
        {
            MarkDirty(modifiedUtc);
        }

        return changed;
    }

    public bool RevertSourceBackedNode(
        string authoringNodeId,
        IAuthoringPinRegistry? pinRegistry = null,
        DateTimeOffset? modifiedUtc = null)
    {
        var node = GetNode(authoringNodeId);
        pinRegistry ??= AuthoringPinRegistry.Default;
        var changed = node.RevertDraftModification(
            pinRegistry.GetPins(
                node.Kind,
                _connections.Any(connection =>
                    connection.TargetNodeId == authoringNodeId),
                _connections.Any(connection =>
                    connection.SourceNodeId == authoringNodeId)));
        if (changed)
        {
            MarkDirty(modifiedUtc);
        }

        return changed;
    }

    public bool UpdateNode(
        string authoringNodeId,
        string? dialogueText,
        string? authorNote,
        string? titleOverride,
        AuthoringTerminalKind terminalKind,
        AuthoringCondition? condition,
        IAuthoringPinRegistry? pinRegistry = null,
        DateTimeOffset? modifiedUtc = null)
    {
        var node = GetNode(authoringNodeId);
        if (!node.IsEditableInDraft)
        {
            throw new InvalidOperationException(
                "Use Modify in Draft before editing an imported node.");
        }

        pinRegistry ??= AuthoringPinRegistry.Default;
        var pins = node.Kind == AuthoringNodeKind.Condition
            ? pinRegistry.GetPins(
                node.Kind,
                _connections.Any(connection =>
                    connection.TargetNodeId == authoringNodeId),
                _connections.Any(connection =>
                    connection.SourceNodeId == authoringNodeId),
                condition?.HasFailBranch == true)
            : null;
        var changed = node.SetEditableFields(
            dialogueText,
            authorNote,
            titleOverride,
            terminalKind,
            condition,
            pins);
        if (changed)
        {
            MarkDirty(modifiedUtc);
        }

        return changed;
    }

    public bool MarkNodeRelatedAuthoringChanged(
        string authoringNodeId,
        DateTimeOffset? modifiedUtc = null)
    {
        var changed = GetNode(authoringNodeId).MarkRelatedAuthoringChanged();
        if (changed)
        {
            MarkDirty(modifiedUtc);
        }

        return changed;
    }

    public void SetValidationIssues(
        IEnumerable<AuthoringValidationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        _validationIssues.Clear();
        _validationIssues.AddRange(issues);
    }

    public void SetWorkspaceState(AuthoringWorkspaceState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        WorkspaceState = state;
    }

    public bool SetConditionGroupOperator(
        string targetNodeId,
        ConditionLogicOperator value,
        DateTimeOffset? modifiedUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetNodeId);
        var existing = _conditionGroups.FirstOrDefault(group =>
            group.TargetNodeId == targetNodeId);
        if (existing is null || existing.Operator == value)
        {
            return false;
        }

        var index = _conditionGroups.IndexOf(existing);
        _conditionGroups[index] = new ConditionGroup(
            targetNodeId,
            value,
            existing.OrderedConditionNodeIds);
        MarkDirty(modifiedUtc);
        return true;
    }

    public void MarkSaved(DateTimeOffset? modifiedUtc = null)
    {
        IsDirty = false;
        ModifiedUtc = (modifiedUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
    }

    internal void SetDirty(bool isDirty)
    {
        IsDirty = isDirty;
    }

    public NarrativeAuthoringDocument Clone() =>
        CloneWithConnections(_connections);

    internal NarrativeAuthoringDocument CloneExcludingConnection(
        string authoringConnectionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authoringConnectionId);
        return CloneWithConnections(_connections.Where(connection =>
            connection.AuthoringConnectionId != authoringConnectionId));
    }

    private NarrativeAuthoringDocument CloneWithConnections(
        IEnumerable<NarrativeAuthoringConnection> connections) =>
        new(
            DocumentId,
            SourceAdapterId,
            SourcePluginFilename,
            SourcePluginPath,
            SourcePluginFingerprint,
            SourceQuestIdentity,
            CreatedUtc,
            ModifiedUtc,
            _nodes.Select(node => node.Clone()),
            connections,
            _validationIssues,
            IsDirty,
            FormatVersion,
            WorkbenchVersion,
            WorkspaceState,
            PluginBenchProjectId,
            PluginBenchManifestPath,
            PluginBenchBaselineRelativePath,
            _conditionGroups,
            _scriptEdits,
            AuthoringQuestId,
            Origin,
            _castMembers,
            _roles,
            _bindingSlots,
            ImportAudit,
            AuthoringKey,
            DisplayTitle,
            QuestIntent,
            _storyBeats,
            _storyBeatRelationships,
            _objectiveIntents,
            _journalIntents,
            _narrativeRequirements,
            _bindingRequirements,
            _outcomePlaceholders,
            NarrativeFlow);

    private bool AddOwned<T, TId>(
        List<T> values,
        T value,
        TId id,
        Func<T, TId> idSelector,
        Func<T, AuthoringQuestId> ownerSelector,
        DateTimeOffset? modifiedUtc,
        Action? sorter = null)
        where T : notnull
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireIntentOwner(ownerSelector(value));
        if (values.Any(candidate => EqualityComparer<TId>.Default.Equals(idSelector(candidate), id)))
        {
            return false;
        }
        values.Add(value);
        (sorter ?? (() => values.Sort((left, right) => StringComparer.Ordinal.Compare(
            GetEntityId(left), GetEntityId(right)))))();
        MarkDirty(modifiedUtc);
        return true;
    }

    private bool ReplaceOwned<T, TId>(
        List<T> values,
        T value,
        TId id,
        Func<T, TId> idSelector,
        Func<T, AuthoringQuestId> ownerSelector,
        DateTimeOffset? modifiedUtc,
        Action? sorter = null)
        where T : notnull
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireIntentOwner(ownerSelector(value));
        var index = values.FindIndex(candidate =>
            EqualityComparer<TId>.Default.Equals(idSelector(candidate), id));
        if (index < 0 || EqualityComparer<T>.Default.Equals(values[index], value)) return false;
        values[index] = value;
        sorter?.Invoke();
        MarkDirty(modifiedUtc);
        return true;
    }

    private void RequireIntentOwner(AuthoringQuestId owner)
    {
        if (owner != AuthoringQuestId)
        {
            throw new InvalidOperationException("Quest-intent content belongs to another authoring quest.");
        }
    }

    private void RequireStoryBeat(StoryBeatId id)
    {
        if (!_storyBeats.Any(value => value.StoryBeatId == id))
        {
            throw new KeyNotFoundException($"Story beat '{id}' does not exist.");
        }
    }

    private bool HasEquivalentRelationship(StoryBeatRelationship relationship) =>
        _storyBeatRelationships.Any(value =>
            value == relationship
            || (relationship.Kind == StoryBeatRelationshipKind.AlternativeTo
                && value.Kind == relationship.Kind
                && value.SourceId == relationship.TargetId
                && value.TargetId == relationship.SourceId));

    private bool WouldCreateProgressionCycle(StoryBeatRelationship candidate)
    {
        var outgoing = _storyBeatRelationships
            .Where(value => value.Kind != StoryBeatRelationshipKind.AlternativeTo)
            .Append(candidate)
            .GroupBy(value => value.SourceId)
            .ToDictionary(group => group.Key, group => group.Select(value => value.TargetId).ToArray());
        var pending = new Stack<StoryBeatId>();
        pending.Push(candidate.TargetId);
        var visited = new HashSet<StoryBeatId>();
        while (pending.TryPop(out var current))
        {
            if (current == candidate.SourceId) return true;
            if (!visited.Add(current) || !outgoing.TryGetValue(current, out var targets)) continue;
            foreach (var target in targets) pending.Push(target);
        }
        return false;
    }

    private void SortStoryBeats() => _storyBeats.Sort((left, right) =>
    {
        var order = left.PresentationOrder.CompareTo(right.PresentationOrder);
        return order != 0 ? order : StringComparer.Ordinal.Compare(left.StoryBeatId.Value, right.StoryBeatId.Value);
    });

    private void SortStoryBeatRelationships() => _storyBeatRelationships.Sort((left, right) =>
    {
        var source = StringComparer.Ordinal.Compare(left.SourceId.Value, right.SourceId.Value);
        if (source != 0) return source;
        var kind = left.Kind.CompareTo(right.Kind);
        return kind != 0 ? kind : StringComparer.Ordinal.Compare(left.TargetId.Value, right.TargetId.Value);
    });

    private static List<T> OrderById<T>(IEnumerable<T>? values, Func<T, string> key) =>
        (values ?? []).OrderBy(key, StringComparer.Ordinal).ToList();

    private static string GetEntityId<T>(T value) => value switch
    {
        ObjectiveIntent item => item.ObjectiveId.Value,
        JournalIntent item => item.JournalIntentId.Value,
        NarrativeRequirement item => item.RequirementId.Value,
        NarrativeBindingRequirement item => item.BindingRequirementId.Value,
        OutcomePlaceholder item => item.OutcomeId.Value,
        _ => throw new InvalidOperationException($"Unsupported quest-intent entity '{typeof(T).Name}'."),
    };

    private void AddConditionToGroup(
        string targetNodeId,
        string conditionNodeId)
    {
        var existing = _conditionGroups.FirstOrDefault(group =>
            group.TargetNodeId == targetNodeId);
        if (existing is not null)
        {
            if (existing.OrderedConditionNodeIds.Contains(
                conditionNodeId,
                StringComparer.Ordinal))
            {
                return;
            }
            var index = _conditionGroups.IndexOf(existing);
            _conditionGroups[index] = new ConditionGroup(
                targetNodeId,
                existing.Operator,
                existing.OrderedConditionNodeIds.Append(conditionNodeId));
            return;
        }

        _conditionGroups.Add(new ConditionGroup(
            targetNodeId,
            ConditionLogicOperator.AllOf,
            [conditionNodeId]));
        _conditionGroups.Sort((left, right) =>
            StringComparer.Ordinal.Compare(
                left.TargetNodeId,
                right.TargetNodeId));
    }

    private void RemoveConditionFromGroup(
        string targetNodeId,
        string conditionNodeId)
    {
        var existing = _conditionGroups.FirstOrDefault(group =>
            group.TargetNodeId == targetNodeId);
        if (existing is null)
        {
            return;
        }
        var remaining = existing.OrderedConditionNodeIds
            .Where(nodeId => nodeId != conditionNodeId)
            .ToArray();
        if (remaining.Length == 0)
        {
            _conditionGroups.Remove(existing);
            return;
        }
        var index = _conditionGroups.IndexOf(existing);
        _conditionGroups[index] = new ConditionGroup(
            targetNodeId,
            existing.Operator,
            remaining);
    }

    private NarrativeAuthoringNode GetNode(string authoringNodeId) =>
        FindNode(authoringNodeId)
        ?? throw new KeyNotFoundException(
            $"Authoring node '{authoringNodeId}' does not exist.");

    private void MarkDirty(DateTimeOffset? modifiedUtc)
    {
        IsDirty = true;
        ModifiedUtc = (modifiedUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
    }

    private static string DefaultTitle(AuthoringNodeKind kind) =>
        kind switch
        {
            AuthoringNodeKind.DialogueEntry => "New Dialogue Entry",
            AuthoringNodeKind.DialogueMenu => "New Dialogue Menu",
            AuthoringNodeKind.NpcResponse => "New NPC Response",
            AuthoringNodeKind.PlayerChoice => "New Player Choice",
            AuthoringNodeKind.Condition => "New Condition",
            AuthoringNodeKind.Terminal => "New Terminal",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeFullPath(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : Path.GetFullPath(value);
}
