using System.Windows;
using System.Windows.Controls;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf;

public partial class QuestIntentView : UserControl
{
    private IAuthoringSession? _session;
    private bool _refreshing;

    public QuestIntentView()
    {
        InitializeComponent();
        AlignmentBox.ItemsSource = NarrativeFlowDisplayText.Alignments;
        RoleKindBox.ItemsSource = NarrativeFlowDisplayText.RoleKinds;
        OutcomeDirectionBox.ItemsSource = NarrativeFlowDisplayText.OutcomeDirections;
    }

    public void LoadSession(IAuthoringSession? session)
    {
        if (_session is not null) _session.StateChanged -= Session_StateChanged;
        _session = session;
        if (_session is not null) _session.StateChanged += Session_StateChanged;
        Refresh();
    }

    private void Session_StateChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            var document = _session?.Document;
            IsEnabled = document?.Origin == AuthoringQuestOrigin.NewQuest;
            ModeNotice.Text = document is null ? "Select a draft-new quest."
                : document.Origin != AuthoringQuestOrigin.NewQuest ? "Imported source intent is not inferred."
                : _session!.Mode == GraphInteractionMode.Edit ? "Edit Mode - authoring-owned planning"
                : "View Mode - enter Edit Mode to change intent";
            if (document is null) return;
            var intent = document.QuestIntent;
            PremiseBox.Text = intent.Premise; PurposeBox.Text = intent.Purpose;
            PrimaryGoalBox.Text = intent.PrimaryGoal; SynopsisBox.Text = intent.Synopsis;
            MotivationBox.Text = intent.PlayerMotivation; NotesBox.Text = intent.AuthorNotes;
            CastGrid.ItemsSource = document.CastMembers;
            OutcomeGrid.ItemsSource = document.OutcomePlaceholders;
            SetEditorsEnabled(_session!.Mode == GraphInteractionMode.Edit);
        }
        finally { _refreshing = false; }
    }

    private void SetEditorsEnabled(bool enabled)
    {
        foreach (var control in new Control[] { PremiseBox, PurposeBox, PrimaryGoalBox, SynopsisBox,
            MotivationBox, NotesBox, CastNameBox, AlignmentBox, RoleKindBox,
            OutcomeTitleBox, OutcomeDirectionBox, OutcomeDescriptionBox }) control.IsEnabled = enabled;
    }

    private bool CanMutate()
    {
        if (_session?.Mode == GraphInteractionMode.Edit) return true;
        MessageBox.Show(Window.GetWindow(this), "Quest Intent changes require Edit Mode.",
            "Quest Intent", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    private void Overview_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_refreshing || !CanMutate()) return;
        _session!.SetQuestIntent(new QuestIntentMetadata(PremiseBox.Text, PurposeBox.Text,
            PrimaryGoalBox.Text, SynopsisBox.Text, MotivationBox.Text, NotesBox.Text));
    }

    private void CastGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing) return;
        _refreshing = true;
        CastNameBox.Text = (CastGrid.SelectedItem as NarrativeCastMember)?.DisplayName;
        AlignmentBox.SelectedValue = (CastGrid.SelectedItem as NarrativeCastMember)?.Alignment;
        _refreshing = false;
    }

    private void AlignmentBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || CastGrid.SelectedItem is not NarrativeCastMember member
            || AlignmentBox.SelectedValue is not NarrativeAlignment alignment || !CanMutate()) return;
        ReplaceCast(member, CastNameBox.Text, alignment);
    }

    private void CastEditor_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_refreshing || CastGrid.SelectedItem is not NarrativeCastMember member || !CanMutate()
            || string.IsNullOrWhiteSpace(CastNameBox.Text)) return;
        ReplaceCast(member, CastNameBox.Text,
            AlignmentBox.SelectedValue is NarrativeAlignment alignment ? alignment : member.Alignment);
    }

    private void ReplaceCast(NarrativeCastMember member, string name, NarrativeAlignment alignment) =>
        _session!.ReplaceCastMember(new NarrativeCastMember(member.CastMemberId, member.OwningQuestId,
            name, member.ActorIdentity, member.RoleIds, member.AuthorNote, alignment));

    private void AddCastMember_Click(object sender, RoutedEventArgs e)
    {
        if (!CanMutate()) return;
        _session!.AddCastMember(new NarrativeCastMember(NarrativeCastMemberId.Create(),
            _session.Document.AuthoringQuestId, $"Cast Member {_session.Document.CastMembers.Count + 1}",
            null, [], alignment: NarrativeAlignment.Unspecified));
    }

    private void AddRole_Click(object sender, RoutedEventArgs e)
    {
        if (!CanMutate() || CastGrid.SelectedItem is not NarrativeCastMember member
            || RoleKindBox.SelectedValue is not NarrativeRoleKind kind) return;
        _session!.AddRole(new NarrativeRole(NarrativeRoleId.Create(), member.OwningQuestId,
            member.CastMemberId, kind, kind == NarrativeRoleKind.Custom ? "Custom Role" : null));
    }

    private void AddBindingRequirement_Click(object sender, RoutedEventArgs e)
    {
        if (!CanMutate() || CastGrid.SelectedItem is not NarrativeCastMember member) return;
        var role = _session!.Document.Roles.FirstOrDefault(value => value.CastMemberId == member.CastMemberId);
        var alias = _session.Document.BindingSlots.FirstOrDefault(value => value.LinkedCastMemberId == member.CastMemberId);
        _session.AddBindingRequirement(new NarrativeBindingRequirement(NarrativeBindingRequirementId.Create(),
            member.OwningQuestId, $"{member.DisplayName} participates", member.CastMemberId,
            role?.RoleId, alias?.AliasId));
    }

    private void AddOutcome_Click(object sender, RoutedEventArgs e)
    {
        if (!CanMutate()) return;
        _session!.AddOutcomePlaceholder(new OutcomePlaceholder(OutcomePlaceholderId.Create(),
            _session.Document.AuthoringQuestId,
            $"Possible outcome {_session.Document.OutcomePlaceholders.Count + 1}"));
    }

    private void OutcomeGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || OutcomeGrid.SelectedItem is not OutcomePlaceholder value) return;
        _refreshing = true; OutcomeTitleBox.Text = value.Title; OutcomeDirectionBox.SelectedValue = value.Direction;
        OutcomeDescriptionBox.Text = value.Description; _refreshing = false;
    }

    private void OutcomeEditor_LostFocus(object sender, RoutedEventArgs e) => CommitOutcome();
    private void OutcomeEditor_SelectionChanged(object sender, SelectionChangedEventArgs e) => CommitOutcome();
    private void CommitOutcome()
    {
        if (_refreshing || !CanMutate() || OutcomeGrid.SelectedItem is not OutcomePlaceholder value
            || string.IsNullOrWhiteSpace(OutcomeTitleBox.Text)) return;
        _session!.ReplaceOutcomePlaceholder(new OutcomePlaceholder(value.OutcomeId, value.OwningQuestId,
            OutcomeTitleBox.Text, OutcomeDirectionBox.SelectedValue is OutcomeDirection direction ? direction : value.Direction,
            OutcomeDescriptionBox.Text, value.StoryBeatIds));
    }
}
