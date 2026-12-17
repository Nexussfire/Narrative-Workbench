using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Authoring;

/// <summary>
/// Transient input for guided authoring. It is compiled into the same contracts
/// used by manual Narrative Flow and is never persisted as a parallel model.
/// </summary>
public sealed record GuidedNarrativeFlowRequest(
    string Title,
    DialoguePlacement Placement,
    DialogueNecessity Necessity,
    DialogueOccurrence Occurrence,
    IReadOnlyList<GuidedParticipantSelection> Participants,
    string PrimarySpeakerKey,
    string OpeningResponse,
    IReadOnlyList<GuidedDialogueChoice> Choices,
    AvailabilityMatchKind AvailabilityMatch = AvailabilityMatchKind.AllOf,
    GuidedAvailabilityIntent? Availability = null,
    bool SatisfyWhenEndingReached = false,
    GuidedProgressionIntent? Progression = null,
    string? ActionIntent = null,
    string? SceneIntent = null,
    StoryBeatId? OccurrenceStoryBeatId = null,
    string? ResetDescription = null,
    string? AuthorNote = null);

public sealed record GuidedParticipantSelection
{
    private GuidedParticipantSelection(
        string key,
        NarrativeCastMemberId? existingCastMemberId,
        InitialQuestParticipant? newParticipant)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if ((existingCastMemberId is null) == (newParticipant is null))
        {
            throw new ArgumentException(
                "A guided participant must identify either existing cast or one new participant.");
        }

        Key = key.Trim();
        ExistingCastMemberId = existingCastMemberId;
        NewParticipant = newParticipant;
    }

    public string Key { get; }
    public NarrativeCastMemberId? ExistingCastMemberId { get; }
    public InitialQuestParticipant? NewParticipant { get; }

    public static GuidedParticipantSelection Existing(
        NarrativeCastMemberId castMemberId) =>
        new($"cast:{castMemberId?.Value}",
            castMemberId ?? throw new ArgumentNullException(nameof(castMemberId)), null);

    public static GuidedParticipantSelection New(
        string key,
        InitialQuestParticipant participant) =>
        new(key, null, participant ?? throw new ArgumentNullException(nameof(participant)));
}

public enum GuidedChoiceDestinationKind
{
    EndConversation,
    ReturnToMenu,
    EnterAnotherMenu,
    ContinueElsewhere,
    Undecided,
}

public sealed record GuidedDialogueChoice(
    string PlayerText,
    string? ResponseText = null,
    DialogueChoiceReofferPolicy ReofferPolicy =
        DialogueChoiceReofferPolicy.Unspecified,
    GuidedChoiceDestinationKind Destination =
        GuidedChoiceDestinationKind.EndConversation,
    string? DestinationAuthoringId = null,
    ResetTriggerId? ResetTriggerId = null,
    string? AuthorNote = null);

public sealed record GuidedAvailabilityIntent(
    AvailabilityPredicateKind Kind,
    string? TargetAuthoringId = null,
    StoryBeatPredicateState? StoryBeatState = null,
    ObjectivePredicateState? ObjectiveState = null,
    OutcomePredicateState? OutcomeState = null,
    string? Description = null);

public sealed record GuidedProgressionIntent(
    DialogueEffectKind Kind,
    DialogueEffectTargetKind TargetKind,
    string TargetAuthoringId,
    string? Description = null);

public sealed class GuidedNarrativeFlowPlan
{
    internal GuidedNarrativeFlowPlan(
        AuthoringQuestId owningQuestId,
        AuthoringConversation conversation,
        IEnumerable<NarrativeCastMember> castMembers,
        IEnumerable<NarrativeRole> roles,
        IEnumerable<NarrativeBindingSlot> bindingSlots,
        IEnumerable<NarrativeAuthoringNode> nodes,
        IEnumerable<NarrativeAuthoringConnection> connections,
        IEnumerable<AuthoringDialogueMenu> dialogueMenus,
        ConversationAvailabilityPredicate? availability,
        DialogueEffect? effect,
        NarrativeActionIntent? action,
        NarrativeSceneIntent? scene)
    {
        OwningQuestId = owningQuestId;
        Conversation = conversation;
        CastMembers = ReadOnly(castMembers, value => value.CastMemberId.Value);
        Roles = ReadOnly(roles, value => value.RoleId.Value);
        BindingSlots = ReadOnly(bindingSlots, value => value.AliasId.Value);
        Nodes = new ReadOnlyCollection<NarrativeAuthoringNode>(nodes.ToArray());
        Connections = new ReadOnlyCollection<NarrativeAuthoringConnection>(connections.ToArray());
        DialogueMenus = ReadOnly(dialogueMenus, value => value.MenuId.Value);
        Availability = availability;
        Effect = effect;
        Action = action;
        Scene = scene;
    }

