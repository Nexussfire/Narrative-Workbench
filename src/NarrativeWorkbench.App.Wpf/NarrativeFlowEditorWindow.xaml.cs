using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf;

public partial class NarrativeFlowEditorWindow : Window
{
    private readonly IAuthoringSession _session;
    private readonly NarrativeFlowAuthoringService _editor = new();
    private readonly NarrativeFlowEditorSettingsStore _settingsStore;
    private bool _loading;

    public NarrativeFlowEditorWindow(
        IAuthoringSession session,
        NarrativeFlowEditorSettingsStore? settingsStore = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _settingsStore = settingsStore ?? new NarrativeFlowEditorSettingsStore();
        InitializeComponent();

        PlacementBox.ItemsSource = NarrativeFlowDisplayText.Placements;
        NecessityBox.ItemsSource = NarrativeFlowDisplayText.Necessities;
        OccurrenceBox.ItemsSource = NarrativeFlowDisplayText.Occurrences;
        AvailabilityMatchBox.ItemsSource = NarrativeFlowDisplayText.AvailabilityMatches;
        PredicateKindBox.ItemsSource = NarrativeFlowDisplayText.PredicateKinds;
        SatisfactionKindBox.ItemsSource = NarrativeFlowDisplayText.SatisfactionKinds;
        EffectKindBox.ItemsSource = NarrativeFlowDisplayText.EffectKinds;
        EffectTargetKindBox.ItemsSource = NarrativeFlowDisplayText.EffectTargetKinds;
        TerminalKindBox.ItemsSource = NarrativeFlowDisplayText.TerminalKinds;
        ChoiceReofferPolicyBox.ItemsSource = DialogueChoiceReofferOption.All;
        ChoiceAvailabilityMatchBox.ItemsSource = NarrativeFlowDisplayText.AvailabilityMatches;

        ConversationGuideExpander.IsExpanded = _settingsStore.Load().IsGuideExpanded;
        Closed += (_, _) => SaveGuidePreference();

        TitleBox.TextChanged += Input_Changed;
        PredicateTargetBox.TextChanged += Input_Changed;
        PredicateDescriptionBox.TextChanged += Input_Changed;
        SatisfactionTargetBox.TextChanged += Input_Changed;
        EffectTargetBox.TextChanged += Input_Changed;
        ActionBox.TextChanged += Input_Changed;
        SceneBox.TextChanged += Input_Changed;
        ResetDescriptionBox.TextChanged += Input_Changed;
        PlacementStoryBeatBox.SelectionChanged += Input_SelectionChanged;
        OccurrenceStoryBeatBox.SelectionChanged += Input_SelectionChanged;

        Reload();
    }

    private AuthoringConversation? Selected => ConversationList.SelectedItem as AuthoringConversation;

    private void Reload(ConversationId? select = null)
    {
        _loading = true;
        try
        {
            ConversationList.ItemsSource = null;
            ConversationList.ItemsSource = _session.Document.NarrativeFlow.Conversations;
            ConversationList.SelectedItem = select is null
                ? _session.Document.NarrativeFlow.Conversations.FirstOrDefault()
                : _session.Document.NarrativeFlow.Conversations.FirstOrDefault(value => value.ConversationId == select);
            LoadSelected();
        }
        finally
        {
            _loading = false;
        }
        UpdatePresentation();
    }

