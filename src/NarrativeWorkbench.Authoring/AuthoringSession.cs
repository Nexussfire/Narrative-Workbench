namespace NarrativeWorkbench.Authoring;

public sealed record ConversationNodeCreationResult(
    ConversationId ConversationId,
    NarrativeAuthoringNode Node);

public interface IAuthoringSession
{
    event EventHandler? StateChanged;

    GraphInteractionMode Mode { get; }

    NarrativeAuthoringDocument Document { get; }

    string? DraftPath { get; }

    bool IsDirty { get; }

    bool CanUndo { get; }

    bool CanRedo { get; }

    void EnterEditMode();

    void EnterViewMode();

    NarrativeAuthoringNode CreateNode(
        AuthoringNodeKind kind,
        AuthoringPoint position);

    bool UpdateNode(
        string nodeId,
        string? dialogueText,
        string? authorNote,
        string? titleOverride,
        AuthoringTerminalKind terminalKind,
        AuthoringCondition? condition);

    bool ModifySourceBackedNode(string nodeId);

    bool RevertSourceBackedNode(string nodeId);

    bool SetScriptEdit(AuthoringScriptEdit edit);

    bool RemoveScriptEdit(string scriptIdentity);

    bool AddBindingSlot(NarrativeBindingSlot slot);

    bool ReplaceBindingSlot(NarrativeBindingSlot slot);

    bool RemoveBindingSlot(AuthoringAliasId aliasId);

    bool AddCastMember(NarrativeCastMember castMember);

    bool ReplaceCastMember(NarrativeCastMember castMember);

    bool AddRole(NarrativeRole role);

    bool SetQuestIntent(QuestIntentMetadata intent);
    bool AddStoryBeat(StoryBeat storyBeat);
    bool ReplaceStoryBeat(StoryBeat storyBeat);
    bool RemoveStoryBeat(StoryBeatId storyBeatId);
    bool AddStoryBeatRelationship(StoryBeatRelationship relationship);
    bool RemoveStoryBeatRelationship(StoryBeatRelationship relationship);
    bool AddObjectiveIntent(ObjectiveIntent objective);
    bool ReplaceObjectiveIntent(ObjectiveIntent objective);
    bool AddJournalIntent(JournalIntent journal);
    bool ReplaceJournalIntent(JournalIntent journal);
    bool AddNarrativeRequirement(NarrativeRequirement requirement);
    bool ReplaceNarrativeRequirement(NarrativeRequirement requirement);
    bool AddBindingRequirement(NarrativeBindingRequirement requirement);
    bool ReplaceBindingRequirement(NarrativeBindingRequirement requirement);
    bool AddOutcomePlaceholder(OutcomePlaceholder outcome);
    bool ReplaceOutcomePlaceholder(OutcomePlaceholder outcome);

    bool SetNarrativeFlow(NarrativeFlowState narrativeFlow);

    bool EditNarrativeFlow(
        Func<NarrativeAuthoringDocument, NarrativeFlowState> edit);

    NarrativeAuthoringNode CreateConversationNode(
        ConversationId conversationId,
        AuthoringNodeKind kind,
        AuthoringPoint position);

    AuthoringDialogueMenu CreateDialogueMenu(
        ConversationId conversationId,
        AuthoringPoint position);

    NarrativeAuthoringNode CreateDialogueMenuChoice(
        DialogueMenuId menuId,
        AuthoringPoint position);

    bool UpdateDialogueMenuChoice(
        string choiceNodeId,
        DialogueChoiceReofferPolicy reofferPolicy,
        AvailabilityMatchKind availabilityMatch,
        IEnumerable<AvailabilityPredicateId> availabilityPredicateIds,
        ResetTriggerId? resetTriggerId,
        string? authorNote);

    bool MoveDialogueMenuChoice(string choiceNodeId, int newIndex);

    ConversationNodeCreationResult CreateConversationWithInitialNode(
        string title,
        DialoguePlacement placement,
        DialogueNecessity necessity,
        DialogueOccurrence occurrence,
        AuthoringNodeKind nodeKind,
        AuthoringPoint position);