    public AuthoringQuestId OwningQuestId { get; }
    public AuthoringConversation Conversation { get; }
    public IReadOnlyList<NarrativeCastMember> CastMembers { get; }
    public IReadOnlyList<NarrativeRole> Roles { get; }
    public IReadOnlyList<NarrativeBindingSlot> BindingSlots { get; }
    public IReadOnlyList<NarrativeAuthoringNode> Nodes { get; }
    public IReadOnlyList<NarrativeAuthoringConnection> Connections { get; }
    public IReadOnlyList<AuthoringDialogueMenu> DialogueMenus { get; }
    public ConversationAvailabilityPredicate? Availability { get; }
    public DialogueEffect? Effect { get; }
    public NarrativeActionIntent? Action { get; }
    public NarrativeSceneIntent? Scene { get; }

    public string EntryNodeId => Nodes.First(value =>
        value.Kind == AuthoringNodeKind.DialogueEntry).AuthoringNodeId;

    public string OpeningResponseNodeId => Nodes.First(value =>
        value.Kind == AuthoringNodeKind.NpcResponse).AuthoringNodeId;

    public string TerminalNodeId => Nodes.Single(value =>
        value.Kind == AuthoringNodeKind.Terminal).AuthoringNodeId;

    private static IReadOnlyList<T> ReadOnly<T>(
        IEnumerable<T> values,
        Func<T, string> key) => new ReadOnlyCollection<T>(
            values.OrderBy(key, StringComparer.Ordinal).ToArray());
}

public sealed class GuidedNarrativeFlowService
{
    private readonly IAuthoringPinRegistry _pinRegistry;
    private readonly IAuthoringConnectionPolicy _connectionPolicy;
    private readonly NarrativeFlowAuthoringService _flowEditor = new();
    private readonly NarrativeAuthoringDocumentValidator _documentValidator = new();

    public GuidedNarrativeFlowService(
        IAuthoringPinRegistry? pinRegistry = null,
        IAuthoringConnectionPolicy? connectionPolicy = null)
    {
        _pinRegistry = pinRegistry ?? AuthoringPinRegistry.Default;
        _connectionPolicy = connectionPolicy ?? AuthoringGraphGrammar.Default;
    }

    public GuidedNarrativeFlowPlan Prepare(
        NarrativeAuthoringDocument document,
        GuidedNarrativeFlowRequest request)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(document, request);

        var questId = document.AuthoringQuestId;
        var newCast = new List<NarrativeCastMember>();
        var newRoles = new List<NarrativeRole>();
        var newAliases = new List<NarrativeBindingSlot>();
        var participantIds = new List<NarrativeCastMemberId>();
        var participantRoleIds = new List<NarrativeRoleId>();
        var participantIdsByKey = new Dictionary<string, NarrativeCastMemberId>(
            StringComparer.Ordinal);
        DraftAliasReference? speakerAlias = null;

        foreach (var selection in request.Participants)
        {
            var member = ResolveParticipant(
                document, selection, newCast, newRoles, newAliases);
            participantIds.Add(member.CastMemberId);
            participantIdsByKey[selection.Key] = member.CastMemberId;
            participantRoleIds.AddRange(member.RoleIds);
            if (selection.Key == request.PrimarySpeakerKey)
            {
                speakerAlias = EnsureSpeakerAlias(
                    document, member, newRoles, newAliases);
            }
        }

        participantRoleIds.AddRange(newRoles
            .Where(role => participantIds.Contains(role.CastMemberId))
            .Select(role => role.RoleId));

        if (speakerAlias is null)
        {
            throw new InvalidOperationException(
                "Choose a resolved primary participant for the opening NPC response.");
        }

