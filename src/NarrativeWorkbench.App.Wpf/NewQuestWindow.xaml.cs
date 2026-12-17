using System.Windows;
using System.Windows.Controls;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public partial class NewQuestWindow : Window
{
    private readonly Func<Task<SkyrimActorSearchSelection?>> _selectActor;
    private SkyrimActorSearchSelection? _selectedActor;

    public NewQuestWindow(
        SkyrimActorSearchSelection? selectedActor,
        Func<Task<SkyrimActorSearchSelection?>> selectActor)
    {
        _selectActor = selectActor
            ?? throw new ArgumentNullException(nameof(selectActor));
        InitializeComponent();
        RoleComboBox.ItemsSource = new[]
        {
            NarrativeRoleKind.QuestGiver,
            NarrativeRoleKind.PrimarySpeaker,
            NarrativeRoleKind.Participant,
            NarrativeRoleKind.Companion,
            NarrativeRoleKind.ObjectiveTarget,
        };
        RoleComboBox.SelectedItem = NarrativeRoleKind.QuestGiver;
        SetSelectedActor(selectedActor);
    }

    public string AuthoringKey { get; private set; } = string.Empty;

    public string? DisplayTitle { get; private set; }

    public InitialQuestParticipant? InitialParticipant { get; private set; }

    public SkyrimActorSearchSelection? SelectedActor => _selectedActor;

    private async void SelectActor_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selection = await _selectActor();
            if (selection is not null)
            {
                SetSelectedActor(selection);
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                exception.Message,
                "Actor Search",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            Activate();
        }
    }

    private void SetSelectedActor(SkyrimActorSearchSelection? selection)
    {
        _selectedActor = selection;
        SelectedActorTextBox.Text = selection is null
            ? "No actor selected"
            : selection.DisplayName;
        SelectedActorTextBox.ToolTip = selection is null
            ? "Use Select Actor to search the selected plugin and NWREF context."
            : $"{selection.DisplayName}{Environment.NewLine}"
                + $"{selection.SelectedIdentity}{Environment.NewLine}"
                + $"{selection.SourcePlugin} | {selection.Representation}";
        SelectedActorContextTextBlock.Text = selection is null
            ? "An initial participant is optional. Actor Search can use selected-plugin records and declared-master NWREF context."
            : $"Source-owned identity: {selection.SelectedIdentity} | {selection.SourcePlugin} | {selection.SourceScope}. "
                + "Including it creates only a draft-owned cast, role, and binding intent. "
                + "It does not copy the actor or extend existing source dialogue.";
        IncludeParticipantCheckBox.IsEnabled = selection is not null
            && selection.Kind != SkyrimActorSelectionKind.UnresolvedIdentity;
        if (!IncludeParticipantCheckBox.IsEnabled)
        {
            IncludeParticipantCheckBox.IsChecked = false;
        }

        UpdateParticipantControls();
    }

    private void ParticipantSelection_Changed(
        object sender,
        RoutedEventArgs e) => UpdateParticipantControls();

    private void RoleComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (IsInitialized)
        {
            UpdateParticipantControls();
        }
    }

    private void UpdateParticipantControls()
    {
        var included = _selectedActor is not null
            && IncludeParticipantCheckBox.IsChecked == true;
        RoleComboBox.IsEnabled = included;
        CreateAliasPlanCheckBox.IsEnabled = included;
        if (included && RoleComboBox.SelectedItem is NarrativeRoleKind role)
        {
            CreateAliasPlanCheckBox.IsChecked = RequiresAlias(role);
        }
        else
        {
            CreateAliasPlanCheckBox.IsChecked = false;
        }
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        var key = AuthoringKeyTextBox.Text.Trim();
        if (key.Length == 0)
        {
            ValidationTextBlock.Text = "AuthoringKey is required.";
            AuthoringKeyTextBox.Focus();
            return;
        }

        AuthoringKey = key;
        DisplayTitle = string.IsNullOrWhiteSpace(DisplayTitleTextBox.Text)
            ? null
            : DisplayTitleTextBox.Text.Trim();
        InitialParticipant = BuildInitialParticipant();
        DialogResult = true;
    }

    private InitialQuestParticipant? BuildInitialParticipant()
    {
        if (_selectedActor is null
            || IncludeParticipantCheckBox.IsChecked != true
            || RoleComboBox.SelectedItem is not NarrativeRoleKind role)
        {
            return null;
        }

        return NewQuestActorSelectionMapper.ToParticipant(
            _selectedActor,
            role,
            CreateAliasPlanCheckBox.IsChecked == true);
    }

    private static bool RequiresAlias(NarrativeRoleKind role) => role is
        NarrativeRoleKind.QuestGiver
        or NarrativeRoleKind.PrimarySpeaker
        or NarrativeRoleKind.ObjectiveTarget;
}