    GuidedNarrativeFlowPlan CommitGuidedNarrativeFlow(
        GuidedNarrativeFlowPlan plan);

    bool SetNodeSpeakerAlias(
        string nodeId,
        AuthoringAliasReference? reference);

    NarrativeAuthoringConnection CreateConnection(
        string sourceNodeId,
        string sourcePinId,
        string targetNodeId,
        string targetPinId);

    bool DeleteDraftNode(string nodeId);

    bool DeleteDraftConnection(string connectionId);

    bool SetConditionGroupOperator(
        string targetNodeId,
        ConditionLogicOperator value);

    void BeginBatch();

    void PreviewMoveNode(string nodeId, AuthoringPoint position);

    void CommitBatch();

    void CancelBatch();

    bool Undo();

    bool Redo();

    IReadOnlyList<AuthoringValidationIssue> Validate(
        bool sourceFingerprintChanged = false);

    void ReplaceWithSavedDocument(
        NarrativeAuthoringDocument document,
        string draftPath);

    void MarkSaved(string draftPath);

    void DiscardChanges();
}

public sealed class AuthoringSession : IAuthoringSession
{
    private readonly NarrativeAuthoringDocument _sourceDocument;
    private readonly IAuthoringConnectionPolicy _connectionPolicy;
    private readonly IAuthoringPinRegistry _pinRegistry;
    private readonly AuthoringValidationService _validationService;
    private readonly NarrativeFlowAuthoringService _narrativeFlowEditor = new();
    private readonly GuidedNarrativeFlowService _guidedNarrativeFlow;
    private readonly AuthoringHistory _history = new();
    private NarrativeAuthoringDocument? _savedDocument;
    private NarrativeAuthoringDocument? _batchBefore;

    public AuthoringSession(
        NarrativeAuthoringDocument sourceDocument,
        IAuthoringConnectionPolicy? connectionPolicy = null,
        IAuthoringPinRegistry? pinRegistry = null,
        AuthoringValidationService? validationService = null)
    {
        ArgumentNullException.ThrowIfNull(sourceDocument);
        _sourceDocument = sourceDocument.Clone();
        Document = sourceDocument;
        _connectionPolicy =
            connectionPolicy ?? AuthoringGraphGrammar.Default;
        _pinRegistry = pinRegistry ?? AuthoringPinRegistry.Default;
        _validationService = validationService
            ?? new AuthoringValidationService(_connectionPolicy);
        _guidedNarrativeFlow = new GuidedNarrativeFlowService(
            _pinRegistry, _connectionPolicy);
    }

    public event EventHandler? StateChanged;

    public GraphInteractionMode Mode { get; private set; }

    public NarrativeAuthoringDocument Document { get; private set; }

    public string? DraftPath { get; private set; }

    public bool IsDirty => Document.IsDirty;

    public bool CanUndo => _history.CanUndo;

    public bool CanRedo => _history.CanRedo;

    public void EnterEditMode()
    {
        if (Mode == GraphInteractionMode.Edit)
        {
            return;
        }

        Mode = GraphInteractionMode.Edit;
        Notify();
    }

    public void EnterViewMode()
    {
        if (Mode == GraphInteractionMode.View)
        {
            return;
        }

        Mode = GraphInteractionMode.View;
        Notify();
    }

    public NarrativeAuthoringNode CreateNode(
        AuthoringNodeKind kind,
        AuthoringPoint position)
    {
        NarrativeAuthoringNode? created = null;
        Execute(() =>
        {
            created = Document.CreateNode(kind, position, _pinRegistry);
            return true;
        });
        return created!;
    }

    public bool UpdateNode(
        string nodeId,
        string? dialogueText,
        string? authorNote,
        string? titleOverride,
        AuthoringTerminalKind terminalKind,
        AuthoringCondition? condition) =>
        Execute(() => Document.UpdateNode(
            nodeId,
            dialogueText,
            authorNote,
            titleOverride,
            terminalKind,
            condition,
            _pinRegistry));

