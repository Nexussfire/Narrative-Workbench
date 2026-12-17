using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.ComponentModel;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf;

public partial class NarrativeGraphInspectorView : UserControl
{
    public static readonly DependencyProperty ActiveTabProperty =
        DependencyProperty.Register(
            nameof(ActiveTab),
            typeof(InspectorTabKind?),
            typeof(NarrativeGraphInspectorView),
            new PropertyMetadata(null));

    private InspectorViewData? _subscribedInspector;
    private long _scrollGeneration;
    private object? _subscribedGraph;

    public NarrativeGraphInspectorView()
    {
        InitializeComponent();
        DataContextChanged += NarrativeGraphInspectorView_DataContextChanged;
        Loaded += (_, _) => AttachInspector();
        Unloaded += NarrativeGraphInspectorView_Unloaded;
    }

    public event EventHandler<NarrativeGraphInspectorActionEventArgs>?
        ActionRequested;

    public InspectorTabKind? ActiveTab
    {
        get => (InspectorTabKind?)GetValue(ActiveTabProperty);
        private set => SetValue(ActiveTabProperty, value);
    }

    public bool ConfirmDraftNodeDeletion
    {
        get => ConfirmDraftNodeDeletionCheckBox.IsChecked != false;
        set => ConfirmDraftNodeDeletionCheckBox.IsChecked = value;
    }

    public double CurrentScrollOffset =>
        InspectorBodyScrollViewer.VerticalOffset;

    private void NarrativeGraphInspectorView_DataContextChanged(
        object sender,
        DependencyPropertyChangedEventArgs e)
    {
        AttachInspector();
    }

    private void AttachInspector()
    {
        DetachInspector();
        if (DataContext is NarrativeGraphViewData graph)
        {
            _subscribedGraph = graph;
            graph.SelectedNodeChanging += Graph_SelectedNodeChanging;
            _subscribedInspector = graph.Inspector;
            _subscribedInspector.ScrollRequested += Inspector_ScrollRequested;
            _subscribedInspector.PropertyChanged += Inspector_PropertyChanged;
            _subscribedInspector.SelectedTabChanging += Graph_SelectedNodeChanging;
            ActiveTab = _subscribedInspector.SelectedTab;
        }
        else if (DataContext is DraftNarrativeGraphViewData draft)
        {
            _subscribedGraph = draft;
            draft.SelectedNodeChanging += Graph_SelectedNodeChanging;
            ActiveTab = InspectorTabKind.Draft;
        }
        else
        {
            ActiveTab = null;
        }
    }

    private void NarrativeGraphInspectorView_Unloaded(
        object sender,
        RoutedEventArgs e) => DetachInspector();

    private void DetachInspector()
    {
        _scrollGeneration++;
        if (_subscribedGraph is NarrativeGraphViewData source)
            source.SelectedNodeChanging -= Graph_SelectedNodeChanging;
        else if (_subscribedGraph is DraftNarrativeGraphViewData draft)
            draft.SelectedNodeChanging -= Graph_SelectedNodeChanging;
        _subscribedGraph = null;
        if (_subscribedInspector is not null)
        {
            _subscribedInspector.ScrollRequested -= Inspector_ScrollRequested;
            _subscribedInspector.PropertyChanged -= Inspector_PropertyChanged;
            _subscribedInspector.SelectedTabChanging -= Graph_SelectedNodeChanging;
            _subscribedInspector = null;
        }
    }

    private void Graph_SelectedNodeChanging(object? sender, EventArgs e) =>
        CommitFocusedBinding();

