using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public partial class GuidedNarrativeFlowWindow : Window
{
    private readonly IAuthoringSession _session;
    private readonly Func<Task<SkyrimActorSearchSelection?>> _selectActor;
    private readonly GuidedNarrativeFlowService _service = new();
    private readonly ObservableCollection<ParticipantOption> _participants = [];
    private readonly ObservableCollection<ChoiceOption> _choices = [];
    private GuidedNarrativeFlowPlan? _preparedPlan;

    public GuidedNarrativeFlowWindow(
        IAuthoringSession session,
        SkyrimActorSearchSelection? selectedActor,
        Func<Task<SkyrimActorSearchSelection?>> selectActor)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _selectActor = selectActor ?? throw new ArgumentNullException(nameof(selectActor));
        InitializeComponent();

        ParticipantList.ItemsSource = _participants;
        ChoiceList.ItemsSource = _choices;
        ChoiceReofferBox.ItemsSource = DialogueChoiceReofferOption.All;
        ChoiceDestinationBox.ItemsSource = GuidedChoiceDestinationOption.All;
        ChoiceReofferBox.SelectedValue = DialogueChoiceReofferPolicy.Unspecified;
        ChoiceResetTriggerBox.ItemsSource = _session.Document.NarrativeFlow
            .ResetTriggers.Select(value => new GuidedResetTriggerOption(
                value.ResetTriggerId,
                value.Description ?? value.ResetTriggerId.Value)).ToArray();
        ChoiceDestinationBox.SelectedValue = GuidedChoiceDestinationKind.EndConversation;
        ChoiceDestinationTargetBox.ItemsSource = _session.Document.Nodes
            .Where(node => node.Kind is AuthoringNodeKind.DialogueMenu
                or AuthoringNodeKind.DialogueEntry
                or AuthoringNodeKind.NpcResponse)
            .Select(node => new GuidedChoiceDestinationTarget(
                node.AuthoringNodeId,
                $"{node.DisplayTitle} ({node.Kind})"))
            .ToArray();
        PlacementBox.ItemsSource = NarrativeFlowDisplayText.Placements;
        NecessityBox.ItemsSource = NarrativeFlowDisplayText.Necessities;
        OccurrenceBox.ItemsSource = NarrativeFlowDisplayText.Occurrences;
        PlacementBox.SelectedItem = NarrativeFlowDisplayText.Find(
            NarrativeFlowDisplayText.Placements, DialoguePlacementKind.CustomOrUndecided);
        NecessityBox.SelectedItem = NarrativeFlowDisplayText.Find(
            NarrativeFlowDisplayText.Necessities, DialogueNecessity.Optional);
        OccurrenceBox.SelectedItem = NarrativeFlowDisplayText.Find(
            NarrativeFlowDisplayText.Occurrences, DialogueOccurrence.Unspecified);

        var beats = _session.Document.StoryBeats
            .OrderBy(value => value.PresentationOrder)
            .Select(value => new NarrativeFlowStoryBeatChoice(
                value.StoryBeatId, value.Title)).ToArray();
        PlacementBeatBox.ItemsSource = beats;
        OccurrenceBeatBox.ItemsSource = beats;
        if (beats.Length > 0)
        {
            PlacementBeatBox.SelectedIndex = 0;
            OccurrenceBeatBox.SelectedIndex = 0;
        }

        foreach (var member in _session.Document.CastMembers)
        {
            _participants.Add(ParticipantOption.Existing(member));
        }
        if (selectedActor is not null)
        {
            AddActor(selectedActor, select: _participants.Count == 0);
        }
        if (_participants.Count > 0 && ParticipantList.SelectedItems.Count == 0)
        {
            ParticipantList.SelectedIndex = 0;
        }

        AvailabilityBox.ItemsSource = BuildAvailabilityOptions();
        ProgressionBox.ItemsSource = BuildProgressionOptions();
        if (AvailabilityBox.Items.Count > 0) AvailabilityBox.SelectedIndex = 0;
        if (ProgressionBox.Items.Count > 0) ProgressionBox.SelectedIndex = 0;
        ProgressionCheckBox.IsEnabled = ProgressionBox.Items.Count > 0;
        if (!ProgressionCheckBox.IsEnabled)
        {
            ProgressionCheckBox.Content =
                "No existing story beat, requirement, or conversation is available for a supported progression effect";
        }
        UpdateContextVisibility();
        UpdateOptionalState();
        UpdateNavigation();
    }

    public GuidedNarrativeFlowPlan? CommittedPlan { get; private set; }

    private async void AddActor_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var actor = await _selectActor();
            if (actor is not null)
            {
                AddActor(actor, select: true);
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Actor Search",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Activate();
        }
    }

    private void AddActor(SkyrimActorSearchSelection actor, bool select)
    {
        if (actor.Kind == SkyrimActorSelectionKind.UnresolvedIdentity)
        {
            ValidationText.Text = "An unresolved actor cannot be used as a conversation participant.";
            return;
        }
        var existing = _participants.FirstOrDefault(value =>
            string.Equals(value.SourceIdentity, actor.SelectedIdentity,
                StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            if (select) ParticipantList.SelectedItems.Add(existing);
            return;
        }

        var option = ParticipantOption.New(actor);
        _participants.Add(option);
        if (select) ParticipantList.SelectedItems.Add(option);
    }

    private void ParticipantList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        var previous = PrimarySpeakerBox.SelectedItem as ParticipantOption;
        var selected = ParticipantList.SelectedItems.Cast<ParticipantOption>().ToArray();
        PrimarySpeakerBox.ItemsSource = selected;
        PrimarySpeakerBox.SelectedItem = previous is not null && selected.Contains(previous)
            ? previous
            : selected.FirstOrDefault();
        _preparedPlan = null;
    }

    private void IntentSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsInitialized) UpdateContextVisibility();
        _preparedPlan = null;
    }

    private void UpdateContextVisibility()
    {
        if (PlacementBox.SelectedItem is not NarrativeFlowChoice<DialoguePlacementKind> placement
            || OccurrenceBox.SelectedItem is not NarrativeFlowChoice<DialogueOccurrence> occurrence)
        {
            return;
        }
        PlacementDescription.Text = placement.Description;
        var necessity = NecessityBox.SelectedItem as INarrativeFlowChoice;
        NecessityDescription.Text = necessity?.Description ?? string.Empty;
        OccurrenceDescription.Text = occurrence.Description;
        ApplyChoiceHelp(PlacementBox, placement);
        ApplyChoiceHelp(NecessityBox, necessity);
        ApplyChoiceHelp(OccurrenceBox, occurrence);
        var presentation = NarrativeFlowContextPresentation.For(
            placement.Value, occurrence.Value);
        PlacementBeatPanel.Visibility = Show(presentation.ShowPlacementStoryBeat);
        CustomPlacementPanel.Visibility = Show(presentation.ShowCustomPlacement);
        OccurrenceBeatPanel.Visibility = Show(presentation.ShowOccurrenceStoryBeat);
        ResetDescriptionPanel.Visibility = Show(presentation.ShowResetDescription);
    }

    private static void ApplyChoiceHelp(ComboBox box, INarrativeFlowChoice? choice)
    {
        var help = choice?.LongHelpText ?? string.Empty;
        box.ToolTip = help;
        AutomationProperties.SetHelpText(box, help);
    }

    private void AddChoice_Click(object sender, RoutedEventArgs e)
    {
        var playerText = PlayerChoiceBox.Text.Trim();
        if (playerText.Length == 0)
        {
            ValidationText.Text = "Enter the player's choice text before adding it.";
            PlayerChoiceBox.Focus();
            return;
        }
        var destination = ChoiceDestinationBox.SelectedValue
            is GuidedChoiceDestinationKind selectedDestination
                ? selectedDestination
                : GuidedChoiceDestinationKind.EndConversation;
        var destinationTarget = ChoiceDestinationTargetBox.SelectedItem
            as GuidedChoiceDestinationTarget;
        var reoffer = ChoiceReofferBox.SelectedValue
            is DialogueChoiceReofferPolicy selectedPolicy
                ? selectedPolicy
                : DialogueChoiceReofferPolicy.Unspecified;
        var resetTrigger = (ChoiceResetTriggerBox.SelectedItem
            as GuidedResetTriggerOption)?.ResetTriggerId;
        if (reoffer == DialogueChoiceReofferPolicy.ReofferAfterReset
            && resetTrigger is null)
        {
            ValidationText.Text = "Select an existing narrative reset trigger for this reoffer policy.";
            return;
        }
        if (destination == GuidedChoiceDestinationKind.ContinueElsewhere
            && destinationTarget is null)
        {
            ValidationText.Text = "Select the existing menu or graph node used by this path.";
            return;
        }
        _choices.Add(new ChoiceOption(
            playerText,
            Normalize(ChoiceResponseBox.Text),
            reoffer,
            destination,
            destination == GuidedChoiceDestinationKind.EnterAnotherMenu
                ? DialogueMenuId.Create().Value
                : destinationTarget?.AuthoringId,
            resetTrigger));
        PlayerChoiceBox.Clear();
        ChoiceResponseBox.Clear();
        ValidationText.Text = string.Empty;
        _preparedPlan = null;
    }

    private void RemoveChoice_Click(object sender, RoutedEventArgs e)
    {
        if (ChoiceList.SelectedItem is ChoiceOption choice)
        {
            _choices.Remove(choice);
            _preparedPlan = null;
        }
    }

    private void OptionalState_Changed(object sender, RoutedEventArgs e)
    {
        if (IsInitialized) UpdateOptionalState();
        _preparedPlan = null;
    }

    private void UpdateOptionalState()
    {
        AvailabilityPanel.IsEnabled = AvailabilityCheckBox.IsChecked == true;
        ProgressionPanel.IsEnabled = ProgressionCheckBox.IsChecked == true;
    }

    private void Steps_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, Steps)) return;
        if (Steps.SelectedIndex == 4)
        {
            TryPrepareReview();
        }
        UpdateNavigation();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (Steps.SelectedIndex > 0) Steps.SelectedIndex--;
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateStep(Steps.SelectedIndex)) return;
        if (Steps.SelectedIndex < Steps.Items.Count - 1) Steps.SelectedIndex++;
    }

    private void Finish_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_preparedPlan is null && !TryPrepareReview()) return;
            CommittedPlan = _session.CommitGuidedNarrativeFlow(_preparedPlan!);
            DialogResult = true;
        }
        catch (Exception exception)
        {
            ValidationText.Text = exception.Message;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private bool TryPrepareReview()
    {
        for (var step = 0; step < 4; step++)
        {
            if (!ValidateStep(step))
            {
                Steps.SelectedIndex = step;
                return false;
            }
        }
        try
        {
            var request = BuildRequest();
            _preparedPlan = _service.Prepare(_session.Document, request);
            ReviewText.Text = BuildReview(request, _preparedPlan);
            ValidationText.Text = string.Empty;
            return true;
        }
        catch (Exception exception)
        {
            ValidationText.Text = exception.Message;
            _preparedPlan = null;
            return false;
        }
    }

    private bool ValidateStep(int step)
    {
        string? error = step switch
        {
            0 when ParticipantList.SelectedItems.Count == 0 =>
                "Select at least one participant.",
            0 when PrimarySpeakerBox.SelectedItem is null =>
                "Choose the primary speaker.",
            1 when string.IsNullOrWhiteSpace(TitleBox.Text) =>
                "Enter a conversation title.",
            1 when RequiresPlacementBeat() && PlacementBeatBox.SelectedItem is null =>
                "Choose the story beat used by this placement.",
            1 when RequiresOccurrenceBeat() && OccurrenceBeatBox.SelectedItem is null =>
                "Choose the story beat used by this occurrence rule.",
            1 when RequiresResetDescription()
                && string.IsNullOrWhiteSpace(ResetDescriptionBox.Text) =>
                "Describe what narratively permits the conversation to repeat.",
            2 when string.IsNullOrWhiteSpace(OpeningResponseBox.Text) =>
                "Write the opening NPC response.",
            3 when AvailabilityCheckBox.IsChecked == true
                && AvailabilityBox.SelectedItem is null =>
                "Choose an availability rule or turn the optional rule off.",
            3 when ProgressionCheckBox.IsChecked == true
                && ProgressionBox.SelectedItem is null =>
                "Choose a progression effect or turn the optional effect off.",
            _ => null,
        };
        ValidationText.Text = error ?? string.Empty;
        return error is null;
    }

    private GuidedNarrativeFlowRequest BuildRequest()
    {
        var placementChoice = (NarrativeFlowChoice<DialoguePlacementKind>)PlacementBox.SelectedItem;
        var necessityChoice = (NarrativeFlowChoice<DialogueNecessity>)NecessityBox.SelectedItem;
        var occurrenceChoice = (NarrativeFlowChoice<DialogueOccurrence>)OccurrenceBox.SelectedItem;
        var placementBeat = (PlacementBeatBox.SelectedItem as NarrativeFlowStoryBeatChoice)?.StoryBeatId;
        var occurrenceBeat = (OccurrenceBeatBox.SelectedItem as NarrativeFlowStoryBeatChoice)?.StoryBeatId;
        var participants = ParticipantList.SelectedItems.Cast<ParticipantOption>()
            .Select(value => value.Selection).ToArray();
        var primary = (ParticipantOption)PrimarySpeakerBox.SelectedItem;
        var availability = AvailabilityCheckBox.IsChecked == true
            ? ((AvailabilityOption)AvailabilityBox.SelectedItem).Create(primary, AvailabilityDescriptionBox.Text)
            : null;
        var progression = ProgressionCheckBox.IsChecked == true
            ? ((ProgressionOption)ProgressionBox.SelectedItem).Intent
            : null;
        return new GuidedNarrativeFlowRequest(
            TitleBox.Text.Trim(),
            new DialoguePlacement(
                placementChoice.Value,
                RequiresPlacementBeat() ? placementBeat : null,
                placementChoice.Value == DialoguePlacementKind.CustomOrUndecided
                    ? CustomPlacementBox.Text
                    : null),
            necessityChoice.Value,
            occurrenceChoice.Value,
            participants,
            primary.Selection.Key,
            OpeningResponseBox.Text.Trim(),
            _choices.Select(value => new GuidedDialogueChoice(
                value.PlayerText, value.ResponseText,
                value.ReofferPolicy, value.Destination,
                value.DestinationAuthoringId,
                value.ResetTriggerId)).ToArray(),
            AvailabilityMatchKind.AllOf,
            availability,
            SatisfactionCheckBox.IsChecked == true,
            progression,
            Normalize(ActionIntentBox.Text),
            Normalize(SceneIntentBox.Text),
            RequiresOccurrenceBeat() ? occurrenceBeat : null,
            RequiresResetDescription() ? ResetDescriptionBox.Text : null);
    }

    private static string BuildReview(
        GuidedNarrativeFlowRequest request,
        GuidedNarrativeFlowPlan plan)
    {
        var text = new StringBuilder();
        text.AppendLine(request.Title);
        text.AppendLine();
        text.AppendLine($"Participants: {request.Participants.Count}");
        text.AppendLine($"Placement: {NarrativeFlowDisplayText.Label(NarrativeFlowDisplayText.Placements, request.Placement.Kind)}");
        text.AppendLine($"Necessity: {NarrativeFlowDisplayText.Label(NarrativeFlowDisplayText.Necessities, request.Necessity)}");
        text.AppendLine($"Occurrence: {NarrativeFlowDisplayText.Label(NarrativeFlowDisplayText.Occurrences, request.Occurrence)}");
        text.AppendLine();
        text.AppendLine($"Opening response: {request.OpeningResponse}");
        text.AppendLine($"Player choices: {request.Choices.Count}");
        text.AppendLine($"Graph result: {plan.Nodes.Count} nodes and {plan.Connections.Count} connections");
        text.AppendLine($"Availability: {(request.Availability is null ? "none" : "one authored rule")}");
        text.AppendLine($"Satisfaction: {(request.SatisfyWhenEndingReached ? "ending reached" : "not specified")}");
        text.AppendLine($"Progression: {(request.Progression is null ? "none" : NarrativeFlowDisplayText.Label(NarrativeFlowDisplayText.EffectKinds, request.Progression.Kind))}");
        text.AppendLine($"Action intent: {(request.ActionIntent is null ? "none" : "included")}");
        text.AppendLine($"Scene intent: {(request.SceneIntent is null ? "none" : "included; CK completion required")}");
        return text.ToString().TrimEnd();
    }

    private IReadOnlyList<AvailabilityOption> BuildAvailabilityOptions()
    {
        var values = new List<AvailabilityOption>
        {
            new("Primary participant is present", (primary, description) =>
                new GuidedAvailabilityIntent(
                    AvailabilityPredicateKind.CastMemberPresent,
                    primary.Selection.Key,
                    Description: Normalize(description))),
        };
        values.AddRange(_session.Document.StoryBeats.Select(beat =>
            new AvailabilityOption(
                $"Story beat completed: {beat.Title}",
                (_, description) => new GuidedAvailabilityIntent(
                    AvailabilityPredicateKind.StoryBeatState,
                    beat.StoryBeatId.Value,
                    StoryBeatPredicateState.Completed,
                    Description: Normalize(description)))));
        values.AddRange(_session.Document.NarrativeRequirements.Select(requirement =>
            new AvailabilityOption(
                $"Requirement satisfied: {requirement.Title}",
                (_, description) => new GuidedAvailabilityIntent(
                    AvailabilityPredicateKind.NarrativeRequirement,
                    requirement.RequirementId.Value,
                    Description: Normalize(description)))));
        values.AddRange(_session.Document.NarrativeFlow.Conversations.Select(conversation =>
            new AvailabilityOption(
                $"Prior conversation satisfied: {conversation.Title}",
                (_, description) => new GuidedAvailabilityIntent(
                    AvailabilityPredicateKind.PriorConversationSatisfied,
                    conversation.ConversationId.Value,
                    Description: Normalize(description)))));
        values.Add(new AvailabilityOption(
            "Undecided availability idea",
            (_, description) => new GuidedAvailabilityIntent(
                AvailabilityPredicateKind.UnresolvedIntent,
                Description: Normalize(description) ?? "Availability remains undecided.")));
        return values;
    }

    private IReadOnlyList<ProgressionOption> BuildProgressionOptions()
    {
        var values = new List<ProgressionOption>();
        values.AddRange(_session.Document.StoryBeats.Select(beat => new ProgressionOption(
            $"Make story beat available: {beat.Title}",
            new GuidedProgressionIntent(
                DialogueEffectKind.MakeStoryBeatAvailable,
                DialogueEffectTargetKind.StoryBeat,
                beat.StoryBeatId.Value))));
        values.AddRange(_session.Document.NarrativeRequirements.Select(requirement => new ProgressionOption(
            $"Satisfy requirement: {requirement.Title}",
            new GuidedProgressionIntent(
                DialogueEffectKind.SatisfyRequirement,
                DialogueEffectTargetKind.NarrativeRequirement,
                requirement.RequirementId.Value))));
        values.AddRange(_session.Document.NarrativeFlow.Conversations.Select(conversation => new ProgressionOption(
            $"Make conversation available: {conversation.Title}",
            new GuidedProgressionIntent(
                DialogueEffectKind.MakeConversationAvailable,
                DialogueEffectTargetKind.Conversation,
                conversation.ConversationId.Value))));
        return values;
    }

    private bool RequiresPlacementBeat() =>
        (PlacementBox.SelectedItem as NarrativeFlowChoice<DialoguePlacementKind>)?.Value is
            DialoguePlacementKind.BeforeBeat or DialoguePlacementKind.DuringBeat
            or DialoguePlacementKind.AfterBeat;

    private bool RequiresOccurrenceBeat() =>
        (OccurrenceBox.SelectedItem as NarrativeFlowChoice<DialogueOccurrence>)?.Value
            == DialogueOccurrence.OncePerBeat;

    private bool RequiresResetDescription() =>
        (OccurrenceBox.SelectedItem as NarrativeFlowChoice<DialogueOccurrence>)?.Value
            == DialogueOccurrence.RepeatableAfterNarrativeReset;

    private void UpdateNavigation()
    {
        var index = Steps.SelectedIndex;
        StepSummaryText.Text = index switch
        {
            0 => "WHO: choose source-resolved participants and the NPC response speaker.",
            1 => "WHERE / WHEN: describe placement, necessity, and occurrence independently.",
            2 => "HOW: write the opening response and any immediate player branches.",
            3 => "IF / PROGRESSION: add only the optional rules the story requires.",
            _ => "Review the exact draft-owned structure before one transactional commit.",
        };
        BackButton.IsEnabled = index > 0;
        NextButton.Visibility = Show(index < Steps.Items.Count - 1);
        FinishButton.Visibility = Show(index == Steps.Items.Count - 1);
    }

    private static Visibility Show(bool value) =>
        value ? Visibility.Visible : Visibility.Collapsed;

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record ParticipantOption(
        GuidedParticipantSelection Selection,
        string DisplayLabel,
        string? SourceIdentity,
        NarrativeCastMemberId? ExistingCastMemberId)
    {
        public static ParticipantOption Existing(NarrativeCastMember member) => new(
            GuidedParticipantSelection.Existing(member.CastMemberId),
            $"{member.DisplayName}  |  existing quest cast",
            member.ActorIdentity?.SourceIdentity,
            member.CastMemberId);

        public static ParticipantOption New(SkyrimActorSearchSelection actor) => new(
            GuidedParticipantSelection.New(
                $"actor:{actor.SelectedIdentity}",
                NewQuestActorSelectionMapper.ToParticipant(
                    actor, NarrativeRoleKind.Participant, false)),
            $"{actor.DisplayName}  |  {actor.SourcePlugin}  |  reference-backed",
            actor.SelectedIdentity,
            null);
    }

    private sealed record ChoiceOption(
        string PlayerText,
        string? ResponseText,
        DialogueChoiceReofferPolicy ReofferPolicy,
        GuidedChoiceDestinationKind Destination,
        string? DestinationAuthoringId,
        ResetTriggerId? ResetTriggerId)
    {
        public string DisplayLabel => ResponseText is null
            ? $"{PlayerText}  [{DestinationLabel}]"
            : $"{PlayerText}  ->  {ResponseText}  [{DestinationLabel}]";

        private string DestinationLabel => Destination switch
        {
            GuidedChoiceDestinationKind.ReturnToMenu => "returns to menu",
            GuidedChoiceDestinationKind.EnterAnotherMenu => "another menu",
            GuidedChoiceDestinationKind.ContinueElsewhere => "continues",
            GuidedChoiceDestinationKind.Undecided => "path undecided",
            _ => "ends conversation",
        };
    }

    private sealed record GuidedChoiceDestinationOption(
        GuidedChoiceDestinationKind Value,
        string Label)
    {
        public static IReadOnlyList<GuidedChoiceDestinationOption> All { get; } =
        [
            new(GuidedChoiceDestinationKind.EndConversation, "End conversation"),
            new(GuidedChoiceDestinationKind.ReturnToMenu, "Return to this menu"),
            new(GuidedChoiceDestinationKind.EnterAnotherMenu, "Enter another existing menu"),
            new(GuidedChoiceDestinationKind.ContinueElsewhere, "Continue to an existing graph node"),
            new(GuidedChoiceDestinationKind.Undecided, "Undecided"),
        ];
    }

    private sealed record GuidedChoiceDestinationTarget(
        string AuthoringId,
        string DisplayLabel);

    private sealed record GuidedResetTriggerOption(
        ResetTriggerId ResetTriggerId,
        string DisplayLabel);

    private sealed record AvailabilityOption(
        string DisplayLabel,
        Func<ParticipantOption, string?, GuidedAvailabilityIntent> Factory)
    {
        public GuidedAvailabilityIntent Create(
            ParticipantOption primary,
            string? description) => Factory(primary, description);
    }

    private sealed record ProgressionOption(
        string DisplayLabel,
        GuidedProgressionIntent Intent);
}