    public bool ModifySourceBackedNode(string nodeId) =>
        Execute(() => Document.ModifySourceBackedNode(nodeId));

    public bool RevertSourceBackedNode(string nodeId) =>
        Execute(() =>
        {
            var choiceChanged = RevertSourceDialogueMenuChoice(nodeId);
            var nodeChanged = Document.RevertSourceBackedNode(
                nodeId,
                _pinRegistry);
            return choiceChanged || nodeChanged;
        });

    private bool RevertSourceDialogueMenuChoice(string nodeId)
    {
        var sourceMenu = _sourceDocument.NarrativeFlow.DialogueMenus
            .FirstOrDefault(menu => menu.Choices.Any(choice =>
                choice.ChoiceNodeId == nodeId));
        var currentMenu = Document.NarrativeFlow.DialogueMenus
            .FirstOrDefault(menu => menu.Choices.Any(choice =>
                choice.ChoiceNodeId == nodeId));
        if (sourceMenu is null || currentMenu is null)
        {
            return false;
        }

        var sourceChoice = sourceMenu.Choices.Single(choice =>
            choice.ChoiceNodeId == nodeId);
        var sourceIndex = sourceMenu.Choices.ToList().FindIndex(choice =>
            choice.ChoiceNodeId == nodeId);
        var currentChoice = currentMenu.Choices.Single(choice =>
            choice.ChoiceNodeId == nodeId);
        var currentIndex = currentMenu.Choices.ToList().FindIndex(choice =>
            choice.ChoiceNodeId == nodeId);
        if (ChoiceEquals(currentChoice, sourceChoice)
            && currentIndex == sourceIndex)
        {
            return false;
        }
        var choices = currentMenu.Choices
            .Where(choice => choice.ChoiceNodeId != nodeId)
            .ToList();
        choices.Insert(Math.Clamp(sourceIndex, 0, choices.Count), sourceChoice);
        Document.SetNarrativeFlow(_narrativeFlowEditor.ReplaceMenu(
            Document,
            CopyMenu(currentMenu, choices)));
        return true;
    }

    public bool SetScriptEdit(AuthoringScriptEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (string.IsNullOrWhiteSpace(Document.PluginBenchProjectId))
        {
            throw new InvalidOperationException(
                "Script editing requires an associated PluginBench project.");
        }

        return Execute(() => Document.SetScriptEdit(edit));
    }

    public bool RemoveScriptEdit(string scriptIdentity) =>
        Execute(() => Document.RemoveScriptEdit(scriptIdentity));

    public bool AddBindingSlot(NarrativeBindingSlot slot) =>
        Execute(() => Document.AddBindingSlot(slot));

    public bool ReplaceBindingSlot(NarrativeBindingSlot slot) =>
        Execute(() => Document.ReplaceBindingSlot(slot));

    public bool RemoveBindingSlot(AuthoringAliasId aliasId) =>
        Execute(() => Document.RemoveBindingSlot(aliasId));

    public bool AddCastMember(NarrativeCastMember castMember) =>
        Execute(() => Document.AddCastMember(castMember));

    public bool ReplaceCastMember(NarrativeCastMember castMember) =>
        Execute(() => Document.ReplaceCastMember(castMember));

    public bool AddRole(NarrativeRole role) =>
        Execute(() => Document.AddRole(role));

