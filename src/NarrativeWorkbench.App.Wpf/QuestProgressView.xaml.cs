using System.Windows;
using System.Windows.Controls;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public partial class QuestProgressView : UserControl
{
    private IAuthoringSession? _session;
    private SkyrimQuestProgress? _sourceProgress;
    private bool _refreshing;

    public QuestProgressView()
    {
        InitializeComponent();
        BeatStateBox.ItemsSource = NarrativeFlowDisplayText.ProgressStates;
        RelationshipKindBox.ItemsSource = NarrativeFlowDisplayText.StoryBeatRelationships;
        ObjectiveImportanceBox.ItemsSource = NarrativeFlowDisplayText.ObjectiveImportances;
    }

    public event EventHandler<string>? TopologyNavigationRequested;

    public void Load(IAuthoringSession? session, SkyrimQuestProgress? sourceProgress)
    {
        if (_session is not null) _session.StateChanged -= Session_StateChanged;
        _session = session;
        _sourceProgress = sourceProgress;
        if (_session is not null) _session.StateChanged += Session_StateChanged;
        Refresh();
    }

    public void SelectSourceStage(int? stageNumber)
    {
        SourceStageGrid.SelectedItem = stageNumber is null
            ? null
            : _sourceProgress?.Stages.FirstOrDefault(
                stage => stage.StageNumber == stageNumber.Value);
        if (SourceStageGrid.SelectedItem is not null)
        {
            SourceStageGrid.ScrollIntoView(SourceStageGrid.SelectedItem);
        }
    }

    private void Session_StateChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            SourceStageGrid.ItemsSource = _sourceProgress?.Stages;
            SourceObjectiveGrid.ItemsSource = _sourceProgress?.Objectives;
            SourceStageGrid.SelectedItem = _sourceProgress?.Stages.FirstOrDefault();
            SourceObjectiveGrid.SelectedItem = _sourceProgress?.Objectives.FirstOrDefault();

            var document = _session?.Document;
            DraftProgressTabs.IsEnabled = document?.Origin == AuthoringQuestOrigin.NewQuest;
            ModeNotice.Text = document is null
                ? _sourceProgress is null ? "Select a quest." : "Source evidence only - no authored progress document is attached."
                : document.Origin != AuthoringQuestOrigin.NewQuest
                    ? "Imported source progress remains read-only."
                    : _session!.Mode == GraphInteractionMode.Edit
                        ? "Edit Mode - Workbench-owned progress planning"
                        : "View Mode - enter Edit Mode to change draft progress";
            if (document is null)
            {
                StoryBeatGrid.ItemsSource = null;
                ObjectiveGrid.ItemsSource = null;
                JournalGrid.ItemsSource = null;
                RequirementGrid.ItemsSource = null;
                return;
            }

            StoryBeatGrid.ItemsSource = document.StoryBeats;
            RelationshipGrid.ItemsSource = document.StoryBeatRelationships.Select(value => new RelationshipRow(
                document.StoryBeats.FirstOrDefault(beat => beat.StoryBeatId == value.SourceId)?.Title ?? value.SourceId.Value,
                value.Kind,
                document.StoryBeats.FirstOrDefault(beat => beat.StoryBeatId == value.TargetId)?.Title ?? value.TargetId.Value)).ToArray();
            RelationshipSourceBox.ItemsSource = document.StoryBeats;
            RelationshipTargetBox.ItemsSource = document.StoryBeats;
            ObjectiveGrid.ItemsSource = document.ObjectiveIntents;
            JournalGrid.ItemsSource = document.JournalIntents;
            RequirementGrid.ItemsSource = document.NarrativeRequirements;
            SetEditorsEnabled(_session!.Mode == GraphInteractionMode.Edit);
        }
        finally { _refreshing = false; }
    }

    private void SetEditorsEnabled(bool enabled)
    {
        foreach (var control in new Control[] { BeatTitleBox, BeatPurposeBox, BeatStateBox, BeatOrderBox,
            RelationshipSourceBox, RelationshipKindBox, RelationshipTargetBox, ObjectiveTitleBox,
            ObjectivePurposeBox, ObjectiveImportanceBox, JournalTextBox, JournalPurposeBox,
            RequirementTitleBox, RequirementDescriptionBox }) control.IsEnabled = enabled;
    }

    private bool CanMutate()
    {
        if (_session?.Mode == GraphInteractionMode.Edit
            && _session.Document.Origin == AuthoringQuestOrigin.NewQuest) return true;
        MessageBox.Show(Window.GetWindow(this), "Draft progress changes require a draft-new quest in Edit Mode.",
            "Quest Progress", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    private void SourceStageGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        SourceLogEntryGrid.ItemsSource = (SourceStageGrid.SelectedItem as SkyrimSourceQuestStage)?.LogEntries;
        SourceLogEntryGrid.SelectedItem = (SourceStageGrid.SelectedItem as SkyrimSourceQuestStage)?.LogEntries.FirstOrDefault();
    }

    private void SourceLogEntryGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        SourceLogConditionGrid.ItemsSource = (SourceLogEntryGrid.SelectedItem as SkyrimSourceQuestLogEntry)?.Conditions;

    private void SourceObjectiveGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        SourceObjectiveTargetGrid.ItemsSource = (SourceObjectiveGrid.SelectedItem as SkyrimSourceQuestObjective)?.Targets;
        SourceObjectiveTargetGrid.SelectedItem = (SourceObjectiveGrid.SelectedItem as SkyrimSourceQuestObjective)?.Targets.FirstOrDefault();
    }

    private void SourceObjectiveTargetGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        SourceObjectiveConditionGrid.ItemsSource = (SourceObjectiveTargetGrid.SelectedItem as SkyrimSourceQuestObjectiveTarget)?.Conditions;

    private void ShowSelectedLogInTopology_Click(object sender, RoutedEventArgs e)
    {
        if (SourceLogEntryGrid.SelectedItem is SkyrimSourceQuestLogEntry entry)
            TopologyNavigationRequested?.Invoke(this, entry.SourceIdentifier);
        else if (SourceStageGrid.SelectedItem is SkyrimSourceQuestStage stage)
            TopologyNavigationRequested?.Invoke(this, stage.SourceIdentifier);
    }

    private void ShowSelectedObjectiveElementInTopology_Click(object sender, RoutedEventArgs e)
    {
        var identity = (SourceObjectiveTargetGrid.SelectedItem as SkyrimSourceQuestObjectiveTarget)?.SourceIdentifier
            ?? (SourceObjectiveGrid.SelectedItem as SkyrimSourceQuestObjective)?.SourceIdentifier;
        if (identity is not null) TopologyNavigationRequested?.Invoke(this, identity);
    }

    private void AddStoryBeat_Click(object sender, RoutedEventArgs e)
    {
        if (!CanMutate()) return;
        var beat = new StoryBeat(StoryBeatId.Create(), _session!.Document.AuthoringQuestId,
            $"Story Beat {_session.Document.StoryBeats.Count + 1}", presentationOrder: _session.Document.StoryBeats.Count);
        _session.AddStoryBeat(beat);
        StoryBeatGrid.SelectedItem = _session.Document.StoryBeats.First(value => value.StoryBeatId == beat.StoryBeatId);
    }

    private void StoryBeatGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || StoryBeatGrid.SelectedItem is not StoryBeat beat) return;
        _refreshing = true;
        BeatTitleBox.Text = beat.Title; BeatPurposeBox.Text = beat.Purpose;
        BeatStateBox.SelectedValue = beat.ProgressState; BeatOrderBox.Text = beat.PresentationOrder.ToString();
        _refreshing = false;
    }

    private void BeatEditor_LostFocus(object sender, RoutedEventArgs e) => CommitBeat();
    private void BeatEditor_SelectionChanged(object sender, SelectionChangedEventArgs e) => CommitBeat();
    private void CommitBeat()
    {
        if (_refreshing || StoryBeatGrid.SelectedItem is not StoryBeat beat || !CanMutate()
            || string.IsNullOrWhiteSpace(BeatTitleBox.Text)) return;
        _ = int.TryParse(BeatOrderBox.Text, out var order);
        var state = BeatStateBox.SelectedValue is NarrativeProgressState selected ? selected : beat.ProgressState;
        _session!.ReplaceStoryBeat(new StoryBeat(beat.StoryBeatId, beat.OwningQuestId, BeatTitleBox.Text,
            BeatPurposeBox.Text, state, Math.Max(0, order), beat.RequiredBindingIds, beat.ObjectiveIds,
            beat.JournalIntentIds, beat.EntryRequirementIds, beat.CompletionRequirementIds, beat.OutcomeIds));
    }

    private void AddRelationship_Click(object sender, RoutedEventArgs e)
    {
        if (!CanMutate() || RelationshipSourceBox.SelectedItem is not StoryBeat source
            || RelationshipTargetBox.SelectedItem is not StoryBeat target
            || RelationshipKindBox.SelectedValue is not StoryBeatRelationshipKind kind) return;
        try { _session!.AddStoryBeatRelationship(new StoryBeatRelationship(source.StoryBeatId, kind, target.StoryBeatId)); }
        catch (Exception exception) { MessageBox.Show(Window.GetWindow(this), exception.Message, "Invalid relationship", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void AddObjective_Click(object sender, RoutedEventArgs e)
    {
        if (!CanMutate()) return;
        var beat = StoryBeatGrid.SelectedItem as StoryBeat;
        var objective = new ObjectiveIntent(ObjectiveIntentId.Create(), _session!.Document.AuthoringQuestId,
            $"Objective {_session.Document.ObjectiveIntents.Count + 1}", storyBeatIds: beat is null ? [] : [beat.StoryBeatId]);
        _session.AddObjectiveIntent(objective);
        if (beat is not null) ReplaceBeat(beat, objectiveIds: beat.ObjectiveIds.Append(objective.ObjectiveId));
    }

    private void ObjectiveGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || ObjectiveGrid.SelectedItem is not ObjectiveIntent value) return;
        _refreshing = true; ObjectiveTitleBox.Text = value.Title; ObjectivePurposeBox.Text = value.Purpose;
        ObjectiveImportanceBox.SelectedValue = value.Importance; _refreshing = false;
    }

    private void ObjectiveEditor_LostFocus(object sender, RoutedEventArgs e) => CommitObjective();
    private void ObjectiveEditor_SelectionChanged(object sender, SelectionChangedEventArgs e) => CommitObjective();
    private void CommitObjective()
    {
        if (_refreshing || !CanMutate() || ObjectiveGrid.SelectedItem is not ObjectiveIntent value
            || string.IsNullOrWhiteSpace(ObjectiveTitleBox.Text)) return;
        _session!.ReplaceObjectiveIntent(new ObjectiveIntent(value.ObjectiveId, value.OwningQuestId,
            ObjectiveTitleBox.Text, ObjectivePurposeBox.Text,
            ObjectiveImportanceBox.SelectedValue is ObjectiveImportance importance ? importance : value.Importance,
            value.StoryBeatIds, value.RequiredBindingIds, value.CompletionRequirementIds));
    }

    private void AddJournal_Click(object sender, RoutedEventArgs e)
    {
        if (!CanMutate()) return;
        var beat = StoryBeatGrid.SelectedItem as StoryBeat;
        var objective = ObjectiveGrid.SelectedItem as ObjectiveIntent;
        var journal = new JournalIntent(JournalIntentId.Create(), _session!.Document.AuthoringQuestId,
            $"Journal intent {_session.Document.JournalIntents.Count + 1}", storyBeatIds: beat is null ? [] : [beat.StoryBeatId],
            objectiveIds: objective is null ? [] : [objective.ObjectiveId]);
        _session.AddJournalIntent(journal);
        if (beat is not null) ReplaceBeat(beat, journalIds: beat.JournalIntentIds.Append(journal.JournalIntentId));
    }

    private void JournalGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || JournalGrid.SelectedItem is not JournalIntent value) return;
        _refreshing = true; JournalTextBox.Text = value.Text; JournalPurposeBox.Text = value.Purpose; _refreshing = false;
    }

    private void JournalEditor_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_refreshing || !CanMutate() || JournalGrid.SelectedItem is not JournalIntent value
            || string.IsNullOrWhiteSpace(JournalTextBox.Text)) return;
        _session!.ReplaceJournalIntent(new JournalIntent(value.JournalIntentId, value.OwningQuestId,
            JournalTextBox.Text, JournalPurposeBox.Text, value.StoryBeatIds, value.ObjectiveIds, value.OutcomeIds));
    }

    private void AddRequirement_Click(object sender, RoutedEventArgs e) => AddRequirement(true);
    private void AddEntryRequirement_Click(object sender, RoutedEventArgs e) => AddRequirement(false);
    private void AddRequirement(bool completion)
    {
        if (!CanMutate()) return;
        var beat = StoryBeatGrid.SelectedItem as StoryBeat;
        var requirement = new NarrativeRequirement(NarrativeRequirementId.Create(),
            _session!.Document.AuthoringQuestId, $"Requirement {_session.Document.NarrativeRequirements.Count + 1}");
        _session.AddNarrativeRequirement(requirement);
        if (beat is null) return;
        if (completion) ReplaceBeat(beat, completionRequirements: beat.CompletionRequirementIds.Append(requirement.RequirementId));
        else ReplaceBeat(beat, entryRequirements: beat.EntryRequirementIds.Append(requirement.RequirementId));
    }

    private void RequirementGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || RequirementGrid.SelectedItem is not NarrativeRequirement value) return;
        _refreshing = true; RequirementTitleBox.Text = value.Title; RequirementDescriptionBox.Text = value.Description; _refreshing = false;
    }

    private void RequirementEditor_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_refreshing || !CanMutate() || RequirementGrid.SelectedItem is not NarrativeRequirement value
            || string.IsNullOrWhiteSpace(RequirementTitleBox.Text)) return;
        _session!.ReplaceNarrativeRequirement(new NarrativeRequirement(value.RequirementId, value.OwningQuestId,
            RequirementTitleBox.Text, RequirementDescriptionBox.Text));
    }

    private void ReplaceBeat(StoryBeat original,
        IEnumerable<ObjectiveIntentId>? objectiveIds = null,
        IEnumerable<JournalIntentId>? journalIds = null,
        IEnumerable<NarrativeRequirementId>? entryRequirements = null,
        IEnumerable<NarrativeRequirementId>? completionRequirements = null)
    {
        var current = _session!.Document.StoryBeats.FirstOrDefault(value => value.StoryBeatId == original.StoryBeatId) ?? original;
        _session.ReplaceStoryBeat(new StoryBeat(current.StoryBeatId, current.OwningQuestId, current.Title,
            current.Purpose, current.ProgressState, current.PresentationOrder, current.RequiredBindingIds,
            objectiveIds ?? current.ObjectiveIds, journalIds ?? current.JournalIntentIds,
            entryRequirements ?? current.EntryRequirementIds,
            completionRequirements ?? current.CompletionRequirementIds, current.OutcomeIds));
    }

    private sealed record RelationshipRow(string Source, StoryBeatRelationshipKind Kind, string Target);
}