        var conversationId = ConversationId.Create();
        var menuId = request.Choices.Count > 0
            ? DialogueMenuId.Create()
            : null;
        var nodes = BuildNodes(document, request, speakerAlias, menuId);
        var choiceNodes = nodes.Where(value =>
            value.Kind == AuthoringNodeKind.PlayerChoice).ToArray();
        var menu = menuId is null ? null : new AuthoringDialogueMenu(
            menuId, questId, conversationId,
            request.Choices.Select((choice, index) =>
                new AuthoringDialogueMenuChoice(
                    choiceNodes[index].AuthoringNodeId,
                    choice.ReofferPolicy,
                    resetTriggerId: choice.ResetTriggerId,
                    authorNote: choice.AuthorNote)),
            DialogueMenuOrderBasis.AuthorDefined);
        var additionalMenus = nodes
            .Where(node => node.Kind == AuthoringNodeKind.DialogueMenu
                && node.AuthoringNodeId != menuId?.Value)
            .Select((node, index) => new AuthoringDialogueMenu(
                new DialogueMenuId(node.AuthoringNodeId),
                questId,
                conversationId,
                [],
                DialogueMenuOrderBasis.AuthorDefined,
                order: (index + 1) * 10))
            .ToArray();
        var connections = BuildConnections(document, request, nodes);
        var terminalId = nodes.Single(value =>
            value.Kind == AuthoringNodeKind.Terminal).AuthoringNodeId;
        var satisfaction = request.SatisfyWhenEndingReached
            ? new[]
            {
                new ConversationSatisfaction(
                    ConversationSatisfactionKind.CompletionNodeReached,
                    terminalId),
            }
            : [];
        var availability = request.Availability is { } availabilityIntent
            ? BuildAvailability(
                questId,
                conversationId,
                ResolveAvailabilityParticipant(
                    availabilityIntent,
                    participantIdsByKey))
            : null;
        var conversation = new AuthoringConversation(
            conversationId,
            questId,
            request.Title,
            request.Placement,
            request.Necessity,
            request.Occurrence,
            nodes.Select(value => value.AuthoringNodeId),
            request.Placement.StoryBeatId is { } placementBeat
                ? [placementBeat]
                : [],
            participantIds,
            participantRoleIds,
            availabilityMatch: request.AvailabilityMatch,
            availabilityPredicateIds: availability is null
                ? []
                : [availability.PredicateId],
            satisfaction: satisfaction,
            occurrenceStoryBeatId: request.Occurrence == DialogueOccurrence.OncePerBeat
                ? request.OccurrenceStoryBeatId
                : null,
            unresolvedResetDescription:
                request.Occurrence == DialogueOccurrence.RepeatableAfterNarrativeReset
                    ? request.ResetDescription
                    : null,
            authorNote: request.AuthorNote,
            order: document.NarrativeFlow.Conversations.Count * 10);
        var effect = request.Progression is { } progression
            ? new DialogueEffect(
                DialogueEffectId.Create(), questId, conversationId,
                progression.Kind,
                new DialogueEffectTarget(
                    progression.TargetKind,
                    progression.TargetAuthoringId),
                terminalId,
                progression.Description)
            : null;
        var action = Normalize(request.ActionIntent) is { } actionText
            ? new NarrativeActionIntent(
                ActionIntentId.Create(), questId, conversationId,
                actionText, terminalId)
            : null;
        var scene = Normalize(request.SceneIntent) is { } sceneText
            ? new NarrativeSceneIntent(
                SceneIntentId.Create(), questId, sceneText, conversationId,
                request.Placement,
                request.Placement.StoryBeatId is { } beat ? [beat] : [],
                participantIds,
                participantRoleIds,
                requiresCreationKitCompletion: true)
            : null;