    public bool SetQuestIntent(QuestIntentMetadata intent) =>
        Execute(() => Document.SetQuestIntent(intent));
    public bool AddStoryBeat(StoryBeat storyBeat) => Execute(() => Document.AddStoryBeat(storyBeat));
    public bool ReplaceStoryBeat(StoryBeat storyBeat) => Execute(() => Document.ReplaceStoryBeat(storyBeat));
    public bool RemoveStoryBeat(StoryBeatId storyBeatId) => Execute(() => Document.RemoveStoryBeat(storyBeatId));
    public bool AddStoryBeatRelationship(StoryBeatRelationship relationship) =>
        Execute(() => Document.AddStoryBeatRelationship(relationship));
    public bool RemoveStoryBeatRelationship(StoryBeatRelationship relationship) =>
        Execute(() => Document.RemoveStoryBeatRelationship(relationship));
    public bool AddObjectiveIntent(ObjectiveIntent objective) => Execute(() => Document.AddObjectiveIntent(objective));
    public bool ReplaceObjectiveIntent(ObjectiveIntent objective) => Execute(() => Document.ReplaceObjectiveIntent(objective));
    public bool AddJournalIntent(JournalIntent journal) => Execute(() => Document.AddJournalIntent(journal));
    public bool ReplaceJournalIntent(JournalIntent journal) => Execute(() => Document.ReplaceJournalIntent(journal));
    public bool AddNarrativeRequirement(NarrativeRequirement requirement) =>
        Execute(() => Document.AddNarrativeRequirement(requirement));
    public bool ReplaceNarrativeRequirement(NarrativeRequirement requirement) =>
        Execute(() => Document.ReplaceNarrativeRequirement(requirement));
    public bool AddBindingRequirement(NarrativeBindingRequirement requirement) =>
        Execute(() => Document.AddBindingRequirement(requirement));
    public bool ReplaceBindingRequirement(NarrativeBindingRequirement requirement) =>
        Execute(() => Document.ReplaceBindingRequirement(requirement));
    public bool AddOutcomePlaceholder(OutcomePlaceholder outcome) =>
        Execute(() => Document.AddOutcomePlaceholder(outcome));
    public bool ReplaceOutcomePlaceholder(OutcomePlaceholder outcome) =>
        Execute(() => Document.ReplaceOutcomePlaceholder(outcome));

    public bool SetNarrativeFlow(NarrativeFlowState narrativeFlow) =>
        Execute(() => Document.SetNarrativeFlow(narrativeFlow));

    public bool EditNarrativeFlow(
        Func<NarrativeAuthoringDocument, NarrativeFlowState> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        return Execute(() => Document.SetNarrativeFlow(edit(Document)));
    }

    public NarrativeAuthoringNode CreateConversationNode(
        ConversationId conversationId,
        AuthoringNodeKind kind,
        AuthoringPoint position)
    {
        NarrativeAuthoringNode? created = null;
        Execute(() =>
        {
            created = Document.CreateNode(kind, position, _pinRegistry);
            var flow = _narrativeFlowEditor.AddNodeMembership(
                Document, conversationId, created.AuthoringNodeId);
            Document.SetNarrativeFlow(flow);
            return true;
        });
        return created!;
    }

    public AuthoringDialogueMenu CreateDialogueMenu(
        ConversationId conversationId,
        AuthoringPoint position)
    {
        AuthoringDialogueMenu? created = null;
        Execute(() =>
        {
            var menuId = DialogueMenuId.Create();
            Document.CreateNode(
                AuthoringNodeKind.DialogueMenu,
                position,
                _pinRegistry,
                menuId.Value);
            var withMembership = _narrativeFlowEditor.AddNodeMembership(
                Document, conversationId, menuId.Value);
            created = new AuthoringDialogueMenu(
                menuId,
                Document.AuthoringQuestId,
                conversationId,
                [],
                DialogueMenuOrderBasis.AuthorDefined,
                order: withMembership.DialogueMenus.Count * 10);
            Document.SetNarrativeFlow(withMembership);
            Document.SetNarrativeFlow(
                _narrativeFlowEditor.AddMenu(Document, created));
            return true;
        });
        return created!;
    }

