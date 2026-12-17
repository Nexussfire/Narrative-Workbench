using System.ComponentModel;
using System.Runtime.CompilerServices;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public enum InspectorTabKind
{
    Details,
    Draft,
    Source,
}

public enum InspectorOwnershipKind
{
    Source,
    DraftNew,
    DraftModified,
    SourceLocked,
}

public enum InspectorSupportKind
{
    FullySupported,
    PartiallySupported,
    Unsupported,
    InvalidSourceData,
}

public enum InspectorSourceSectionKind
{
    SourceRecords,
    RawContext,
    RawConditionData,
    ScriptsOrFragments,
    Diagnostics,
    KnownLimitations,
}

public sealed record InspectorSelectionState(
    string? NodeIdentifier,
    bool IsEditMode,
    bool IsSourceBacked,
    bool IsEditableInDraft,
    bool CanModify,
    AuthoringChangeState ChangeState);

public sealed class InspectorViewData : INotifyPropertyChanged
{
    private readonly Dictionary<string, InspectorTabKind> _tabsByNode =
        new(StringComparer.Ordinal);
    private readonly Dictionary<InspectorTabKind, double> _scrollOffsets = [];
    private string? _selectedNodeIdentifier;
    private InspectorTabKind _selectedTab = InspectorTabKind.Details;

    public event PropertyChangedEventHandler? PropertyChanged;
    internal event EventHandler? SelectedTabChanging;

    public event EventHandler<InspectorScrollRequestEventArgs>? ScrollRequested;