        return new GuidedNarrativeFlowPlan(
            questId, conversation, newCast, newRoles, newAliases,
            nodes, connections,
            menu is null ? additionalMenus : [menu, .. additionalMenus],
            availability, effect, action, scene);
    }

    public NarrativeAuthoringDocument Apply(
        NarrativeAuthoringDocument document,
        GuidedNarrativeFlowPlan plan)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.OwningQuestId != document.AuthoringQuestId)
        {
            throw new InvalidOperationException(
                "The guided flow plan belongs to another authored quest.");
        }

        var candidate = document.Clone();
        foreach (var member in plan.CastMembers)
        {
            candidate.AddCastMember(member);
        }
        foreach (var role in plan.Roles)
        {
            candidate.AddRole(role);
        }
        foreach (var alias in plan.BindingSlots)
        {
            candidate.AddBindingSlot(alias);
        }
        foreach (var node in plan.Nodes)
        {
            candidate.AddNode(node.Clone());
        }
        var flow = _flowEditor.AddConversation(candidate, plan.Conversation);
        candidate.SetNarrativeFlow(flow);
        foreach (var menu in plan.DialogueMenus)
        {
            candidate.SetNarrativeFlow(_flowEditor.AddMenu(candidate, menu));
        }
        foreach (var connection in plan.Connections)
        {
            var validation = _connectionPolicy.Validate(
                candidate,
                connection.SourceNodeId,
                connection.SourcePinId,
                connection.TargetNodeId,
                connection.TargetPinId,
                connection.Kind);
            if (!validation.IsValid)
            {
                throw new InvalidOperationException(
                    $"Guided connection '{connection.AuthoringConnectionId}' is invalid: "
                    + validation.Message);
            }
            candidate.AddConnection(connection);
        }

        if (plan.Availability is { } availability)
        {
            candidate.SetNarrativeFlow(
                _flowEditor.UpsertPredicate(candidate, availability));
        }
        if (plan.Effect is { } effect)
        {
            candidate.SetNarrativeFlow(_flowEditor.UpsertEffect(candidate, effect));
        }
        if (plan.Action is { } action)
        {
            candidate.SetNarrativeFlow(_flowEditor.UpsertAction(candidate, action));
        }
        if (plan.Scene is { } scene)
        {
            candidate.SetNarrativeFlow(_flowEditor.UpsertScene(candidate, scene));
        }

        _documentValidator.Validate(candidate);
        return candidate;
    }

    private NarrativeCastMember ResolveParticipant(
        NarrativeAuthoringDocument document,
        GuidedParticipantSelection selection,
        ICollection<NarrativeCastMember> newCast,
        ICollection<NarrativeRole> newRoles,
        ICollection<NarrativeBindingSlot> newAliases)
    {
        if (selection.ExistingCastMemberId is { } existingId)
        {
            return document.CastMembers.FirstOrDefault(value =>
                value.CastMemberId == existingId)
                ?? throw new InvalidOperationException(
                    $"Cast member '{existingId}' does not exist in this quest.");
        }

        var participant = selection.NewParticipant!;
        var duplicate = document.CastMembers.Concat(newCast).FirstOrDefault(value =>
            value.ActorIdentity is { } identity
            && string.Equals(
                identity.SourceIdentity,
                participant.ActorIdentity.SourceIdentity,
                StringComparison.OrdinalIgnoreCase));
        if (duplicate is not null)
        {
            return duplicate;
        }

        if (!participant.ActorIdentity.IsResolved
            || participant.ActorIdentity.IsDeleted)
        {
            throw new InvalidOperationException(
                "Guided participants require a resolved, non-deleted source identity.");
        }

        var castId = NarrativeCastMemberId.Create();
        var roleId = NarrativeRoleId.Create();
        var role = new NarrativeRole(
            roleId, document.AuthoringQuestId, castId, participant.RoleKind);
        var member = new NarrativeCastMember(
            castId, document.AuthoringQuestId, participant.DisplayName,
            participant.ActorIdentity, [roleId]);
        newCast.Add(member);
        newRoles.Add(role);
        if (participant.RequiresAliasPlan)
        {
            newAliases.Add(CreateAlias(
                document.AuthoringQuestId,
                member,
                role,
                participant.BindingIntent,
                participant.AliasName));
        }
        return member;
    }

    private static DraftAliasReference EnsureSpeakerAlias(
        NarrativeAuthoringDocument document,
        NarrativeCastMember member,
        ICollection<NarrativeRole> newRoles,
        ICollection<NarrativeBindingSlot> newAliases)
    {
        var existing = document.BindingSlots.Concat(newAliases).FirstOrDefault(value =>
            value.LinkedCastMemberId == member.CastMemberId
            && value.TargetKind == NarrativeBindingTargetKind.Actor
            && value.Purposes.Contains(NarrativeAliasPurpose.DialogueSpeaker)
            && value.Ownership == NarrativeBindingOwnership.DraftOwned);
        if (existing is not null)
        {
            return new DraftAliasReference(document.AuthoringQuestId, existing.AliasId);
        }

        var role = document.Roles.Concat(newRoles).FirstOrDefault(value =>
            value.CastMemberId == member.CastMemberId
            && value.Kind is NarrativeRoleKind.PrimarySpeaker
                or NarrativeRoleKind.SupportingSpeaker
                or NarrativeRoleKind.QuestGiver);
        if (role is null)
        {
            role = new NarrativeRole(
                NarrativeRoleId.Create(), document.AuthoringQuestId,
                member.CastMemberId, NarrativeRoleKind.PrimarySpeaker);
            newRoles.Add(role);
        }

        var bindingIntent = member.ActorIdentity?.Kind switch
        {
            NarrativeIdentityKind.PlacedReference =>
                NarrativeBindingIntent.ExistingPlacedReference,
            NarrativeIdentityKind.Player => NarrativeBindingIntent.Player,
            NarrativeIdentityKind.ActorIdentity =>
                NarrativeBindingIntent.ExistingActorIdentity,
            _ => NarrativeBindingIntent.Unspecified,
        };
        var alias = CreateAlias(
            document.AuthoringQuestId, member, role, bindingIntent,
            $"{member.DisplayName} Speaker");
        newAliases.Add(alias);
        return new DraftAliasReference(document.AuthoringQuestId, alias.AliasId);
    }

    private static NarrativeBindingSlot CreateAlias(
        AuthoringQuestId questId,
        NarrativeCastMember member,
        NarrativeRole role,
        NarrativeBindingIntent bindingIntent,
        string? aliasName) => new(
            AuthoringAliasId.Create(),
            questId,
            string.IsNullOrWhiteSpace(aliasName)
                ? $"{member.DisplayName} Speaker"
                : aliasName,
            NarrativeBindingTargetKind.Actor,
            bindingIntent,
            [NarrativeAliasPurpose.DialogueSpeaker],
            NarrativeBindingOwnership.DraftOwned,
            member.CastMemberId,
            role.RoleId,
            member.ActorIdentity);

    private IReadOnlyList<NarrativeAuthoringNode> BuildNodes(
        NarrativeAuthoringDocument document,
        GuidedNarrativeFlowRequest request,
        DraftAliasReference speakerAlias,
        DialogueMenuId? menuId)
    {
        var nodes = new List<NarrativeAuthoringNode>();
        var entry = Node(AuthoringNodeKind.DialogueEntry, 0, 0);
        var opening = Node(
            AuthoringNodeKind.NpcResponse, 320, 0,
            request.OpeningResponse, speakerAlias);
        nodes.Add(entry);
        nodes.Add(opening);
        if (menuId is not null)
        {
            nodes.Add(Node(
                AuthoringNodeKind.DialogueMenu,
                640,
                0,
                authoringNodeId: menuId.Value));
        }
        for (var index = 0; index < request.Choices.Count; index++)
        {
            var choice = request.Choices[index];
            var y = index * 180d;
            nodes.Add(Node(
                AuthoringNodeKind.PlayerChoice, 640, y,
                choice.PlayerText));
            if (Normalize(choice.ResponseText) is { } response)
            {
                nodes.Add(Node(
                    AuthoringNodeKind.NpcResponse, 960, y,
                    response, speakerAlias));
            }
        }
        foreach (var destination in request.Choices
            .Where(choice => choice.Destination
                == GuidedChoiceDestinationKind.EnterAnotherMenu
                && document.FindNode(choice.DestinationAuthoringId
                    ?? string.Empty) is null)
            .Select(choice => choice.DestinationAuthoringId)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal))
        {
            nodes.Add(Node(
                AuthoringNodeKind.DialogueMenu,
                1280,
                nodes.Count(value => value.Kind
                    == AuthoringNodeKind.DialogueMenu) * 180,
                authoringNodeId: destination));
        }
        nodes.Add(Node(
            AuthoringNodeKind.Terminal,
            request.Choices.Count == 0 ? 640 : 1280,
            Math.Max(0, request.Choices.Count - 1) * 90d,
            terminalKind: AuthoringTerminalKind.EndDialogue));
        return nodes.AsReadOnly();
    }

    private IReadOnlyList<NarrativeAuthoringConnection> BuildConnections(
        NarrativeAuthoringDocument document,
        GuidedNarrativeFlowRequest request,
        IReadOnlyList<NarrativeAuthoringNode> nodes)
    {
        var connections = new List<NarrativeAuthoringConnection>();
        var entry = nodes[0];
        var opening = nodes[1];
        var terminal = nodes[^1];
        connections.Add(Connection(entry, "start", opening, "flow-in"));
        var choices = nodes.Where(value =>
            value.Kind == AuthoringNodeKind.PlayerChoice).ToArray();
        if (choices.Length == 0)
        {
            connections.Add(Connection(opening, "continue", terminal, "end-flow"));
            return connections.AsReadOnly();
        }

        var menu = nodes.First(value =>
            value.Kind == AuthoringNodeKind.DialogueMenu);
        connections.Add(Connection(
            opening,
            "continue",
            menu,
            "enter-menu",
            ConditionConnectionKind.MenuTransition));

        for (var index = 0; index < choices.Length; index++)
        {
            var choice = choices[index];
            var requestChoice = request.Choices[index];
            var response = nodes.FirstOrDefault(value =>
                value.Kind == AuthoringNodeKind.NpcResponse
                && value.Position.X > choice.Position.X
                && Math.Abs(value.Position.Y - choice.Position.Y) < 0.1);
            if (response is null)
            {
                ConnectDestination(
                    document,
                    nodes,
                    requestChoice,
                    choice,
                    menu,
                    terminal,
                    connections);
            }
            else
            {
                connections.Add(Connection(choice, "selected-path", response, "flow-in"));
                ConnectDestination(
                    document,
                    nodes,
                    requestChoice,
                    response,
                    menu,
                    terminal,
                    connections);
            }
        }
        return connections.AsReadOnly();
    }

    private NarrativeAuthoringNode Node(
        AuthoringNodeKind kind,
        double x,
        double y,
        string? dialogueText = null,
        AuthoringAliasReference? speakerAlias = null,
        AuthoringTerminalKind terminalKind = AuthoringTerminalKind.Unspecified,
        string? authoringNodeId = null) =>
        new(
            authoringNodeId ?? $"draft-node:{Guid.NewGuid():N}", null, kind,
            kind switch
            {
                AuthoringNodeKind.DialogueEntry => "Dialogue Entry",
                AuthoringNodeKind.DialogueMenu => "Dialogue Menu",
                AuthoringNodeKind.NpcResponse => "NPC Response",
                AuthoringNodeKind.PlayerChoice => "Player Choice",
                AuthoringNodeKind.Terminal => "Terminal",
                _ => kind.ToString(),
            },
            new AuthoringPoint(x, y), false, AuthoringChangeState.New, [],
            _pinRegistry.GetPins(kind, false, false),
            dialogueText: dialogueText,
            terminalKind: terminalKind,
            isEditableInDraft: true,
            speakerAliasReference: speakerAlias,
            entryRoles: kind == AuthoringNodeKind.DialogueEntry
                ? DialogueEntryRole.BranchRoot
                : DialogueEntryRole.Unknown);

    private static NarrativeAuthoringConnection Connection(
        NarrativeAuthoringNode source,
        string sourcePin,
        NarrativeAuthoringNode target,
        string targetPin,
        ConditionConnectionKind kind = ConditionConnectionKind.Flow) => new(
            $"draft-connection:{Guid.NewGuid():N}", null,
            source.AuthoringNodeId, sourcePin,
            target.AuthoringNodeId, targetPin,
            null, false, AuthoringChangeState.New, [], kind);

    private static void ConnectDestination(
        NarrativeAuthoringDocument document,
        IReadOnlyList<NarrativeAuthoringNode> plannedNodes,
        GuidedDialogueChoice request,
        NarrativeAuthoringNode source,
        NarrativeAuthoringNode currentMenu,
        NarrativeAuthoringNode terminal,
        ICollection<NarrativeAuthoringConnection> connections)
    {
        var sourcePin = source.Kind == AuthoringNodeKind.PlayerChoice
            ? "selected-path"
            : "continue";
        switch (request.Destination)
        {
            case GuidedChoiceDestinationKind.EndConversation:
                connections.Add(Connection(
                    source, sourcePin, terminal, "end-flow"));
                return;
            case GuidedChoiceDestinationKind.ReturnToMenu:
                connections.Add(Connection(
                    source, sourcePin, currentMenu, "return-to-menu",
                    ConditionConnectionKind.MenuReturn));
                return;
            case GuidedChoiceDestinationKind.EnterAnotherMenu:
            {
                var target = document.FindNode(
                    request.DestinationAuthoringId ?? string.Empty)
                    ?? plannedNodes.FirstOrDefault(node =>
                        node.AuthoringNodeId
                            == request.DestinationAuthoringId);
                if (target?.Kind != AuthoringNodeKind.DialogueMenu)
                {
                    throw new InvalidOperationException(
                        "Choose an existing dialogue menu destination.");
                }
                connections.Add(Connection(
                    source, sourcePin, target, "enter-menu",
                    ConditionConnectionKind.MenuTransition));
                return;
            }
            case GuidedChoiceDestinationKind.ContinueElsewhere:
            {
                var target = document.FindNode(
                    request.DestinationAuthoringId ?? string.Empty)
                    ?? throw new InvalidOperationException(
                        "Choose an existing continuation node.");
                var targetPin = target.Pins.FirstOrDefault(value =>
                    value.Direction == AuthoringPinDirection.Input
                    && value.Semantic == AuthoringPinSemantic.Flow)
                    ?? throw new InvalidOperationException(
                        "The selected continuation has no ordinary flow input.");
                connections.Add(Connection(
                    source, sourcePin, target, targetPin.PinId));
                return;
            }
            case GuidedChoiceDestinationKind.Undecided:
                return;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private static ConversationAvailabilityPredicate BuildAvailability(
        AuthoringQuestId questId,
        ConversationId conversationId,
        GuidedAvailabilityIntent intent) => new(
            AvailabilityPredicateId.Create(),
            questId,
            conversationId,
            intent.Kind,
            intent.TargetAuthoringId,
            intent.StoryBeatState,
            intent.ObjectiveState,
            intent.OutcomeState,
            description: intent.Description);

    private static GuidedAvailabilityIntent ResolveAvailabilityParticipant(
        GuidedAvailabilityIntent intent,
        IReadOnlyDictionary<string, NarrativeCastMemberId> participantIdsByKey)
    {
        if (intent.Kind != AvailabilityPredicateKind.CastMemberPresent
            || intent.TargetAuthoringId is null
            || !participantIdsByKey.TryGetValue(
                intent.TargetAuthoringId,
                out var castMemberId))
        {
            return intent;
        }

        return intent with { TargetAuthoringId = castMemberId.Value };
    }

    private static void ValidateRequest(
        NarrativeAuthoringDocument document,
        GuidedNarrativeFlowRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Title);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OpeningResponse);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PrimarySpeakerKey);
        if (string.IsNullOrWhiteSpace(document.PluginBenchProjectId))
        {
            throw new InvalidOperationException(
                "Guided authoring requires a verified PluginBench project.");
        }
        if (request.Participants.Count == 0
            || request.Participants.All(value => value.Key != request.PrimarySpeakerKey))
        {
            throw new InvalidOperationException(
                "The primary speaker must be included in the conversation participants.");
        }
        if (request.Participants.GroupBy(value => value.Key, StringComparer.Ordinal)
            .Any(group => group.Count() > 1))
        {
            throw new InvalidOperationException("Guided participant keys must be unique.");
        }
        if (request.Choices.Any(value =>
            string.IsNullOrWhiteSpace(value.PlayerText)))
        {
            throw new InvalidOperationException("Player choices require visible text.");
        }
        if (request.Placement.Kind is DialoguePlacementKind.BeforeBeat
                or DialoguePlacementKind.DuringBeat
                or DialoguePlacementKind.AfterBeat
            && request.Placement.StoryBeatId is null)
        {
            throw new InvalidOperationException(
                "This placement requires an authored story beat.");
        }
        if (request.Occurrence == DialogueOccurrence.OncePerBeat
            && request.OccurrenceStoryBeatId is null)
        {
            throw new InvalidOperationException(
                "Once-per-beat occurrence requires an authored story beat.");
        }
        if (request.Occurrence == DialogueOccurrence.RepeatableAfterNarrativeReset
            && string.IsNullOrWhiteSpace(request.ResetDescription))
        {
            throw new InvalidOperationException(
                "Repeat-after-reset occurrence requires a narrative reset description.");
        }
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