    public NarrativeAuthoringNode CreateDialogueMenuChoice(
        DialogueMenuId menuId,
        AuthoringPoint position)
    {
        NarrativeAuthoringNode? created = null;
        Execute(() =>
        {
            var menu = Document.NarrativeFlow.DialogueMenus
                .FirstOrDefault(value => value.MenuId == menuId)
                ?? throw new InvalidOperationException(
                    $"Dialogue menu '{menuId}' was not found.");
            created = Document.CreateNode(
                AuthoringNodeKind.PlayerChoice, position, _pinRegistry);
            var withMembership = _narrativeFlowEditor.AddNodeMembership(
                Document, menu.ConversationId,
                created.AuthoringNodeId);
            Document.SetNarrativeFlow(withMembership);
            Document.SetNarrativeFlow(_narrativeFlowEditor.AddChoiceToMenu(
                Document,
                menuId,
                new AuthoringDialogueMenuChoice(created.AuthoringNodeId)));
            return true;
        });
        return created!;
    }

    public bool UpdateDialogueMenuChoice(
        string choiceNodeId,
        DialogueChoiceReofferPolicy reofferPolicy,
        AvailabilityMatchKind availabilityMatch,
        IEnumerable<AvailabilityPredicateId> availabilityPredicateIds,
        ResetTriggerId? resetTriggerId,
        string? authorNote)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(choiceNodeId);
        ArgumentNullException.ThrowIfNull(availabilityPredicateIds);
        return Execute(() =>
        {
            var menu = FindChoiceMenu(choiceNodeId);
            var current = menu.Choices.Single(choice =>
                choice.ChoiceNodeId == choiceNodeId);
            var replacement = new AuthoringDialogueMenuChoice(
                current.ChoiceNodeId,
                reofferPolicy,
                availabilityMatch,
                availabilityPredicateIds,
                resetTriggerId,
                authorNote);
            if (ChoiceEquals(current, replacement))
            {
                return false;
            }

            var choices = menu.Choices.Select(choice =>
                choice.ChoiceNodeId == choiceNodeId ? replacement : choice);
            Document.SetNarrativeFlow(_narrativeFlowEditor.ReplaceMenu(
                Document,
                CopyMenu(menu, choices)));
            Document.MarkNodeRelatedAuthoringChanged(choiceNodeId);
            return true;
        });
    }

    public bool MoveDialogueMenuChoice(string choiceNodeId, int newIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(choiceNodeId);
        return Execute(() =>
        {
            var menu = FindChoiceMenu(choiceNodeId);
            var currentIndex = menu.Choices.ToList().FindIndex(choice =>
                choice.ChoiceNodeId == choiceNodeId);
            var boundedIndex = Math.Clamp(newIndex, 0, menu.Choices.Count - 1);
            if (currentIndex == boundedIndex)
            {
                return false;
            }

            Document.SetNarrativeFlow(_narrativeFlowEditor.MoveMenuChoice(
                Document.NarrativeFlow,
                menu.MenuId,
                choiceNodeId,
                boundedIndex));
            Document.MarkNodeRelatedAuthoringChanged(choiceNodeId);
            return true;
        });
    }

    private AuthoringDialogueMenu FindChoiceMenu(string choiceNodeId) =>
        Document.NarrativeFlow.DialogueMenus.SingleOrDefault(menu =>
            menu.Choices.Any(choice => choice.ChoiceNodeId == choiceNodeId))
        ?? throw new KeyNotFoundException(
            $"Dialogue choice '{choiceNodeId}' does not belong to a dialogue menu.");

    private static AuthoringDialogueMenu CopyMenu(
        AuthoringDialogueMenu menu,
        IEnumerable<AuthoringDialogueMenuChoice> choices) =>
        new(
            menu.MenuId,
            menu.OwningQuestId,
            menu.ConversationId,
            choices,
            menu.OrderBasis,
            menu.AuthorNote,
            menu.Order);

    private static bool ChoiceEquals(
        AuthoringDialogueMenuChoice first,
        AuthoringDialogueMenuChoice second) =>
        first.ChoiceNodeId == second.ChoiceNodeId
        && first.ReofferPolicy == second.ReofferPolicy
        && first.AvailabilityMatch == second.AvailabilityMatch
        && first.AvailabilityPredicateIds.SequenceEqual(
            second.AvailabilityPredicateIds)
        && first.ResetTriggerId == second.ResetTriggerId
        && first.AuthorNote == second.AuthorNote;

    public ConversationNodeCreationResult CreateConversationWithInitialNode(
        string title,
        DialoguePlacement placement,
        DialogueNecessity necessity,
        DialogueOccurrence occurrence,
        AuthoringNodeKind nodeKind,
        AuthoringPoint position)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(placement);
        var conversationId = ConversationId.Create();
        var menuId = nodeKind == AuthoringNodeKind.DialogueMenu
            ? DialogueMenuId.Create()
            : null;
        var nodeId = menuId?.Value ?? $"draft-node:{Guid.NewGuid():N}";
        NarrativeAuthoringNode? created = null;
        Execute(() =>
        {
            created = Document.CreateNode(
                nodeKind, position, _pinRegistry, nodeId);
            var conversation = new AuthoringConversation(
                conversationId,
                Document.AuthoringQuestId,
                title,
                placement,
                necessity,
                occurrence,
                [nodeId],
                order: Document.NarrativeFlow.Conversations.Count * 10);
            Document.SetNarrativeFlow(
                _narrativeFlowEditor.AddConversation(Document, conversation));
            if (menuId is not null)
            {
                Document.SetNarrativeFlow(_narrativeFlowEditor.AddMenu(
                    Document,
                    new AuthoringDialogueMenu(
                        menuId,
                        Document.AuthoringQuestId,
                        conversationId,
                        [],
                        DialogueMenuOrderBasis.AuthorDefined)));
            }
            return true;
        });
        return new ConversationNodeCreationResult(conversationId, created!);
    }

    public GuidedNarrativeFlowPlan CommitGuidedNarrativeFlow(
        GuidedNarrativeFlowPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Execute(() =>
        {
            Document = _guidedNarrativeFlow.Apply(Document, plan);
            return true;
        });
        return plan;
    }

    public bool SetNodeSpeakerAlias(
        string nodeId,
        AuthoringAliasReference? reference) =>
        Execute(() => Document.SetNodeSpeakerAlias(nodeId, reference));

    public NarrativeAuthoringConnection CreateConnection(
        string sourceNodeId,
        string sourcePinId,
        string targetNodeId,
        string targetPinId)
    {
        var kind = AuthoringGraphGrammar.DetermineKind(
            Document,
            sourceNodeId,
            sourcePinId,
            targetNodeId,
            targetPinId);
        var validation = _connectionPolicy.Validate(
            Document,
            sourceNodeId,
            sourcePinId,
            targetNodeId,
            targetPinId,
            kind);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException(validation.Message);
        }

        var connection = new NarrativeAuthoringConnection(
            $"draft-connection:{Guid.NewGuid():N}",
            null,
            sourceNodeId,
            sourcePinId,
            targetNodeId,
            targetPinId,
            null,
            false,
            AuthoringChangeState.New,
            [],
            kind);
        Execute(() =>
        {
            Document.AddConnection(connection);
            return true;
        });
        return connection;
    }

    public bool SetConditionGroupOperator(
        string targetNodeId,
        ConditionLogicOperator value) =>
        Execute(() => Document.SetConditionGroupOperator(
            targetNodeId,
            value));

    public bool DeleteDraftNode(string nodeId) =>
        Execute(() =>
        {
            var removed = Document.DeleteDraftNode(nodeId);
            if (removed)
            {
                Document.SetNarrativeFlow(
                    _narrativeFlowEditor.RemoveNodeMembership(
                        Document.NarrativeFlow, nodeId));
            }
            return removed;
        });

    public bool DeleteDraftConnection(string connectionId) =>
        Execute(() => Document.DeleteDraftConnection(connectionId));

    public void BeginBatch()
    {
        EnsureEditMode();
        _batchBefore ??= Document.Clone();
    }

    public void PreviewMoveNode(string nodeId, AuthoringPoint position)
    {
        EnsureEditMode();
        Document.MoveNode(nodeId, position);
    }

    public void CommitBatch()
    {
        if (_batchBefore is null)
        {
            return;
        }

        if (!DocumentEquivalent(_batchBefore, Document))
        {
            _history.Push(_batchBefore, Document.Clone());
            ApplyHistoryDirtyState();
            Notify();
        }

        _batchBefore = null;
    }

    public void CancelBatch()
    {
        if (_batchBefore is null)
        {
            return;
        }

        Document = _batchBefore;
        _batchBefore = null;
        ApplyHistoryDirtyState();
        Notify();
    }

    public bool Undo()
    {
        if (!_history.TryUndo(out var document))
        {
            return false;
        }

        Document = document;
        ApplyHistoryDirtyState();
        Notify();
        return true;
    }

    public bool Redo()
    {
        if (!_history.TryRedo(out var document))
        {
            return false;
        }

        Document = document;
        ApplyHistoryDirtyState();
        Notify();
        return true;
    }

    public IReadOnlyList<AuthoringValidationIssue> Validate(
        bool sourceFingerprintChanged = false)
    {
        var issues = _validationService.Validate(
            Document,
            sourceFingerprintChanged);
        Notify();
        return issues;
    }

    public void ReplaceWithSavedDocument(
        NarrativeAuthoringDocument document,
        string draftPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(draftPath);
        Document = document;
        Document.MarkSaved(Document.ModifiedUtc);
        DraftPath = Path.GetFullPath(draftPath);
        _savedDocument = Document.Clone();
        _history.MarkClean();
        ApplyHistoryDirtyState();
        Notify();
    }

    public void MarkSaved(string draftPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(draftPath);
        Document.MarkSaved(Document.ModifiedUtc);
        DraftPath = Path.GetFullPath(draftPath);
        _savedDocument = Document.Clone();
        _history.MarkClean();
        ApplyHistoryDirtyState();
        Notify();
    }

    public void DiscardChanges()
    {
        Document = (_savedDocument ?? _sourceDocument).Clone();
        Document.MarkSaved(Document.ModifiedUtc);
        _history.Clear();
        Notify();
    }

    private bool Execute(Func<bool> mutation)
    {
        EnsureEditMode();
        var before = Document.Clone();
        if (!mutation())
        {
            return false;
        }

        if (_batchBefore is not null)
        {
            return true;
        }

        _history.Push(before, Document.Clone());
        ApplyHistoryDirtyState();
        Notify();
        return true;
    }

    private void EnsureEditMode()
    {
        if (Mode != GraphInteractionMode.Edit)
        {
            throw new InvalidOperationException(
                "Authoring mutations require Edit mode.");
        }
    }

    private void ApplyHistoryDirtyState()
    {
        Document.SetDirty(!_history.IsAtCleanState);
    }

    private void Notify() => StateChanged?.Invoke(this, EventArgs.Empty);

    private static bool DocumentEquivalent(
        NarrativeAuthoringDocument left,
        NarrativeAuthoringDocument right) =>
        left.Nodes.Count == right.Nodes.Count
        && left.Connections.Count == right.Connections.Count
        && left.ScriptEdits.SequenceEqual(right.ScriptEdits)
        && left.CastMembers.SequenceEqual(right.CastMembers)
        && left.Roles.SequenceEqual(right.Roles)
        && left.BindingSlots.SequenceEqual(right.BindingSlots)
        && left.QuestIntent == right.QuestIntent
        && left.StoryBeats.SequenceEqual(right.StoryBeats)
        && left.StoryBeatRelationships.SequenceEqual(right.StoryBeatRelationships)
        && left.ObjectiveIntents.SequenceEqual(right.ObjectiveIntents)
        && left.JournalIntents.SequenceEqual(right.JournalIntents)
        && left.NarrativeRequirements.SequenceEqual(right.NarrativeRequirements)
        && left.BindingRequirements.SequenceEqual(right.BindingRequirements)
        && left.OutcomePlaceholders.SequenceEqual(right.OutcomePlaceholders)
        && left.NarrativeFlow == right.NarrativeFlow
        && left.Nodes.Zip(right.Nodes).All(pair =>
            pair.First.AuthoringNodeId == pair.Second.AuthoringNodeId
            && pair.First.Position == pair.Second.Position
            && pair.First.DialogueText == pair.Second.DialogueText
            && pair.First.AuthorNote == pair.Second.AuthorNote
            && pair.First.TitleOverride == pair.Second.TitleOverride
            && pair.First.ChangeState == pair.Second.ChangeState
            && Equals(
                pair.First.SpeakerAliasReference,
                pair.Second.SpeakerAliasReference));
}