    private void ConversationList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        LoadSelected();
        UpdatePresentation();
    }

    private void LoadSelected()
    {
        _loading = true;
        try
        {
            if (Selected is not { } value)
            {
                TitleBox.Text = string.Empty;
                AuthorNoteBox.Text = string.Empty;
                CustomPlacementDescriptionBox.Text = string.Empty;
                ResetDescriptionBox.Text = string.Empty;
                PredicateList.ItemsSource = null;
                SatisfactionList.ItemsSource = null;
                EffectList.ItemsSource = null;
                NodeMembershipList.ItemsSource = null;
                UngroupedNodeBox.ItemsSource = null;
                DialogueMenuList.ItemsSource = null;
                DialogueMenuChoiceList.ItemsSource = null;
                AvailablePlayerChoiceBox.ItemsSource = null;
                PlacementStoryBeatBox.ItemsSource = null;
                OccurrenceStoryBeatBox.ItemsSource = null;
                return;
            }

            TitleBox.Text = value.Title;
            PlacementBox.SelectedValue = value.Placement.Kind;
            NecessityBox.SelectedValue = value.Necessity;
            OccurrenceBox.SelectedValue = value.Occurrence;
            AvailabilityMatchBox.SelectedValue = value.AvailabilityMatch;
            AuthorNoteBox.Text = value.AuthorNote ?? string.Empty;
            var context = NarrativeFlowConversationContext.From(value);
            CustomPlacementDescriptionBox.Text = context.CustomPlacementDescription ?? string.Empty;
            ResetDescriptionBox.Text = context.ResetDescription ?? string.Empty;

            PopulateStoryBeatChoices(value);
            PlacementStoryBeatBox.SelectedValue = value.Placement.StoryBeatId;
            OccurrenceStoryBeatBox.SelectedValue = value.OccurrenceStoryBeatId;

            PredicateList.ItemsSource = _session.Document.NarrativeFlow.AvailabilityPredicates
                .Where(item => item.ConversationId == value.ConversationId).ToArray();
            SatisfactionList.ItemsSource = value.Satisfaction;
            EffectList.ItemsSource = _session.Document.NarrativeFlow.DialogueEffects
                .Where(item => item.ConversationId == value.ConversationId).ToArray();
            NodeMembershipList.ItemsSource = value.OrderedNodeIds
                .Select(_session.Document.FindNode).Where(node => node is not null).ToArray();
            var grouped = _session.Document.NarrativeFlow.Conversations
                .SelectMany(item => item.OrderedNodeIds).ToHashSet(StringComparer.Ordinal);
            UngroupedNodeBox.ItemsSource = _session.Document.Nodes
                .Where(node => !grouped.Contains(node.AuthoringNodeId)).ToArray();
            NodeMembershipList.SelectedItem = NodeMembershipList.Items.Cast<NarrativeAuthoringNode>().FirstOrDefault();

            var menus = _session.Document.NarrativeFlow.DialogueMenus
                .Where(menu => menu.ConversationId == value.ConversationId)
                .Select(menu => new DialogueMenuListItem(menu,
                    _session.Document.FindNode(menu.MenuNodeId)?.DisplayTitle
                        ?? "Dialogue Menu"))
                .ToArray();
            DialogueMenuList.ItemsSource = menus;
            DialogueMenuList.SelectedItem = menus.FirstOrDefault();
            OtherDialogueMenuBox.ItemsSource = menus;
            LoadSelectedMenu();

            EnsureDefaultSelections();
        }
        finally
        {
            _loading = false;
        }
    }

    private void PopulateStoryBeatChoices(AuthoringConversation conversation)
    {
        var choices = _session.Document.StoryBeats
            .OrderBy(value => value.PresentationOrder)
            .ThenBy(value => value.Title, StringComparer.Ordinal)
            .Select(value => new NarrativeFlowStoryBeatChoice(
                value.StoryBeatId,
                $"{value.Title} ({value.StoryBeatId.Value})"))
            .ToList();
        AddMissingStoryBeat(choices, conversation.Placement.StoryBeatId);
        AddMissingStoryBeat(choices, conversation.OccurrenceStoryBeatId);
        PlacementStoryBeatBox.ItemsSource = choices;
        OccurrenceStoryBeatBox.ItemsSource = choices;
    }

    private static void AddMissingStoryBeat(
        ICollection<NarrativeFlowStoryBeatChoice> choices,
        StoryBeatId? storyBeatId)
    {
        if (storyBeatId is null || choices.Any(value => value.StoryBeatId == storyBeatId)) return;
        choices.Add(new NarrativeFlowStoryBeatChoice(
            storyBeatId,
            $"[Missing story beat] {storyBeatId.Value}"));
    }

    private void EnsureDefaultSelections()
    {
        PlacementBox.SelectedValue ??= DialoguePlacementKind.CustomOrUndecided;
        NecessityBox.SelectedValue ??= DialogueNecessity.Optional;
        OccurrenceBox.SelectedValue ??= DialogueOccurrence.Unspecified;
        AvailabilityMatchBox.SelectedValue ??= AvailabilityMatchKind.AllOf;
        PredicateKindBox.SelectedValue ??= AvailabilityPredicateKind.NarrativeRequirement;
        SatisfactionKindBox.SelectedValue ??= ConversationSatisfactionKind.CompletionNodeReached;
        EffectKindBox.SelectedValue ??= DialogueEffectKind.SatisfyRequirement;
        EffectTargetKindBox.SelectedValue ??= DialogueEffectTargetKind.NarrativeRequirement;
        TerminalKindBox.SelectedValue ??= AuthoringTerminalKind.Unspecified;
        ChoiceReofferPolicyBox.SelectedValue ??=
            DialogueChoiceReofferPolicy.Unspecified;
        ChoiceAvailabilityMatchBox.SelectedValue ??=
            AvailabilityMatchKind.AllOf;
        RefreshPredicateStates();
    }

    private void UpdatePresentation()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            EnsureDefaultSelections();
            UpdateChoiceDescriptions();
            UpdateContextFields();
            UpdatePredicateGuidance();
            UpdateEffectGuidance();
        }
        finally
        {
            _loading = false;
        }
        UpdateNextStep();
        UpdateControlState();
    }

    private void UpdateChoiceDescriptions()
    {
        ApplyChoiceDescription(PlacementBox, PlacementDescriptionText);
        ApplyChoiceDescription(NecessityBox, NecessityDescriptionText);
        ApplyChoiceDescription(OccurrenceBox, OccurrenceDescriptionText);
        ApplyChoiceDescription(AvailabilityMatchBox, AvailabilityMatchDescriptionText);
        ApplyChoiceDescription(SatisfactionKindBox, SatisfactionDescriptionText);
        ApplyChoiceDescription(TerminalKindBox, TerminalDescriptionText);
        ApplyChoiceDescription(PredicateStateBox, PredicateStateDescriptionText);
    }

    private void UpdateContextFields()
    {
        var context = NarrativeFlowContextPresentation.For(
            SelectedValue(PlacementBox, DialoguePlacementKind.CustomOrUndecided),
            SelectedValue(OccurrenceBox, DialogueOccurrence.Unspecified));
        PlacementStoryBeatPanel.Visibility = Visible(context.ShowPlacementStoryBeat);
        CustomPlacementPanel.Visibility = Visible(context.ShowCustomPlacement);
        OccurrenceStoryBeatPanel.Visibility = Visible(context.ShowOccurrenceStoryBeat);
        ResetDescriptionPanel.Visibility = Visible(context.ShowResetDescription);
    }

    private void UpdatePredicateGuidance()
    {
        var kind = SelectedValue(PredicateKindBox, AvailabilityPredicateKind.NarrativeRequirement);
        ApplyChoiceDescription(PredicateKindBox, PredicateKindDescriptionText);
        PredicateTargetHelpText.Text = kind switch
        {
            AvailabilityPredicateKind.StoryBeatState => "Target: stable StoryBeatId. Then select the required beat state.",
            AvailabilityPredicateKind.ObjectiveState => "Target: stable ObjectiveId. Then select the required objective state.",
            AvailabilityPredicateKind.OutcomeState => "Target: stable OutcomeId. Then select the required outcome state.",
            AvailabilityPredicateKind.CastMemberPresent => "Target: stable NarrativeCastMemberId; this does not imply a Skyrim alias.",
            AvailabilityPredicateKind.RolePresent => "Target: stable NarrativeRoleId; this describes a role, not the actor who may fill it.",
            AvailabilityPredicateKind.PriorConversationSatisfied => "Target: stable ConversationId from this authoring document.",
            AvailabilityPredicateKind.DialogueChoiceSelected => "Target: stable AuthoringNodeId for a Player Choice node.",
            AvailabilityPredicateKind.AuthoredConditionNode => "Target: stable AuthoringNodeId for an authored Condition node.",
            AvailabilityPredicateKind.AdapterCapability => "Imported adapter capability predicates require adapter evidence not authored by this manual editor.",
            AvailabilityPredicateKind.ImportedSourceEvidence => "Imported source evidence predicates require an immutable source identity not authored by this manual editor.",
            AvailabilityPredicateKind.UnresolvedIntent => "Describe the unresolved intent. No engine behavior will be invented.",
            _ => "Target: stable NarrativeRequirementId from this authoring document.",
        };
        PredicateTargetBox.ToolTip = PredicateTargetHelpText.Text;
        AutomationProperties.SetHelpText(PredicateTargetBox, PredicateTargetHelpText.Text);
    }

    private void RefreshPredicateStates()
    {
        var selected = PredicateStateBox.SelectedValue as string;
        var choices = NarrativeFlowDisplayText.PredicateStates(
            SelectedValue(PredicateKindBox, AvailabilityPredicateKind.NarrativeRequirement));
        PredicateStateBox.ItemsSource = choices;
        PredicateStateBox.SelectedValue = selected is not null
            && choices.Any(value => value.Value == selected)
                ? selected
                : choices.FirstOrDefault()?.Value;
        PredicateStateBox.Visibility = choices.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        PredicateStateDescriptionText.Visibility = PredicateStateBox.Visibility;
    }

    private void UpdateEffectGuidance()
    {
        ApplyChoiceDescription(EffectKindBox, EffectDescriptionText);
        var effectKind = SelectedValue(EffectKindBox, DialogueEffectKind.SatisfyRequirement);
        var requiredTarget = RequiredTarget(effectKind);
        if (SelectedValue(EffectTargetKindBox, requiredTarget) != requiredTarget)
            EffectTargetKindBox.SelectedValue = requiredTarget;
        ApplyChoiceDescription(EffectTargetKindBox, EffectTargetDescriptionText);
        EffectTargetBox.ToolTip = EffectTargetDescriptionText.Text;
        AutomationProperties.SetHelpText(EffectTargetBox, EffectTargetDescriptionText.Text);
    }

    private void UpdateNextStep()
    {
        var groupedIds = _session.Document.NarrativeFlow.Conversations
            .SelectMany(value => value.OrderedNodeIds)
            .ToHashSet(StringComparer.Ordinal);
        var step = NarrativeFlowDisplayText.NextStep(
            Selected is not null,
            _session.Document.Nodes.Count,
            Selected?.OrderedNodeIds.Count ?? 0,
            _session.Document.Nodes.Count(value => !groupedIds.Contains(value.AuthoringNodeId)));
        NextStepText.Text = step.Message;
    }

    private void UpdateControlState()
    {
        var conversation = Selected;
        var hasConversation = conversation is not null;
        var conversationIndex = conversation is null ? -1 : _session.Document.NarrativeFlow.Conversations.IndexOf(conversation);
        ConversationEmptyText.Visibility = Visible(_session.Document.NarrativeFlow.Conversations.Count == 0);
        ConversationDetailsPanel.IsEnabled = hasConversation;
        MoveConversationUpButton.IsEnabled = conversationIndex > 0;
        MoveConversationDownButton.IsEnabled = conversationIndex >= 0
            && conversationIndex < _session.Document.NarrativeFlow.Conversations.Count - 1;
        DeleteConversationButton.IsEnabled = hasConversation;

        var node = NodeMembershipList.SelectedItem as NarrativeAuthoringNode;
        var nodeIndex = node is null || conversation is null ? -1 : conversation.OrderedNodeIds.IndexOf(node.AuthoringNodeId);
        NodeMembershipEmptyText.Visibility = Visible(conversation?.OrderedNodeIds.Count is null or 0);
        MoveNodeUpButton.IsEnabled = nodeIndex > 0;
        MoveNodeDownButton.IsEnabled = nodeIndex >= 0 && nodeIndex < (conversation?.OrderedNodeIds.Count ?? 0) - 1;
        RemoveNodeMembershipButton.IsEnabled = node is not null;
        AddNodeMembershipButton.IsEnabled = hasConversation && UngroupedNodeBox.SelectedItem is NarrativeAuthoringNode;
        SaveNodeButton.IsEnabled = node is not null;

        var menu = SelectedMenu?.Menu;
        var menuChoice = SelectedMenuChoice?.Choice;
        NewDialogueMenuButton.IsEnabled = hasConversation;
        DeleteDialogueMenuButton.IsEnabled = menu is not null;
        NewDialogueMenuChoiceButton.IsEnabled = menu is not null;
        AddDialogueMenuChoiceButton.IsEnabled = menu is not null
            && AvailablePlayerChoiceBox.SelectedItem is DialogueChoiceNodeItem;
        var choiceIndex = menuChoice is null || menu is null ? -1
            : menu.Choices.IndexOf(menuChoice);
        MoveDialogueMenuChoiceUpButton.IsEnabled = choiceIndex > 0;
        MoveDialogueMenuChoiceDownButton.IsEnabled = choiceIndex >= 0
            && choiceIndex < (menu?.Choices.Count ?? 0) - 1;
        RemoveDialogueMenuChoiceButton.IsEnabled = menuChoice is not null;
        SaveDialogueMenuChoiceButton.IsEnabled = menuChoice is not null;
        ReturnDialogueMenuChoiceButton.IsEnabled = menuChoice is not null;
        TransitionDialogueMenuChoiceButton.IsEnabled = menuChoice is not null
            && OtherDialogueMenuBox.SelectedItem is DialogueMenuListItem target
            && target.Menu.MenuId != menu?.MenuId;
        EndDialogueMenuChoiceButton.IsEnabled = menuChoice is not null;

        var placement = SelectedValue(PlacementBox, DialoguePlacementKind.CustomOrUndecided);
        var occurrence = SelectedValue(OccurrenceBox, DialogueOccurrence.Unspecified);
        var placementReady = placement is not (DialoguePlacementKind.BeforeBeat
            or DialoguePlacementKind.DuringBeat or DialoguePlacementKind.AfterBeat)
            || PlacementStoryBeatBox.SelectedValue is StoryBeatId;
        var occurrenceReady = occurrence switch
        {
            DialogueOccurrence.OncePerBeat => OccurrenceStoryBeatBox.SelectedValue is StoryBeatId,
            DialogueOccurrence.RepeatableAfterNarrativeReset => !string.IsNullOrWhiteSpace(ResetDescriptionBox.Text),
            _ => true,
        };
        SaveConversationButton.IsEnabled = hasConversation
            && !string.IsNullOrWhiteSpace(TitleBox.Text)
            && placementReady && occurrenceReady;

        var predicateKind = SelectedValue(PredicateKindBox, AvailabilityPredicateKind.NarrativeRequirement);
        var predicateNeedsState = predicateKind is AvailabilityPredicateKind.StoryBeatState
            or AvailabilityPredicateKind.ObjectiveState or AvailabilityPredicateKind.OutcomeState;
        var predicateReady = predicateKind switch
        {
            AvailabilityPredicateKind.UnresolvedIntent => !string.IsNullOrWhiteSpace(PredicateDescriptionBox.Text),
            AvailabilityPredicateKind.AdapterCapability or AvailabilityPredicateKind.ImportedSourceEvidence => false,
            _ => !string.IsNullOrWhiteSpace(PredicateTargetBox.Text)
                && (!predicateNeedsState || PredicateStateBox.SelectedValue is string),
        };
        AddPredicateButton.IsEnabled = hasConversation && predicateReady;
        RemovePredicateButton.IsEnabled = PredicateList.SelectedItem is ConversationAvailabilityPredicate;
        AddSatisfactionButton.IsEnabled = hasConversation && !string.IsNullOrWhiteSpace(SatisfactionTargetBox.Text);
        RemoveSatisfactionButton.IsEnabled = SatisfactionList.SelectedItem is ConversationSatisfaction;
        AddEffectButton.IsEnabled = hasConversation && !string.IsNullOrWhiteSpace(EffectTargetBox.Text);
        RemoveEffectButton.IsEnabled = EffectList.SelectedItem is DialogueEffect;
        AddActionButton.IsEnabled = hasConversation && !string.IsNullOrWhiteSpace(ActionBox.Text);
        AddSceneButton.IsEnabled = hasConversation && !string.IsNullOrWhiteSpace(SceneBox.Text);
    }

    private void NewConversation_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        var conversation = new AuthoringConversation(
            ConversationId.Create(), _session.Document.AuthoringQuestId,
            $"Conversation {_session.Document.NarrativeFlow.Conversations.Count + 1}",
            new DialoguePlacement(DialoguePlacementKind.CustomOrUndecided),
            order: _session.Document.NarrativeFlow.Conversations.Count * 10);
        _session.EditNarrativeFlow(document => _editor.AddConversation(document, conversation));
        Reload(conversation.ConversationId);
    });

    private DialogueMenuListItem? SelectedMenu =>
        DialogueMenuList.SelectedItem as DialogueMenuListItem;

    private DialogueMenuChoiceListItem? SelectedMenuChoice =>
        DialogueMenuChoiceList.SelectedItem as DialogueMenuChoiceListItem;

    private void DialogueMenuList_SelectionChanged(
        object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        LoadSelectedMenu();
        UpdatePresentation();
    }

    private void DialogueMenuChoiceList_SelectionChanged(
        object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        LoadSelectedMenuChoice();
        UpdatePresentation();
    }

    private void LoadSelectedMenu()
    {
        var wasLoading = _loading;
        _loading = true;
        try
        {
            var menu = SelectedMenu?.Menu;
            DialogueMenuEvidenceText.Text = menu is null
                ? "Create a menu to define an ordered player-choice stack."
                : menu.OrderBasis switch
                {
                    DialogueMenuOrderBasis.AuthorDefined =>
                        "Choice order is author-defined.",
                    DialogueMenuOrderBasis.ImportedProven =>
                        "Choice order is proven by source evidence.",
                    _ => "Order not proven by source; this is deterministic display order only.",
                };
            var items = menu?.Choices.Select((choice, index) =>
                new DialogueMenuChoiceListItem(
                    choice,
                    $"{index + 1}. {_session.Document.FindNode(choice.ChoiceNodeId)?.DisplayTitle ?? choice.ChoiceNodeId}"))
                .ToArray() ?? [];
            DialogueMenuChoiceList.ItemsSource = items;
            DialogueMenuChoiceList.SelectedItem = items.FirstOrDefault();
            var owned = _session.Document.NarrativeFlow.DialogueMenus
                .SelectMany(value => value.Choices)
                .Select(value => value.ChoiceNodeId)
                .ToHashSet(StringComparer.Ordinal);
            AvailablePlayerChoiceBox.ItemsSource = Selected is null
                ? []
                : Selected.OrderedNodeIds
                    .Select(_session.Document.FindNode)
                    .Where(node => node?.Kind == AuthoringNodeKind.PlayerChoice
                        && !owned.Contains(node.AuthoringNodeId))
                    .Select(node => new DialogueChoiceNodeItem(
                        node!, node!.DisplayTitle))
                    .ToArray();
            LoadSelectedMenuChoice();
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    private void LoadSelectedMenuChoice()
    {
        var choice = SelectedMenuChoice?.Choice;
        ChoiceReofferPolicyBox.SelectedValue = choice?.ReofferPolicy
            ?? DialogueChoiceReofferPolicy.Unspecified;
        ChoiceAvailabilityMatchBox.SelectedValue = choice?.AvailabilityMatch
            ?? AvailabilityMatchKind.AllOf;
        ChoiceAvailabilityPredicateList.ItemsSource = Selected is null
            ? []
            : _session.Document.NarrativeFlow.AvailabilityPredicates
                .Where(value => value.ConversationId == Selected.ConversationId)
                .ToArray();
        ChoiceAvailabilityPredicateList.SelectedItems.Clear();
        if (choice is not null)
        {
            foreach (var predicate in ChoiceAvailabilityPredicateList.Items
                .Cast<ConversationAvailabilityPredicate>()
                .Where(value => choice.AvailabilityPredicateIds.Contains(
                    value.PredicateId)))
            {
                ChoiceAvailabilityPredicateList.SelectedItems.Add(predicate);
            }
        }
        ChoiceResetTriggerBox.Text = choice?.ResetTriggerId?.Value
            ?? string.Empty;
        ChoicePathSummaryText.Text = choice is null
            ? "Select a choice to inspect its graph path."
            : DescribeChoicePath(choice.ChoiceNodeId);
    }

    private string DescribeChoicePath(string choiceNodeId)
    {
        var paths = _session.Document.Connections
            .Where(connection => connection.SourceNodeId == choiceNodeId
                && connection.Kind != ConditionConnectionKind.Gate)
            .Select(connection => $"{connection.Kind}: "
                + (_session.Document.FindNode(connection.TargetNodeId)?.DisplayTitle
                    ?? connection.TargetNodeId))
            .ToArray();
        return paths.Length == 0
            ? "Path undecided. No outgoing graph relationship exists."
            : string.Join("; ", paths);
    }

    private void NewDialogueMenu_Click(object sender, RoutedEventArgs e) =>
        TryEdit(() =>
        {
            if (Selected is not { } conversation) return;
            var menu = _session.CreateDialogueMenu(
                conversation.ConversationId,
                new AuthoringPoint(320, 120 + conversation.OrderedNodeIds.Count * 20));
            Reload(conversation.ConversationId);
            DialogueMenuList.SelectedItem = DialogueMenuList.Items
                .Cast<DialogueMenuListItem>()
                .FirstOrDefault(value => value.Menu.MenuId == menu.MenuId);
        });

    private void DeleteDialogueMenu_Click(object sender, RoutedEventArgs e) =>
        TryEdit(() =>
        {
            if (Selected is not { } conversation || SelectedMenu is not { } item) return;
            _session.DeleteDraftNode(item.Menu.MenuNodeId);
            Reload(conversation.ConversationId);
        });

    private void NewDialogueMenuChoice_Click(object sender, RoutedEventArgs e) =>
        TryEdit(() =>
        {
            if (Selected is not { } conversation || SelectedMenu is not { } item) return;
            var node = _session.CreateDialogueMenuChoice(
                item.Menu.MenuId,
                new AuthoringPoint(520, 140 + item.Menu.Choices.Count * 90));
            Reload(conversation.ConversationId);
            SelectMenuAndChoice(item.Menu.MenuId, node.AuthoringNodeId);
        });

    private void AddDialogueMenuChoice_Click(object sender, RoutedEventArgs e) =>
        TryEdit(() =>
        {
            if (Selected is not { } conversation
                || SelectedMenu is not { } menu
                || AvailablePlayerChoiceBox.SelectedItem is not DialogueChoiceNodeItem node) return;
            _session.EditNarrativeFlow(document => _editor.AddChoiceToMenu(
                document, menu.Menu.MenuId,
                new AuthoringDialogueMenuChoice(node.Node.AuthoringNodeId)));
            Reload(conversation.ConversationId);
            SelectMenuAndChoice(menu.Menu.MenuId, node.Node.AuthoringNodeId);
        });

    private void MoveDialogueMenuChoiceUp_Click(object sender, RoutedEventArgs e) =>
        MoveSelectedMenuChoice(-1);

    private void MoveDialogueMenuChoiceDown_Click(object sender, RoutedEventArgs e) =>
        MoveSelectedMenuChoice(1);

    private void MoveSelectedMenuChoice(int delta) => TryEdit(() =>
    {
        if (Selected is not { } conversation || SelectedMenu is not { } menu
            || SelectedMenuChoice is not { } choice) return;
        var index = menu.Menu.Choices.IndexOf(choice.Choice);
        _session.EditNarrativeFlow(document => _editor.MoveMenuChoice(
            document.NarrativeFlow, menu.Menu.MenuId,
            choice.Choice.ChoiceNodeId, index + delta));
        Reload(conversation.ConversationId);
        SelectMenuAndChoice(menu.Menu.MenuId, choice.Choice.ChoiceNodeId);
    });

    private void RemoveDialogueMenuChoice_Click(object sender, RoutedEventArgs e) =>
        TryEdit(() =>
        {
            if (Selected is not { } conversation || SelectedMenu is not { } menu
                || SelectedMenuChoice is not { } choice) return;
            _session.EditNarrativeFlow(document => _editor.RemoveChoiceFromMenu(
                document.NarrativeFlow, menu.Menu.MenuId,
                choice.Choice.ChoiceNodeId));
            Reload(conversation.ConversationId);
        });

    private void SaveDialogueMenuChoice_Click(object sender, RoutedEventArgs e) =>
        TryEdit(() =>
        {
            if (Selected is not { } conversation || SelectedMenu is not { } menu
                || SelectedMenuChoice is not { } selected) return;
            var policy = SelectedValue(ChoiceReofferPolicyBox,
                DialogueChoiceReofferPolicy.Unspecified);
            var reset = string.IsNullOrWhiteSpace(ChoiceResetTriggerBox.Text)
                ? null : new ResetTriggerId(ChoiceResetTriggerBox.Text.Trim());
            var replacementChoice = new AuthoringDialogueMenuChoice(
                selected.Choice.ChoiceNodeId, policy,
                SelectedValue(ChoiceAvailabilityMatchBox,
                    AvailabilityMatchKind.AllOf),
                ChoiceAvailabilityPredicateList.SelectedItems
                    .Cast<ConversationAvailabilityPredicate>()
                    .Select(value => value.PredicateId),
                reset, selected.Choice.AuthorNote);
            var replacement = new AuthoringDialogueMenu(
                menu.Menu.MenuId, menu.Menu.OwningQuestId,
                menu.Menu.ConversationId,
                menu.Menu.Choices.Select(choice =>
                    choice.ChoiceNodeId == replacementChoice.ChoiceNodeId
                        ? replacementChoice : choice),
                menu.Menu.OrderBasis, menu.Menu.AuthorNote, menu.Menu.Order);
            _session.EditNarrativeFlow(document =>
                _editor.ReplaceMenu(document, replacement));
            Reload(conversation.ConversationId);
            SelectMenuAndChoice(menu.Menu.MenuId, replacementChoice.ChoiceNodeId);
        });

    private void ReturnDialogueMenuChoice_Click(object sender, RoutedEventArgs e) =>
        CreateChoiceDestination(returnToMenu: true);

    private void EndDialogueMenuChoice_Click(object sender, RoutedEventArgs e) =>
        CreateChoiceDestination(returnToMenu: false);

    private void TransitionDialogueMenuChoice_Click(object sender, RoutedEventArgs e) =>
        TryEdit(() =>
        {
            if (Selected is not { } conversation || SelectedMenu is not { } sourceMenu
                || SelectedMenuChoice is not { } choice
                || OtherDialogueMenuBox.SelectedItem is not DialogueMenuListItem target) return;
            if (_session.Document.Connections.Any(connection =>
                connection.SourceNodeId == choice.Choice.ChoiceNodeId
                && connection.Kind != ConditionConnectionKind.Gate))
                throw new InvalidOperationException(
                    "This choice already has a path. Remove it in Narrative Graph before replacing it.");
            _session.CreateConnection(choice.Choice.ChoiceNodeId,
                "selected-path", target.Menu.MenuNodeId, "enter-menu");
            Reload(conversation.ConversationId);
            SelectMenuAndChoice(sourceMenu.Menu.MenuId,
                choice.Choice.ChoiceNodeId);
        });

    private void CreateChoiceDestination(bool returnToMenu) => TryEdit(() =>
    {
        if (Selected is not { } conversation || SelectedMenu is not { } menu
            || SelectedMenuChoice is not { } choice) return;
        if (_session.Document.Connections.Any(connection =>
            connection.SourceNodeId == choice.Choice.ChoiceNodeId
            && connection.Kind != ConditionConnectionKind.Gate))
            throw new InvalidOperationException(
                "This choice already has a path. Remove it in Narrative Graph before replacing it.");
        if (returnToMenu)
        {
            _session.CreateConnection(choice.Choice.ChoiceNodeId,
                "selected-path", menu.Menu.MenuNodeId, "return-to-menu");
        }
        else
        {
            _session.BeginBatch();
            try
            {
                var terminal = _session.CreateConversationNode(
                    conversation.ConversationId, AuthoringNodeKind.Terminal,
                    new AuthoringPoint(760, 140 + menu.Menu.Choices.Count * 90));
                _session.CreateConnection(choice.Choice.ChoiceNodeId,
                    "selected-path", terminal.AuthoringNodeId, "end-flow");
                _session.CommitBatch();
            }
            catch
            {
                _session.CancelBatch();
                throw;
            }
        }
        Reload(conversation.ConversationId);
        SelectMenuAndChoice(menu.Menu.MenuId, choice.Choice.ChoiceNodeId);
    });

    private void SelectMenuAndChoice(DialogueMenuId menuId, string choiceId)
    {
        DialogueMenuList.SelectedItem = DialogueMenuList.Items
            .Cast<DialogueMenuListItem>()
            .FirstOrDefault(value => value.Menu.MenuId == menuId);
        DialogueMenuChoiceList.SelectedItem = DialogueMenuChoiceList.Items
            .Cast<DialogueMenuChoiceListItem>()
            .FirstOrDefault(value => value.Choice.ChoiceNodeId == choiceId);
    }

    private void SaveConversation_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } existing) return;
        if (string.IsNullOrWhiteSpace(TitleBox.Text))
            throw new InvalidOperationException("Conversation title is required.");
        var placementKind = SelectedValue(PlacementBox, DialoguePlacementKind.CustomOrUndecided);
        var occurrence = SelectedValue(OccurrenceBox, DialogueOccurrence.Unspecified);
        var context = new NarrativeFlowConversationContext(
            placementKind,
            PlacementStoryBeatBox.SelectedValue as StoryBeatId,
            OptionalText(CustomPlacementDescriptionBox.Text),
            occurrence,
            OccurrenceStoryBeatBox.SelectedValue as StoryBeatId,
            OptionalText(ResetDescriptionBox.Text));
        var replacement = Copy(existing,
            title: TitleBox.Text.Trim(), placement: context.ToPlacement(),
            necessity: SelectedValue(NecessityBox, DialogueNecessity.Optional),
            occurrence: occurrence,
            availabilityMatch: SelectedValue(AvailabilityMatchBox, AvailabilityMatchKind.AllOf),
            occurrenceStoryBeatId: context.ApplicableOccurrenceStoryBeatId,
            unresolvedResetDescription: context.ApplicableResetDescription,
            authorNote: AuthorNoteBox.Text);
        _session.EditNarrativeFlow(document => _editor.ReplaceConversation(document, replacement));
        Reload(existing.ConversationId);
    });

    private void DeleteConversation_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } value) return;
        if (MessageBox.Show(this,
            "Remove this authored conversation? Its dialogue nodes remain recoverable as ungrouped draft nodes.",
            "Remove Conversation", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _session.EditNarrativeFlow(document => _editor.RemoveConversation(document, value.ConversationId));
        Reload();
    });

    private void MoveUp_Click(object sender, RoutedEventArgs e) => Move(-1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => Move(1);
    private void Move(int delta) => TryEdit(() =>
    {
        if (Selected is not { } value) return;
        var index = _session.Document.NarrativeFlow.Conversations.IndexOf(value);
        _session.EditNarrativeFlow(document => _editor.MoveConversation(document, value.ConversationId, index + delta));
        Reload(value.ConversationId);
    });

    private void AddPredicate_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation) return;
        var kind = SelectedValue(PredicateKindBox, AvailabilityPredicateKind.UnresolvedIntent);
        var predicate = new ConversationAvailabilityPredicate(
            AvailabilityPredicateId.Create(), _session.Document.AuthoringQuestId,
            conversation.ConversationId,
            kind,
            PredicateTargetBox.Text,
            kind == AvailabilityPredicateKind.StoryBeatState
                ? Parse<StoryBeatPredicateState>(PredicateStateBox.SelectedValue) : null,
            kind == AvailabilityPredicateKind.ObjectiveState
                ? Parse<ObjectivePredicateState>(PredicateStateBox.SelectedValue) : null,
            kind == AvailabilityPredicateKind.OutcomeState
                ? Parse<OutcomePredicateState>(PredicateStateBox.SelectedValue) : null,
            description: PredicateDescriptionBox.Text);
        _session.EditNarrativeFlow(document => _editor.UpsertPredicate(document, predicate));
        Reload(conversation.ConversationId);
    });

    private void AddNodeMembership_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation || UngroupedNodeBox.SelectedItem is not NarrativeAuthoringNode node) return;
        _session.EditNarrativeFlow(document => _editor.AddNodeMembership(
            document, conversation.ConversationId, node.AuthoringNodeId));
        Reload(conversation.ConversationId);
    });

    private void NodeMembershipList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NodeMembershipList.SelectedItem is not NarrativeAuthoringNode node)
        {
            NodeTitleBox.Text = string.Empty;
            NodeDialogueBox.Text = string.Empty;
            NodeNoteBox.Text = string.Empty;
            TerminalKindBox.SelectedValue = AuthoringTerminalKind.Unspecified;
            if (!_loading) UpdatePresentation();
            return;
        }
        NodeTitleBox.Text = node.TitleOverride ?? node.Title;
        NodeDialogueBox.Text = node.DialogueText ?? string.Empty;
        NodeNoteBox.Text = node.AuthorNote ?? string.Empty;
        TerminalKindBox.SelectedValue = node.TerminalKind;
        if (!_loading) UpdatePresentation();
    }

    private void SaveNode_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (NodeMembershipList.SelectedItem is not NarrativeAuthoringNode node) return;
        _session.UpdateNode(
            node.AuthoringNodeId,
            NodeDialogueBox.Text,
            NodeNoteBox.Text,
            string.IsNullOrWhiteSpace(NodeTitleBox.Text) ? null : NodeTitleBox.Text,
            SelectedValue(TerminalKindBox, AuthoringTerminalKind.Unspecified),
            node.Condition);
        Reload(Selected?.ConversationId);
    });

    private void RemoveNodeMembership_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation || NodeMembershipList.SelectedItem is not NarrativeAuthoringNode node) return;
        _session.EditNarrativeFlow(document => _editor.RemoveNodeMembership(
            document.NarrativeFlow, node.AuthoringNodeId));
        Reload(conversation.ConversationId);
    });

    private void MoveNodeUp_Click(object sender, RoutedEventArgs e) => MoveNode(-1);
    private void MoveNodeDown_Click(object sender, RoutedEventArgs e) => MoveNode(1);
    private void MoveNode(int delta) => TryEdit(() =>
    {
        if (Selected is not { } conversation || NodeMembershipList.SelectedItem is not NarrativeAuthoringNode node) return;
        var index = conversation.OrderedNodeIds.IndexOf(node.AuthoringNodeId);
        _session.EditNarrativeFlow(document => _editor.AddNodeMembership(
            document, conversation.ConversationId, node.AuthoringNodeId, index + delta));
        Reload(conversation.ConversationId);
        NodeMembershipList.SelectedItem = NodeMembershipList.Items.Cast<NarrativeAuthoringNode>()
            .FirstOrDefault(value => value.AuthoringNodeId == node.AuthoringNodeId);
    });

    private void RemovePredicate_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation || PredicateList.SelectedItem is not ConversationAvailabilityPredicate predicate) return;
        _session.EditNarrativeFlow(document => _editor.RemovePredicate(document.NarrativeFlow, predicate.PredicateId));
        Reload(conversation.ConversationId);
    });

    private void AddSatisfaction_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation || string.IsNullOrWhiteSpace(SatisfactionTargetBox.Text)) return;
        var declaration = new ConversationSatisfaction(
            SelectedValue(SatisfactionKindBox, ConversationSatisfactionKind.CompletionNodeReached),
            SatisfactionTargetBox.Text);
        var replacement = Copy(conversation, satisfaction: [.. conversation.Satisfaction, declaration]);
        _session.EditNarrativeFlow(document => _editor.ReplaceConversation(document, replacement));
        Reload(conversation.ConversationId);
    });

    private void RemoveSatisfaction_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation || SatisfactionList.SelectedItem is not ConversationSatisfaction declaration) return;
        var replacement = Copy(conversation, satisfaction: conversation.Satisfaction.Where(value => value != declaration));
        _session.EditNarrativeFlow(document => _editor.ReplaceConversation(document, replacement));
        Reload(conversation.ConversationId);
    });

    private void AddEffect_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation || string.IsNullOrWhiteSpace(EffectTargetBox.Text)) return;
        var effect = new DialogueEffect(
            DialogueEffectId.Create(), _session.Document.AuthoringQuestId,
            conversation.ConversationId,
            SelectedValue(EffectKindBox, DialogueEffectKind.SatisfyRequirement),
            new DialogueEffectTarget(
                SelectedValue(EffectTargetKindBox, DialogueEffectTargetKind.NarrativeRequirement),
                EffectTargetBox.Text));
        _session.EditNarrativeFlow(document => _editor.UpsertEffect(document, effect));
        Reload(conversation.ConversationId);
    });

    private void RemoveEffect_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation || EffectList.SelectedItem is not DialogueEffect effect) return;
        _session.EditNarrativeFlow(document => new NarrativeFlowState(
            document.NarrativeFlow.Conversations, document.NarrativeFlow.AvailabilityPredicates,
            document.NarrativeFlow.DialogueEffects.Where(value => value.EffectId != effect.EffectId),
            document.NarrativeFlow.ActionIntents, document.NarrativeFlow.SceneIntents,
            document.NarrativeFlow.ResetTriggers,
            document.NarrativeFlow.DialogueMenus));
        Reload(conversation.ConversationId);
    });

    private void AddAction_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation || string.IsNullOrWhiteSpace(ActionBox.Text)) return;
        var action = new NarrativeActionIntent(ActionIntentId.Create(),
            _session.Document.AuthoringQuestId, conversation.ConversationId, ActionBox.Text);
        _session.EditNarrativeFlow(document => _editor.UpsertAction(document, action));
        Reload(conversation.ConversationId);
    });

    private void AddScene_Click(object sender, RoutedEventArgs e) => TryEdit(() =>
    {
        if (Selected is not { } conversation || string.IsNullOrWhiteSpace(SceneBox.Text)) return;
        var scene = new NarrativeSceneIntent(SceneIntentId.Create(),
            _session.Document.AuthoringQuestId, SceneBox.Text, conversation.ConversationId);
        _session.EditNarrativeFlow(document => _editor.UpsertScene(document, scene));
        Reload(conversation.ConversationId);
    });

    private void IntentChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdatePresentation();
    }

    private void AvailabilityMatchBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdatePresentation();
    }

    private void PredicateKindBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _loading = true;
        try { RefreshPredicateStates(); }
        finally { _loading = false; }
        UpdatePresentation();
    }

    private void PredicateStateBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdatePresentation();
    }

    private void SatisfactionKindBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdatePresentation();
    }

    private void EffectChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdatePresentation();
    }

    private void TerminalKindBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdatePresentation();
    }

    private void Input_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_loading) UpdateControlState();
    }

    private void Input_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdateControlState();
    }

    private void SaveGuidePreference()
    {
        try
        {
            _settingsStore.Save(new NarrativeFlowEditorSettings(
                ConversationGuideExpander.IsExpanded));
        }
        catch (IOException)
        {
            // A UI preference failure must not interrupt authoring.
        }
        catch (UnauthorizedAccessException)
        {
            // A UI preference failure must not interrupt authoring.
        }
    }

    private static AuthoringConversation Copy(
        AuthoringConversation value,
        string? title = null,
        DialoguePlacement? placement = null,
        DialogueNecessity? necessity = null,
        DialogueOccurrence? occurrence = null,
        AvailabilityMatchKind? availabilityMatch = null,
        IEnumerable<ConversationSatisfaction>? satisfaction = null,
        StoryBeatId? occurrenceStoryBeatId = null,
        string? unresolvedResetDescription = null,
        string? authorNote = null) => new(
            value.ConversationId, value.OwningQuestId, title ?? value.Title,
            placement ?? value.Placement, necessity ?? value.Necessity,
            occurrence ?? value.Occurrence, value.OrderedNodeIds,
            value.RelatedStoryBeatIds, value.ParticipantCastMemberIds,
            value.ParticipantRoleIds, value.BindingRequirementIds,
            availabilityMatch ?? value.AvailabilityMatch,
            value.AvailabilityPredicateIds, satisfaction ?? value.Satisfaction,
            occurrenceStoryBeatId, value.ResetTriggerId,
            unresolvedResetDescription, authorNote, value.Order);

    private void TryEdit(Action action)
    {
        try { action(); }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Narrative Flow",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static T? Parse<T>(object? value) where T : struct, Enum =>
        Enum.TryParse<T>(value?.ToString(), out var parsed) ? parsed : null;

    private static T SelectedValue<T>(ComboBox box, T fallback) =>
        box.SelectedValue is T value ? value : fallback;

    private static void ApplyChoiceDescription(ComboBox box, TextBlock textBlock)
    {
        var choice = box.SelectedItem as INarrativeFlowChoice;
        var description = choice?.Description ?? string.Empty;
        textBlock.Text = description;
        box.ToolTip = choice?.LongHelpText ?? description;
        AutomationProperties.SetHelpText(box, choice?.LongHelpText ?? description);
    }

    private static DialogueEffectTargetKind RequiredTarget(DialogueEffectKind kind) => kind switch
    {
        DialogueEffectKind.RequestObjectiveState => DialogueEffectTargetKind.Objective,
        DialogueEffectKind.ExposeOutcome or DialogueEffectKind.SelectOutcome => DialogueEffectTargetKind.Outcome,
        DialogueEffectKind.MakeStoryBeatAvailable => DialogueEffectTargetKind.StoryBeat,
        DialogueEffectKind.MakeConversationAvailable => DialogueEffectTargetKind.Conversation,
        _ => DialogueEffectTargetKind.NarrativeRequirement,
    };

    private static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private static string? OptionalText(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

internal static class ReadOnlyListExtensions
{
    public static int IndexOf<T>(this IReadOnlyList<T> values, T value)
    {
        for (var index = 0; index < values.Count; index++)
            if (EqualityComparer<T>.Default.Equals(values[index], value)) return index;
        return -1;
    }
}

internal sealed record DialogueMenuListItem(
    AuthoringDialogueMenu Menu,
    string DisplayLabel);

internal sealed record DialogueMenuChoiceListItem(
    AuthoringDialogueMenuChoice Choice,
    string DisplayLabel);

internal sealed record DialogueChoiceNodeItem(
    NarrativeAuthoringNode Node,
    string DisplayLabel);

internal sealed record DialogueChoiceReofferOption(
    DialogueChoiceReofferPolicy Value,
    string Label)
{
    public static IReadOnlyList<DialogueChoiceReofferOption> All { get; } =
    [
        new(DialogueChoiceReofferPolicy.Unspecified, "Unspecified"),
        new(DialogueChoiceReofferPolicy.RemainAvailable, "Remain available"),
        new(DialogueChoiceReofferPolicy.HideAfterSelection, "Hide after selection"),
        new(DialogueChoiceReofferPolicy.DisableAfterSelection, "Disable after selection"),
        new(DialogueChoiceReofferPolicy.ReofferAfterReset, "Reoffer after reset"),
    ];
}