    private void Inspector_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (_subscribedInspector is { } inspector
            && ReferenceEquals(sender, inspector)
            && e.PropertyName == nameof(InspectorViewData.SelectedTab))
        {
            ActiveTab = inspector.SelectedTab;
        }
    }

    private void InspectorTab_Click(object sender, RoutedEventArgs e)
    {
        CommitFocusedBinding();
        if (sender is FrameworkElement { Tag: string tabName }
            && Enum.TryParse<InspectorTabKind>(tabName, out var tab)
            && DataContext is NarrativeGraphViewData graph)
        {
            graph.Inspector.SelectTab(tab, CurrentScrollOffset);
        }
    }

    internal void OpenValidationIssue(AuthoringValidationIssue issue)
    {
        if (DataContext is NarrativeGraphViewData graph)
        {
            graph.Inspector.OpenValidationIssue(issue);
        }
    }

    private void Inspector_ScrollRequested(
        object? sender,
        InspectorScrollRequestEventArgs e)
    {
        if (!ReferenceEquals(sender, _subscribedInspector))
        {
            return;
        }

        var generation = ++_scrollGeneration;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (generation != _scrollGeneration
                || !ReferenceEquals(sender, _subscribedInspector))
            {
                return;
            }

            InspectorBodyScrollViewer.UpdateLayout();
            if (e.SourceSection is { } section)
            {
                FindVisualChild<NarrativeNodeSourceView>(
                    InspectorBodyScrollViewer)?.OpenSection(section);
                return;
            }

            if (e.ParameterId is { } parameterId
                && FindTaggedElement(
                    InspectorBodyScrollViewer,
                    parameterId) is { } field)
            {
                field.BringIntoView();
                FindVisualChild<TextBox>(field)?.Focus();
                return;
            }

            InspectorBodyScrollViewer.ScrollToVerticalOffset(
                e.IsReset ? 0 : e.Offset);
        }));
    }

    private void ModifySelectedNode_Click(object sender, RoutedEventArgs e) =>
        Request(NarrativeGraphInspectorActionKind.ModifySelectedNode);

    private void RevertSelectedNode_Click(object sender, RoutedEventArgs e) =>
        Request(NarrativeGraphInspectorActionKind.RevertSelectedNode);

    private void DeleteSelectedNode_Click(object sender, RoutedEventArgs e) =>
        Request(NarrativeGraphInspectorActionKind.DeleteSelectedNode);

    private void ConfirmDraftNodeDeletion_Click(
        object sender,
        RoutedEventArgs e) =>
        Request(NarrativeGraphInspectorActionKind.PreferenceChanged);

    internal void Request(
        NarrativeGraphInspectorActionKind kind,
        NarrativeGraphMenuChoiceViewData? choice = null,
        string? connectionId = null) =>
        ActionRequested?.Invoke(
            this,
            new NarrativeGraphInspectorActionEventArgs(
                kind,
                choice,
                connectionId));

    internal void CommitFocusedBinding()
    {
        if (Keyboard.FocusedElement is TextBox focused
            && ReferenceEquals(FindOwner(focused), this))
        {
            focused.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }
    }

    internal static NarrativeGraphInspectorView? FindOwner(
        DependencyObject current)
    {
        DependencyObject? candidate = current;
        while (candidate is not null)
        {
            if (candidate is NarrativeGraphInspectorView inspector)
            {
                return inspector;
            }

            candidate = VisualTreeHelper.GetParent(candidate);
        }

        return null;
    }

    private static FrameworkElement? FindTaggedElement(
        DependencyObject root,
        string tag)
    {
        for (var index = 0;
             index < VisualTreeHelper.GetChildrenCount(root);
             index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is FrameworkElement element
                && string.Equals(
                    element.Tag as string,
                    tag,
                    StringComparison.Ordinal))
            {
                return element;
            }

            if (FindTaggedElement(child, tag) is { } match)
            {
                return match;
            }
        }

        return null;
    }

    private static T? FindVisualChild<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var index = 0;
             index < VisualTreeHelper.GetChildrenCount(root);
             index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                return match;
            }

            if (FindVisualChild<T>(child) is { } descendant)
            {
                return descendant;
            }
        }

        return null;
    }
}

public enum NarrativeGraphInspectorActionKind
{
    ModifySelectedNode,
    RevertSelectedNode,
    DeleteSelectedNode,
    MoveSelectedChoiceUp,
    MoveSelectedChoiceDown,
    SelectDialogueMenuChoice,
    DeleteDraftConnection,
    OpenSelectedTopicInfo,
    PreferenceChanged,
}

public sealed class NarrativeGraphInspectorActionEventArgs(
    NarrativeGraphInspectorActionKind kind,
    NarrativeGraphMenuChoiceViewData? choice,
    string? connectionId) : EventArgs
{
    public NarrativeGraphInspectorActionKind Kind { get; } = kind;

    internal NarrativeGraphMenuChoiceViewData? Choice { get; } = choice;

    public string? ConnectionId { get; } = connectionId;
}