internal sealed class AuthoringHistory
{
    private readonly List<Entry> _entries = [];
    private int _index;
    private int _cleanIndex;

    public bool CanUndo => _index > 0;

    public bool CanRedo => _index < _entries.Count;

    public bool IsAtCleanState => _index == _cleanIndex;

    public void Push(
        NarrativeAuthoringDocument before,
        NarrativeAuthoringDocument after)
    {
        if (_index < _entries.Count)
        {
            _entries.RemoveRange(_index, _entries.Count - _index);
            if (_cleanIndex > _index)
            {
                _cleanIndex = -1;
            }
        }

        _entries.Add(new Entry(before.Clone(), after.Clone()));
        _index++;
    }

    public bool TryUndo(out NarrativeAuthoringDocument document)
    {
        if (!CanUndo)
        {
            document = null!;
            return false;
        }

        _index--;
        document = _entries[_index].Before.Clone();
        return true;
    }

    public bool TryRedo(out NarrativeAuthoringDocument document)
    {
        if (!CanRedo)
        {
            document = null!;
            return false;
        }

        document = _entries[_index].After.Clone();
        _index++;
        return true;
    }

    public void MarkClean()
    {
        _cleanIndex = _index;
    }

    public void Clear()
    {
        _entries.Clear();
        _index = 0;
        _cleanIndex = 0;
    }