    public InspectorTabKind SelectedTab
    {
        get => _selectedTab;
        private set
        {
            if (_selectedTab == value)
            {
                return;
            }

            SelectedTabChanging?.Invoke(this, EventArgs.Empty);
            _selectedTab = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDetailsSelected));
            OnPropertyChanged(nameof(IsDraftSelected));
            OnPropertyChanged(nameof(IsSourceSelected));
        }
    }

    public bool IsDetailsSelected => SelectedTab == InspectorTabKind.Details;

    public bool IsDraftSelected => SelectedTab == InspectorTabKind.Draft;

    public bool IsSourceSelected => SelectedTab == InspectorTabKind.Source;

    public void SelectNode(InspectorSelectionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var changed = !string.Equals(
            _selectedNodeIdentifier,
            state.NodeIdentifier,
            StringComparison.Ordinal);
        _selectedNodeIdentifier = state.NodeIdentifier;
        _scrollOffsets.Clear();

        var defaultTab = DefaultTab(state);
        if (state.NodeIdentifier is { } nodeIdentifier
            && _tabsByNode.TryGetValue(nodeIdentifier, out var remembered)
            && IsAppropriate(remembered, state))
        {
            defaultTab = remembered;
        }

        SelectedTab = defaultTab;
        if (changed)
        {
            RequestScroll(0, true);
        }
    }

    public void UpdateMode(InspectorSelectionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var tab = DefaultTab(state);
        SelectedTab = tab;
        Remember(tab);
        RequestScroll(0, true);
    }

    public void SelectTab(InspectorTabKind tab, double currentOffset)
    {
        _scrollOffsets[SelectedTab] = Math.Max(0, currentOffset);
        SelectedTab = tab;
        Remember(tab);
        RequestScroll(_scrollOffsets.GetValueOrDefault(tab), false);
    }

    public void OpenDraft()
    {
        SelectedTab = InspectorTabKind.Draft;
        Remember(SelectedTab);
        RequestScroll(0, true);
    }

    public void OpenDetails()
    {
        SelectedTab = InspectorTabKind.Details;
        Remember(SelectedTab);
        RequestScroll(0, true);
    }

    public void OpenSource(InspectorSourceSectionKind? section = null)
    {
        SelectedTab = InspectorTabKind.Source;
        Remember(SelectedTab);
        RequestScroll(0, true, section);
    }

    public void OpenValidationIssue(AuthoringValidationIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);
        if (issue.ParameterId is not null)
        {
            SelectedTab = InspectorTabKind.Draft;
            Remember(SelectedTab);
            RequestScroll(0, true, parameterId: issue.ParameterId);
            return;
        }

        SelectedTab = InspectorTabKind.Details;
        Remember(SelectedTab);
        RequestScroll(0, true);
    }

    private static InspectorTabKind DefaultTab(InspectorSelectionState state) =>
        state.IsEditMode
        && state.ChangeState is AuthoringChangeState.New
            or AuthoringChangeState.Modified
        && state.IsEditableInDraft
            ? InspectorTabKind.Draft
            : InspectorTabKind.Details;

    private static bool IsAppropriate(
        InspectorTabKind tab,
        InspectorSelectionState state) =>
        tab != InspectorTabKind.Draft
        || state.IsEditMode && state.IsEditableInDraft;

    private void Remember(InspectorTabKind tab)
    {
        if (_selectedNodeIdentifier is { } nodeIdentifier)
        {
            _tabsByNode[nodeIdentifier] = tab;
        }
    }

    private void RequestScroll(
        double offset,
        bool reset,
        InspectorSourceSectionKind? section = null,
        string? parameterId = null) =>
        ScrollRequested?.Invoke(
            this,
            new InspectorScrollRequestEventArgs(
                offset,
                reset,
                section,
                parameterId));

    private void OnPropertyChanged(
        [CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
}

public sealed record InspectorScrollRequestEventArgs(
    double Offset,
    bool IsReset,
    InspectorSourceSectionKind? SourceSection = null,
    string? ParameterId = null);

public static class InspectorPresentation
{
    public static InspectorOwnershipKind Ownership(
        NarrativeAuthoringNode? node,
        bool canModify)
    {
        if (node is null)
        {
            return InspectorOwnershipKind.SourceLocked;
        }

        return node.ChangeState switch
        {
            AuthoringChangeState.New => InspectorOwnershipKind.DraftNew,
            AuthoringChangeState.Modified =>
                InspectorOwnershipKind.DraftModified,
            _ when node.IsSourceBacked
                && !node.IsEditableInDraft
                && !canModify => InspectorOwnershipKind.SourceLocked,
            _ => InspectorOwnershipKind.Source,
        };
    }

    public static string OwnershipLabel(InspectorOwnershipKind ownership) =>
        ownership switch
        {
            InspectorOwnershipKind.Source => "SOURCE",
            InspectorOwnershipKind.DraftNew => "DRAFT NEW",
            InspectorOwnershipKind.DraftModified => "DRAFT MODIFIED",
            InspectorOwnershipKind.SourceLocked => "SOURCE LOCKED",
            _ => ownership.ToString().ToUpperInvariant(),
        };

    public static InspectorSupportKind Support(
        NarrativeAuthoringNode? authoringNode,
        SkyrimNarrativeNode? sourceNode)
    {
        if (authoringNode?.ImportedConditionGroup is { } group)
        {
            return group.ExplanationSupport switch
            {
                ConditionCapabilitySupport.Full =>
                    InspectorSupportKind.FullySupported,
                ConditionCapabilitySupport.Partial =>
                    InspectorSupportKind.PartiallySupported,
                _ => InspectorSupportKind.Unsupported,
            };
        }

        if (authoringNode?.Condition?.Instance.SupportLevel is { } condition)
        {
            return condition switch
            {
                ConditionSupportLevel.FullyRecognized =>
                    InspectorSupportKind.FullySupported,
                ConditionSupportLevel.PartiallyRecognized =>
                    InspectorSupportKind.PartiallySupported,
                ConditionSupportLevel.Unsupported =>
                    InspectorSupportKind.Unsupported,
                ConditionSupportLevel.InvalidSourceData =>
                    InspectorSupportKind.InvalidSourceData,
                _ => InspectorSupportKind.Unsupported,
            };
        }

        return sourceNode?.SourceState switch
        {
            SkyrimNarrativeSourceState.Resolved =>
                InspectorSupportKind.FullySupported,
            SkyrimNarrativeSourceState.PartiallyResolved =>
                InspectorSupportKind.PartiallySupported,
            SkyrimNarrativeSourceState.Unresolved =>
                InspectorSupportKind.Unsupported,
            _ => InspectorSupportKind.FullySupported,
        };
    }

    public static string SupportLabel(InspectorSupportKind support) =>
        support switch
        {
            InspectorSupportKind.FullySupported => "Fully supported",
            InspectorSupportKind.PartiallySupported => "Partially supported",
            InspectorSupportKind.Unsupported => "Unsupported",
            InspectorSupportKind.InvalidSourceData => "Invalid source data",
            _ => support.ToString(),
        };
}