    private sealed record Entry(
        NarrativeAuthoringDocument Before,
        NarrativeAuthoringDocument After);
}

public sealed class AuthoringSessionManager
{
    private readonly Dictionary<string, IAuthoringSession> _sessions =
        new(StringComparer.Ordinal);

    public IReadOnlyCollection<IAuthoringSession> Sessions =>
        _sessions.Values;

    public IAuthoringSession GetOrCreate(
        string sourceQuestIdentity,
        Func<NarrativeAuthoringDocument> documentFactory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceQuestIdentity);
        ArgumentNullException.ThrowIfNull(documentFactory);
        if (_sessions.TryGetValue(sourceQuestIdentity, out var existing))
        {
            return existing;
        }

        var created = new AuthoringSession(documentFactory());
        _sessions.Add(sourceQuestIdentity, created);
        return created;
    }

    public IAuthoringSession Attach(
        NarrativeAuthoringDocument document,
        string draftPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(draftPath);
        var session = new AuthoringSession(document);
        session.ReplaceWithSavedDocument(document, draftPath);
        _sessions[SessionKey(document)] = session;
        return session;
    }

    public IAuthoringSession AttachNew(NarrativeAuthoringDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var session = new AuthoringSession(document);
        _sessions[SessionKey(document)] = session;
        return session;
    }

    public bool Remove(AuthoringQuestId authoringQuestId)
    {
        ArgumentNullException.ThrowIfNull(authoringQuestId);
        return _sessions.Remove(authoringQuestId.Value);
    }

    public bool TryGet(
        string sourceQuestIdentity,
        out IAuthoringSession? session) =>
        _sessions.TryGetValue(sourceQuestIdentity, out session);

    public bool TryGet(
        AuthoringQuestId authoringQuestId,
        out IAuthoringSession? session)
    {
        ArgumentNullException.ThrowIfNull(authoringQuestId);
        return _sessions.TryGetValue(authoringQuestId.Value, out session);
    }

    public void Clear() => _sessions.Clear();

    private static string SessionKey(NarrativeAuthoringDocument document) =>
        document.SourceQuestIdentity ?? document.AuthoringQuestId.Value;
}
