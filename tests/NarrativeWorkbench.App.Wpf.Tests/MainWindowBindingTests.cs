using System.Collections;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

[Collection("Wpf UI")]
public sealed class MainWindowBindingTests
{
    [Fact]
    public void SelectedNodeInspectorReadOnlyBindingsAreOneWay()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var settingsPath = Path.Combine(
                Path.GetTempPath(),
                "NarrativeWorkbench.Tests",
                Guid.NewGuid().ToString("N"),
                "ui-layout.json");
            var codeSourceSettingsPath = Path.Combine(
                Path.GetDirectoryName(settingsPath)!,
                "code-sources.json");
            try
            {
                Environment.SetEnvironmentVariable(
                    "NARRATIVE_WORKBENCH_UI_SETTINGS",
                    settingsPath);
                Environment.SetEnvironmentVariable(
                    CodeSourceSettingsStore.OverrideEnvironmentVariable,
                    codeSourceSettingsPath);
                var application = new App();
                application.InitializeComponent();
                var window = new MainWindow();
                var narrativeGraphSurface =
                    Assert.IsType<NarrativeGraphView>(
                        window.FindName("NarrativeGraphSurface"));
                var narrativeGraphInspector =
                    Assert.IsType<NarrativeGraphInspectorView>(
                        window.FindName("SelectedGraphNodeInspector"));
                var compactStageSummary =
                    Assert.IsType<StageNarrativeSummaryView>(
                        window.FindName("NarrativeGraphStageSummary"));
                var fullStageSummary =
                    Assert.IsType<StageNarrativeSummaryView>(
                        window.FindName("StageNarrativeSummary"));
                Assert.Equal(
                    StageNarrativeSummaryDisplayMode.Compact,
                    compactStageSummary.DisplayMode);
                Assert.Equal(
                    StageNarrativeSummaryDisplayMode.Full,
                    fullStageSummary.DisplayMode);
                var narrativeGraphEditor = Assert.IsType<Nodify.NodifyEditor>(
                    narrativeGraphSurface.FindName("NarrativeGraphEditor"));
                Assert.Equal(20d, Convert.ToDouble(narrativeGraphEditor.GridCellSize));
                Assert.True(Nodify.NodifyEditor.EnableSnappingCorrection);
                var narrativeGraphDotGrid = Assert.IsType<Grid>(
                    narrativeGraphSurface.FindName("NarrativeGraphDotGrid"));
                Assert.IsType<DrawingBrush>(narrativeGraphDotGrid.Background);
                Assert.False(narrativeGraphDotGrid.IsHitTestVisible);
                var viewportHost = Assert.IsType<Grid>(
                    narrativeGraphSurface.FindName("NarrativeGraphViewportHost"));
                Assert.True(viewportHost.ClipToBounds);
                Assert.Null(narrativeGraphSurface.FindName(
                    "NarrativeGraphBackdropLayer"));
                var simplifiedLayer =
                    Assert.IsType<NarrativeGraphSimplifiedConnectionLayer>(
                        narrativeGraphSurface.FindName(
                            "NarrativeGraphSimplifiedEdges"));
                Assert.False(simplifiedLayer.ClipToBounds);
                var graphNodeVisual = Assert.IsType<ContentControl>(
                    narrativeGraphEditor.ItemTemplate.LoadContent());
                Assert.IsNotType<Nodify.Connector>(graphNodeVisual);
                var detailedNodeTemplate = Assert.IsType<DataTemplate>(
                    graphNodeVisual.Style.Setters.OfType<Setter>()
                        .Single(setter => setter.Property
                            == ContentControl.ContentTemplateProperty)
                        .Value);
                var detailedNodeVisual = Assert.IsAssignableFrom<DependencyObject>(
                    detailedNodeTemplate.LoadContent());
                Assert.Equal(
                    nameof(NarrativeGraphViewData.RealizedNodes),
                    BindingOperations.GetBinding(
                            narrativeGraphEditor,
                            Nodify.NodifyEditor.ItemsSourceProperty)
                        ?.Path?.Path);
                var groupingNodes =
                    FindLogicalDescendants<Nodify.GroupingNode>(detailedNodeVisual)
                        .ToArray();
                Assert.Empty(groupingNodes);
                Assert.Contains(
                    FindLogicalDescendants<TextBlock>(detailedNodeVisual),
                    textBlock => BindingOperations.GetBinding(
                            textBlock,
                            TextElement.ForegroundProperty)
                        ?.Path?.Path == nameof(
                            NarrativeGraphNodeViewData.SpeakerBrush));
                Assert.Contains(
                    FindLogicalDescendants<ItemsControl>(detailedNodeVisual),
                    control => BindingOperations.GetBinding(
                            control,
                            ItemsControl.ItemsSourceProperty)
                        ?.Path?.Path == nameof(
                            NarrativeGraphNodeViewData.ResponseLines));
                Assert.Contains(
                    FindLogicalDescendants<TextBlock>(detailedNodeVisual),
                    textBlock => BindingOperations.GetBinding(
                            textBlock,
                            TextBlock.TextProperty)
                        ?.Path?.Path == nameof(
                            NarrativeGraphNodeViewData.DialogueEntrySourceLabel));
                Assert.NotEmpty(
                    FindLogicalDescendants<ItemsControl>(detailedNodeVisual)
                        .Select(control => control.ItemTemplate?.LoadContent())
                        .OfType<NarrativeGraphPassivePinAnchor>());
                var choiceList = Assert.Single(
                    FindLogicalDescendants<ListBox>(detailedNodeVisual)
                        .Distinct<ListBox>(ReferenceEqualityComparer.Instance),
                    control => BindingOperations.GetBinding(
                            control,
                            ItemsControl.ItemsSourceProperty)
                        ?.Path?.Path == nameof(
                            NarrativeGraphNodeViewData.MenuChoices));
                Assert.True(VirtualizingPanel.GetIsVirtualizing(choiceList));
                Assert.Equal(
                    VirtualizationMode.Recycling,
                    VirtualizingPanel.GetVirtualizationMode(choiceList));
                Assert.Contains(
                    FindLogicalDescendants<ItemsControl>(detailedNodeVisual),
                    control => BindingOperations.GetBinding(
                            control,
                            ItemsControl.ItemsSourceProperty)
                        ?.Path?.Path == nameof(
                            NarrativeGraphNodeViewData.ChoiceRouteBuckets));
                Assert.IsType<TextBox>(
                    window.FindName("QuestExplorerSearchTextBox"));
                Assert.IsType<TextBlock>(
                    window.FindName("QuestExplorerFilterCountTextBlock"));
                var questProgress = Assert.IsType<QuestProgressView>(
                    window.FindName("QuestProgressPanel"));
                Assert.NotNull(window.FindName("QuestProgressTab"));
                Assert.NotNull(window.FindName("TopologyTab"));
                Assert.IsType<TabItem>(window.FindName("ScribeTab"));
                var scribeView = Assert.IsType<ScribeView>(
                    window.FindName("ScribeWorkspacePanel"));
                Assert.IsType<ComboBox>(
                    scribeView.FindName("EditorFontFamilyComboBox"));
                Assert.IsType<ComboBox>(
                    scribeView.FindName("EditorFontSizeComboBox"));
                Assert.IsType<CheckBox>(
                    scribeView.FindName("EditorBoldCheckBox"));
                Assert.IsType<CheckBox>(
                    scribeView.FindName("EditorItalicCheckBox"));
                var scriptList = Assert.IsType<ListBox>(
                    scribeView.FindName("ScriptListBox"));
                var scriptMenu = Assert.IsType<ContextMenu>(scriptList.ContextMenu);
                Assert.Equal(new[] { "Rename", "Verify", "Delete" },
                    scriptMenu.Items.OfType<MenuItem>()
                        .Select(value => value.Header?.ToString()).ToArray());
                var scribeEditor = Assert.Single(
                    FindLogicalDescendants<FrameworkElement>(scribeView)
                        .Where(
                    element => element.GetType().FullName
                        == "ICSharpCode.AvalonEdit.TextEditor")
                        .Distinct());
                var editorBackground = Assert.IsType<SolidColorBrush>(
                    scribeEditor.GetValue(Control.BackgroundProperty));
                var editorForeground = Assert.IsType<SolidColorBrush>(
                    scribeEditor.GetValue(Control.ForegroundProperty));
                Assert.Equal(Color.FromRgb(0x1E, 0x1E, 0x1E),
                    editorBackground.Color);
                Assert.Equal(Color.FromRgb(0xF2, 0xF4, 0xF7),
                    editorForeground.Color);
                var progressHeaders = FindLogicalDescendants<TabItem>(
                        questProgress)
                    .Select(tab => tab.Header?.ToString())
                    .ToArray();
                Assert.Contains("SOURCE", progressHeaders);
                Assert.Contains("DRAFT", progressHeaders);
                Assert.Contains("Stages and Journal Entries", progressHeaders);
                Assert.Contains("Source Objectives", progressHeaders);
                var sourceObjectiveGrid = Assert.IsType<DataGrid>(
                    questProgress.FindName("SourceObjectiveGrid"));
                var orWithPreviousColumn = Assert.IsType<DataGridCheckBoxColumn>(
                    sourceObjectiveGrid.Columns[1]);
                Assert.Equal(
                    BindingMode.OneWay,
                    Assert.IsType<Binding>(orWithPreviousColumn.Binding).Mode);
                Assert.IsType<Button>(window.FindName("NewQuestButton"));
                var header = Assert.IsType<WorkspaceHeaderView>(
                    window.FindName("WorkspaceHeader"));
                var workspaceViewButton = Assert.IsType<Button>(
                    header.FindName("WorkspaceViewModeButton"));
                var workspaceEditButton = Assert.IsType<Button>(
                    header.FindName("WorkspaceEditModeButton"));
                var narrativeGraphViewButton = Assert.IsType<Button>(
                    window.FindName("NarrativeGraphViewModeButton"));
                var narrativeGraphEditButton = Assert.IsType<Button>(
                    window.FindName("NarrativeGraphEditModeButton"));
                var scriptMapViewButton = Assert.IsType<Button>(
                    window.FindName("ScriptMapViewModeButton"));
                var scriptMapEditButton = Assert.IsType<Button>(
                    window.FindName("ScriptMapEditModeButton"));
                Assert.Equal(2, workspaceViewButton.BorderThickness.Left);
                Assert.False(workspaceEditButton.IsEnabled);
                Assert.False(narrativeGraphViewButton.IsEnabled);
                Assert.False(narrativeGraphEditButton.IsEnabled);
                Assert.False(scriptMapViewButton.IsEnabled);
                Assert.False(scriptMapEditButton.IsEnabled);
                var actorSearchButton = Assert.IsType<Button>(
                    header.FindName("ActorSearchButton"));
                var papyrusLibraryMenu = Assert.IsType<MenuItem>(
                    header.FindName("PapyrusLibraryMenuItem"));
                Assert.False(papyrusLibraryMenu.IsEnabled);
                var papyrusWindow = new PapyrusLibraryWindow(
                    new PapyrusKnowledgeRuntimeService(
                        Path.Combine(Path.GetTempPath(), "missing-library.json.gz")));
                Assert.True(papyrusWindow.MinWidth >= 860);
                Assert.True(papyrusWindow.MinHeight >= 540);
                Assert.IsType<CheckBox>(papyrusWindow.FindName(
                    "HideFragmentsCheckBox"));
                foreach (var comboName in new[]
                {
                    "KindComboBox", "ImplementationComboBox", "RuntimeComboBox",
                    "OriginComboBox", "EvidenceComboBox", "CompletenessComboBox",
                })
                {
                    var combo = Assert.IsType<ComboBox>(papyrusWindow.FindName(comboName));
                    Assert.All(combo.Items.Cast<object>(), item =>
                    {
                        Assert.DoesNotContain("FilterOption", item.ToString(),
                            StringComparison.Ordinal);
                        Assert.DoesNotContain("{", item.ToString(),
                            StringComparison.Ordinal);
                    });
                }
                papyrusWindow.Close();
                var sourceContextButton = Assert.IsType<Button>(
                    header.FindName("LoadActorSourceContextButton"));
                Assert.Equal("Actor Search", actorSearchButton.Content);
                Assert.False(sourceContextButton.IsEnabled);
                var setSelectedActor = typeof(MainWindow).GetMethod(
                    "SetSelectedActor",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(setSelectedActor);
                setSelectedActor.Invoke(window,
                [
                    new SkyrimActorSearchSelection(
                        SkyrimActorSelectionKind.ActorBaseIdentity,
                        "000123:Skyrim.esm",
                        "000123:Skyrim.esm",
                        "Skyrim.esm",
                        "Nazeem",
                        SkyrimActorRepresentation.UniqueActorConfirmed,
                        SkyrimActorSourceScope.DeclaredMaster),
                ]);
                Assert.Equal("Actor Search (Selected)", actorSearchButton.Content);
                Assert.Equal(2, actorSearchButton.BorderThickness.Left);
                Assert.Equal(
                    "Nazeem",
                    Assert.IsType<TextBox>(
                        header.FindName("SelectedActorTextBox")).Text);
                Assert.Equal("Load Source Context", sourceContextButton.Content);
                Assert.IsType<Button>(
                    header.FindName("ClearSelectedActorButton")).RaiseEvent(
                        new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("Actor Search", actorSearchButton.Content);
                var actorSourceWindow = new ActorSourceContextWindow(
                    new NeverInvokedActorSourceContextLoader(),
                    new SkyrimActorSourceContextRequest(
                        "000123:Skyrim.esm",
                        "000123:Skyrim.esm",
                        "Nazeem",
                        Path.Combine(Path.GetTempPath(), "Skyrim.esm"),
                        Path.GetTempPath()))
                ;
                actorSourceWindow.Show();
                actorSourceWindow.UpdateLayout();
                Assert.IsType<Border>(
                    actorSourceWindow.FindName("ConsentPanel"));
                Assert.IsType<ProgressBar>(
                    actorSourceWindow.FindName("LoadProgressBar"));
                Assert.IsType<TreeView>(
                    actorSourceWindow.FindName("DialogueTreeView"));
                Assert.IsType<Button>(
                    actorSourceWindow.FindName("CancelLoadButton"));
                actorSourceWindow.Close();
                Assert.IsType<TextBox>(
                    header.FindName("SelectedActorTextBox"));
                Assert.IsType<Button>(
                    header.FindName("ClearSelectedActorButton"));
                Assert.Equal(
                    "Plugin Persistent NPCs (0)",
                    Assert.IsType<Expander>(
                        window.FindName("NpcConnectionsExpander")).Header);
                Assert.IsType<Button>(
                    window.FindName("UndoQuestCreationButton"));
                Assert.IsType<Button>(
                    window.FindName("RedoQuestCreationButton"));
                Assert.IsType<TabItem>(
                    window.FindName("DialogueAuditTab"));
                Assert.True(Assert.IsType<DataGrid>(
                    window.FindName("DialogueAuditInfoGrid")).IsReadOnly);
                Assert.True(Assert.IsType<DataGrid>(
                    window.FindName("DialogueAuditSceneGrid")).IsReadOnly);
                Assert.Equal(
                    "Topic Info",
                    Assert.IsType<TabItem>(
                        window.FindName("TopicInfoTab")).Header);
                Assert.IsType<Button>(
                    window.FindName("TopicInfoShowGraphButton"));
                Assert.IsType<Button>(
                    window.FindName("TopicInfoShowTopologyButton"));
                Assert.IsType<Button>(
                    window.FindName("TopicInfoShowScriptMapButton"));
                var sourceInspectorView = new NarrativeNodeSourceView();
                Assert.IsType<Button>(sourceInspectorView.FindName(
                    "OpenSelectedTopicInfoButton"));
                var selectedItemsBinding = BindingOperations.GetBinding(
                    narrativeGraphEditor,
                    Nodify.NodifyEditor.SelectedItemsProperty);
                Assert.Equal(
                    nameof(NarrativeGraphViewData.SelectedNodes),
                    selectedItemsBinding?.Path?.Path);
                var undoButton = Assert.IsType<Button>(
                    window.FindName("UndoGraphActionButton"));
                var redoButton = Assert.IsType<Button>(
                    window.FindName("RedoGraphActionButton"));
                Assert.Equal(
                    nameof(NarrativeGraphViewData.UndoActionLabel),
                    BindingOperations.GetBinding(
                        undoButton,
                        ContentControl.ContentProperty)?.Path?.Path);
                Assert.Equal(
                    nameof(NarrativeGraphViewData.RedoActionLabel),
                    BindingOperations.GetBinding(
                        redoButton,
                        ContentControl.ContentProperty)?.Path?.Path);
                var layoutSelector = Assert.IsType<ComboBox>(
                    window.FindName("NarrativeGraphLayoutSelector"));
                Assert.Equal(
                    nameof(NarrativeGraphViewData.SelectedLayoutMode),
                    BindingOperations.GetBinding(
                        layoutSelector,
                        Selector.SelectedValueProperty)?.Path?.Path
                    ?? BindingOperations.GetBinding(
                        layoutSelector,
                        Selector.SelectedItemProperty)?.Path?.Path);
                Assert.IsType<Button>(
                    window.FindName("ApplyNarrativeGraphLayoutButton"));
                var readOnlyTextBoxes = FindLogicalDescendants<TextBox>(window)
                    .Where(textBox =>
                    {
                        var binding = BindingOperations.GetBinding(
                            textBox,
                            TextBox.TextProperty);
                        return binding?.Path?.Path is nameof(
                                NarrativeGraphViewData.SelectedNodeTitle)
                            or nameof(
                                NarrativeGraphViewData.SelectedNodeDialogueText)
                            or nameof(
                                NarrativeGraphViewData.SelectedNodeSummary)
                            or nameof(
                                NarrativeGraphViewData
                                    .SelectedInspectorSourceIdentity)
                            or nameof(
                                NarrativeGraphViewData
                                    .SelectedNodeEngineExpression);
                    })
                    .Distinct()
                    .ToArray();

                Assert.NotEmpty(readOnlyTextBoxes);
                Assert.All(
                    readOnlyTextBoxes,
                    textBox => Assert.Equal(
                        BindingMode.OneWay,
                        BindingOperations.GetBinding(
                            textBox,
                            TextBox.TextProperty)?.Mode));

                var source = new SkyrimTopologySourceIdentity(
                    "quest",
                    "HearthFires.esm",
                    SkyrimTopologySourceScope.PresentInSelectedPlugin);
                var topology = new SkyrimQuestTopology(
                    "quest",
                    [
                        new SkyrimTopologyElement(
                            source,
                            SkyrimTopologyElementKind.Quest,
                            "Test quest"),
                    ],
                    [],
                    new SkyrimQuestTopologyCompleteness(
                        true,
                        "Selected plugin",
                        []),
                    []);
                var projection = new SkyrimNarrativeProjection(
                    "quest",
                    [
                        new SkyrimNarrativeNode(
                            "entry",
                            SkyrimNarrativeNodeKind.DialogueEntry,
                            "Test topic",
                            [source],
                            SkyrimNarrativeSourceState.Resolved),
                    ],
                    [],
                    [],
                    true);
                var graph = new NarrativeGraphViewData(projection, topology);
                var document =
                    new SkyrimNarrativeAuthoringDocumentFactory().Create(
                        projection,
                        "HearthFires.esm",
                        null,
                        null,
                        graph.Nodes.ToDictionary(
                            node => node.ProjectionIdentifier,
                            node => new AuthoringPoint(
                                node.Location.X,
                                node.Location.Y)));
                var authoringSession = new AuthoringSession(document);
                graph.AttachAuthoringSession(authoringSession);
                graph.EnterEditMode();
                graph.SelectSingleNode(graph.FindNode("entry"));
                var panel = Assert.IsAssignableFrom<FrameworkElement>(
                    window.FindName("NarrativeGraphPanel"));
                var inspector = Assert.IsAssignableFrom<FrameworkElement>(
                    window.FindName("SelectedGraphNodeInspector"));
                var inspectorColumn = Assert.IsType<ColumnDefinition>(
                    window.FindName("InspectorColumn"));
                Assert.Equal(420, inspectorColumn.Width.Value);
                inspectorColumn.Width = new GridLength(405);

                panel.DataContext = graph;
                inspector.DataContext = graph;
                window.Show();
                window.UpdateLayout();
                Assert.Same(graph, compactStageSummary.DataContext);
                Assert.Same(graph, fullStageSummary.DataContext);
                graph.Inspector.SelectTab(InspectorTabKind.Details, 0);
                window.UpdateLayout();
                Assert.Single(
                    FindVisualDescendants<NarrativeNodeDetailsView>(
                        narrativeGraphInspector));
                Assert.Empty(
                    FindVisualDescendants<NarrativeNodeDraftView>(
                        narrativeGraphInspector));
                Assert.Empty(
                    FindVisualDescendants<NarrativeNodeSourceView>(
                        narrativeGraphInspector));

                graph.Inspector.SelectTab(InspectorTabKind.Source, 0);
                window.UpdateLayout();
                Assert.Empty(
                    FindVisualDescendants<NarrativeNodeDetailsView>(
                        narrativeGraphInspector));
                var activeSourceInspector = Assert.Single(
                    FindVisualDescendants<NarrativeNodeSourceView>(
                        narrativeGraphInspector));
                Assert.IsType<Button>(activeSourceInspector.FindName(
                    "OpenSelectedTopicInfoButton"));

                graph.Inspector.SelectTab(InspectorTabKind.Draft, 0);
                window.UpdateLayout();
                var activeDraftInspector = Assert.Single(
                    FindVisualDescendants<NarrativeNodeDraftView>(
                        narrativeGraphInspector));
                Assert.Empty(
                    FindVisualDescendants<NarrativeNodeSourceView>(
                        narrativeGraphInspector));
                activeDraftInspector.DataContext = new
                {
                    CanEditSelectedNode = true,
                    IsSelectedDialogueMenuNode = false,
                    IsSelectedNpcResponseNode = true,
                    IsSelectedPlayerChoiceNode = false,
                    IsSelectedConditionNode = false,
                    IsSelectedTerminalNode = false,
                    HasSelectedConditionGroup = false,
                };
                window.UpdateLayout();
                Assert.Single(FindVisualDescendants<NpcResponseDraftEditor>(
                    activeDraftInspector));
                Assert.Empty(FindVisualDescendants<PlayerChoiceDraftEditor>(
                    activeDraftInspector));

                activeDraftInspector.DataContext = new
                {
                    CanEditSelectedNode = true,
                    IsSelectedDialogueMenuNode = false,
                    IsSelectedNpcResponseNode = false,
                    IsSelectedPlayerChoiceNode = true,
                    IsSelectedConditionNode = false,
                    IsSelectedTerminalNode = false,
                    HasSelectedConditionGroup = false,
                };
                window.UpdateLayout();
                Assert.Empty(FindVisualDescendants<NpcResponseDraftEditor>(
                    activeDraftInspector));
                Assert.Single(FindVisualDescendants<PlayerChoiceDraftEditor>(
                    activeDraftInspector));

                activeDraftInspector.DataContext = new
                {
                    CanEditSelectedNode = true,
                    IsSelectedDialogueMenuNode = false,
                    IsSelectedNpcResponseNode = false,
                    IsSelectedPlayerChoiceNode = false,
                    IsSelectedConditionNode = true,
                    IsSelectedTerminalNode = false,
                    HasSelectedConditionGroup = false,
                };
                window.UpdateLayout();
                Assert.Single(FindVisualDescendants<ConditionDraftEditor>(
                    activeDraftInspector));
                Assert.Empty(FindVisualDescendants<PlayerChoiceDraftEditor>(
                    activeDraftInspector));

                activeDraftInspector.DataContext = new
                {
                    CanEditSelectedNode = true,
                    IsSelectedDialogueMenuNode = false,
                    IsSelectedNpcResponseNode = false,
                    IsSelectedPlayerChoiceNode = false,
                    IsSelectedConditionNode = false,
                    IsSelectedTerminalNode = true,
                    HasSelectedConditionGroup = false,
                };
                window.UpdateLayout();
                Assert.Empty(FindVisualDescendants<ConditionDraftEditor>(
                    activeDraftInspector));
                Assert.Single(FindVisualDescendants<TerminalDraftEditor>(
                    activeDraftInspector));
                activeDraftInspector.ClearValue(FrameworkElement.DataContextProperty);
                narrativeGraphInspector.DataContext =
                    new DraftNarrativeGraphViewData(document, authoringSession);
                window.UpdateLayout();
                Assert.Equal(
                    InspectorTabKind.Draft,
                    narrativeGraphInspector.ActiveTab);
                Assert.Single(FindVisualDescendants<NarrativeNodeDraftView>(
                    narrativeGraphInspector));
                narrativeGraphInspector.DataContext = graph;
                var editingGraph = InspectorViewDataTests.CreateDialogueGraph();
                editingGraph.EnterEditMode();
                editingGraph.SelectedNode = editingGraph.FindNode("response");
                editingGraph.Inspector.SelectTab(InspectorTabKind.Draft, 0);
                narrativeGraphInspector.DataContext = editingGraph;
                window.UpdateLayout();
                var dialogueEditor = Assert.Single(
                    FindVisualDescendants<TextBox>(narrativeGraphInspector),
                    box => BindingOperations.GetBinding(box, TextBox.TextProperty)
                        ?.Path?.Path == "SelectedDraftDialogueText");
                Assert.True(dialogueEditor.IsEnabled, "Dialogue editor must be enabled");
                Assert.True(dialogueEditor.IsVisible, "Dialogue editor must be visible");
                dialogueEditor.Focus();
                Assert.True(dialogueEditor.IsKeyboardFocused);
                dialogueEditor.Text = "Committed before selection changes";
                Assert.Equal("Original response", editingGraph.SelectedDraftDialogueText);
                var response = editingGraph.SelectedNode;
                editingGraph.SelectedNode = null;
                editingGraph.SelectedNode = response;
                Assert.Equal("Committed before selection changes", editingGraph.SelectedDraftDialogueText);
                Assert.True(editingGraph.Undo());
                Assert.Equal("Original response", editingGraph.SelectedDraftDialogueText);
                Assert.True(editingGraph.Redo());
                Assert.Same(response, editingGraph.SelectedNode);

                window.UpdateLayout();
                dialogueEditor = Assert.Single(
                    FindVisualDescendants<TextBox>(narrativeGraphInspector),
                    box => BindingOperations.GetBinding(box, TextBox.TextProperty)
                        ?.Path?.Path == "SelectedDraftDialogueText");
                dialogueEditor.Focus();
                Assert.True(dialogueEditor.IsKeyboardFocused);
                dialogueEditor.Text = "Committed before tab changes";
                editingGraph.Inspector.SelectTab(InspectorTabKind.Source, 0);
                Assert.Equal("Committed before tab changes", editingGraph.SelectedDraftDialogueText);
                window.UpdateLayout();
                Assert.Empty(FindVisualDescendants<NarrativeNodeDraftView>(narrativeGraphInspector));

                var requestOnlyInspector = new NarrativeGraphInspectorView();
                var requests = new List<NarrativeGraphInspectorActionEventArgs>();
                requestOnlyInspector.ActionRequested += (_, args) => requests.Add(args);
                foreach (var action in Enum.GetValues<NarrativeGraphInspectorActionKind>())
                {
                    var previousCount = requests.Count;
                    requestOnlyInspector.Request(action, connectionId: "connection-under-test");
                    Assert.Equal(previousCount + 1, requests.Count);
                    Assert.Equal(action, requests[^1].Kind);
                    Assert.Equal("connection-under-test", requests[^1].ConnectionId);
                }

                narrativeGraphInspector.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                narrativeGraphInspector.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                editingGraph.Inspector.SelectTab(InspectorTabKind.Source, 0);
                window.UpdateLayout();
                Assert.Equal(InspectorTabKind.Source, narrativeGraphInspector.ActiveTab);
                Assert.Single(FindVisualDescendants<NarrativeNodeSourceView>(narrativeGraphInspector));
                narrativeGraphInspector.DataContext = graph;
                editingGraph.Inspector.SelectTab(InspectorTabKind.Details, 0);
                Assert.Equal(graph.Inspector.SelectedTab, narrativeGraphInspector.ActiveTab);
                var papyrusSource =
                    "Scriptname Test\nFunction Work()\n  SetStage(10)\nEndFunction\n"
                    + string.Join('\n', Enumerable.Repeat("; padding", 100));
                var callOffset = papyrusSource.IndexOf(
                    "SetStage",
                    StringComparison.Ordinal);
                var callEvidence = new SkyrimPapyrusCallEvidence(
                    0,
                    "SetStage(...)",
                    "SetStage",
                    "Quest",
                    SkyrimPapyrusReferenceState.Inherited,
                    "bool Function SetStage(int stage)",
                    3,
                    3,
                    callOffset,
                    "SetStage(10)".Length,
                    null);
                var sourceCalls = Enumerable.Range(0, 80)
                    .Select(index => callEvidence with
                    {
                        SourceOrder = index,
                        DisplayExpression = $"SetStage({index})",
                    })
                    .ToArray();
                var sourceAnalysis = new SkyrimPapyrusSourceAnalysis(
                    "Test",
                    "HASH",
                    true,
                    "Test",
                    null,
                    PapyrusCatalogState.Loaded,
                    "catalog.json",
                    [],
                    sourceCalls,
                    null,
                    ["Source order does not prove runtime execution."],
                    SkyrimPapyrusAnalysisCompleteness.Complete,
                    TimeSpan.FromMilliseconds(1));
                var scriptSourceWindow = new ScriptSourceWindow(
                    "Test",
                    "Test.psc",
                    papyrusSource,
                    canEdit: true,
                    analysisFactory: _ => Task.FromResult(sourceAnalysis))
                {
                    Owner = window,
                };
                scriptSourceWindow.Show();
                scriptSourceWindow.UpdateLayout();
                Assert.Same(sourceAnalysis, scriptSourceWindow.Analysis);
                Assert.Equal(
                    "PluginBench draft text",
                    scriptSourceWindow.Analysis!.SourceKind);
                Assert.Equal(104,
                    scriptSourceWindow.LineNumberText.Split('\n').Length);
                var lineNumberScrollViewer = Assert.IsType<ScrollViewer>(
                    scriptSourceWindow.FindName("LineNumberScrollViewer"));
                var sourceCallList = Assert.IsType<ListBox>(
                    scriptSourceWindow.FindName("CallList"));
                sourceCallList.SelectedItem = sourceCalls[0];
                var sourceEditor = Assert.IsType<TextBox>(
                    scriptSourceWindow.FindName("SourceTextBox"));
                Assert.Equal(callOffset, sourceEditor.SelectionStart);
                Assert.Equal("SetStage(10)".Length, sourceEditor.SelectionLength);
                sourceEditor.ScrollToLine(90);
                scriptSourceWindow.UpdateLayout();
                Assert.True(lineNumberScrollViewer.VerticalOffset > 0);
                var analysisScrollViewer = Assert.IsType<ScrollViewer>(
                    scriptSourceWindow.FindName("AnalysisScrollViewer"));
                sourceCallList.RaiseEvent(new MouseWheelEventArgs(
                    Mouse.PrimaryDevice,
                    Environment.TickCount,
                    -120)
                {
                    RoutedEvent = UIElement.PreviewMouseWheelEvent,
                });
                scriptSourceWindow.UpdateLayout();
                Assert.True(analysisScrollViewer.VerticalOffset > 0);
                scriptSourceWindow.Close();

                CancellationToken pendingAnalysisToken = default;
                var pendingAnalysis =
                    new TaskCompletionSource<SkyrimPapyrusSourceAnalysis>(
                        TaskCreationOptions.RunContinuationsAsynchronously);
                var pendingSourceWindow = new ScriptSourceWindow(
                    "Pending",
                    "Pending.psc",
                    "Scriptname Pending",
                    canEdit: false,
                    analysisFactory: cancellationToken =>
                    {
                        pendingAnalysisToken = cancellationToken;
                        return pendingAnalysis.Task;
                    })
                {
                    Owner = window,
                };
                pendingSourceWindow.Show();
                Assert.True(pendingSourceWindow.IsAnalysisLoading);
                pendingSourceWindow.Close();
                Assert.True(pendingAnalysisToken.IsCancellationRequested);
                var flowSettingsPath = Path.Combine(
                    Path.GetDirectoryName(settingsPath)!,
                    "narrative-flow-ui.json");
                var flowWindow = new NarrativeFlowEditorWindow(
                    authoringSession,
                    new NarrativeFlowEditorSettingsStore(flowSettingsPath))
                {
                    Owner = window,
                };
                flowWindow.Show();
                flowWindow.UpdateLayout();
                Assert.True(Assert.IsType<Expander>(
                    flowWindow.FindName("ConversationGuideExpander")).IsExpanded);
                Assert.NotEmpty(Assert.IsType<ComboBox>(
                    flowWindow.FindName("PlacementBox")).Items);
                Assert.IsType<NarrativeFlowChoice<DialoguePlacementKind>>(
                    Assert.IsType<ComboBox>(
                        flowWindow.FindName("PlacementBox")).Items[0]);
                Assert.False(string.IsNullOrWhiteSpace(
                    Assert.IsType<TextBlock>(
                        flowWindow.FindName("NextStepText")).Text));
                flowWindow.Close();
                Assert.True(File.Exists(flowSettingsPath));
                var newQuestWindow = new NewQuestWindow(
                    null,
                    () => Task.FromResult<SkyrimActorSearchSelection?>(null))
                {
                    Owner = window,
                };
                newQuestWindow.Show();
                newQuestWindow.UpdateLayout();
                var authoringKeyDisclaimer = Assert.IsType<Border>(
                    newQuestWindow.FindName("AuthoringKeyDisclaimer"));
                var actionButtonsPanel = Assert.IsType<StackPanel>(
                    newQuestWindow.FindName("ActionButtonsPanel"));
                Assert.Equal(Visibility.Visible, authoringKeyDisclaimer.Visibility);
                Assert.True(authoringKeyDisclaimer.ActualHeight > 0);
                Assert.True(
                    authoringKeyDisclaimer.TranslatePoint(
                        new Point(0, authoringKeyDisclaimer.ActualHeight),
                        newQuestWindow).Y
                    <= actionButtonsPanel.TranslatePoint(
                        new Point(0, 0),
                        newQuestWindow).Y);
                newQuestWindow.Close();
                var applicationMenu = Assert.IsType<Menu>(
                    header.FindName("ApplicationMenu"));
                var codeSourceMenu = Assert.IsType<MenuItem>(
                    header.FindName("CodeSourceMenuItem"));
                Assert.Equal("_Code Source", codeSourceMenu.Header);
                Assert.IsType<MenuItem>(
                    header.FindName("SetPapyrusLibrariesMenuItem"));
                Assert.IsType<MenuItem>(
                    header.FindName("ScanCodeSourceDirectoryMenuItem"));
                Assert.False(Assert.IsType<MenuItem>(
                    header.FindName("OtherCodeSourceProvidersPlaceholder"))
                    .IsEnabled);
                var viewMenuItem = Assert.IsType<MenuItem>(
                    header.FindName("ViewMenuItem"));
                var panelBackground = Assert.IsType<SolidColorBrush>(
                    application.FindResource("Brush.PanelBackground"));
                Assert.Equal(
                    panelBackground.Color,
                    Assert.IsType<SolidColorBrush>(
                        applicationMenu.Background).Color);
                viewMenuItem.IsSubmenuOpen = true;
                window.UpdateLayout();
                var menuPopup = Assert.IsType<Popup>(
                    viewMenuItem.Template.FindName(
                        "PART_Popup",
                        viewMenuItem));
                Assert.True(menuPopup.IsOpen);
                Assert.Equal(
                    panelBackground.Color,
                    Assert.IsType<SolidColorBrush>(
                        Assert.IsType<Border>(menuPopup.Child).Background).Color);
                viewMenuItem.IsSubmenuOpen = false;
                var sourceSelectionPanel = Assert.IsType<Grid>(
                    header.FindName("SourceSelectionPanel"));
                var sourceSelectionToggle = Assert.IsType<Button>(
                    header.FindName("SourceSelectionToggleButton"));
                var sourceSelectionMenuItem = Assert.IsType<MenuItem>(
                    header.FindName("SourceSelectionMenuItem"));
                Assert.Equal(Visibility.Visible, sourceSelectionPanel.Visibility);
                Assert.NotNull(ButtonIcon.GetGeometry(sourceSelectionToggle));
                sourceSelectionToggle.RaiseEvent(
                    new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(
                    Visibility.Collapsed,
                    sourceSelectionPanel.Visibility);
                Assert.Equal("Show Paths", sourceSelectionToggle.Content);
                Assert.Equal(
                    "Show Plugin and Data Paths",
                    sourceSelectionMenuItem.Header);
                sourceSelectionToggle.RaiseEvent(
                    new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Visible, sourceSelectionPanel.Visibility);
                var dialogueAuditTab = Assert.IsType<TabItem>(
                    window.FindName("DialogueAuditTab"));
                var dialogueAuditGrid = Assert.IsType<DataGrid>(
                    window.FindName("DialogueAuditInfoGrid"));
                var auditInfo = new
                {
                    SourceIdentity = "000001:Audit.esp",
                    GraphInclusionReason = "Runtime template test",
                    Ownership = new[] { "Quest" },
                    PreviousInfoIdentity = (string?)null,
                    PredecessorStatus = "Absent",
                    SharedResponseDataIdentity = (string?)null,
                    TopicContinuations = new[]
                    {
                        new
                        {
                            RelationshipKind = "LinkTo",
                            TargetIdentity = "000002:Audit.esp",
                        },
                    },
                    SpeakerDisplay = "Speaker",
                    SpeakerEvidence = "ExplicitNpc",
                    ConditionGroupState = "Absent",
                    IsGoodbye = false,
                    TerminalStatus = "Continuation evidence is present.",
                    HasVirtualMachineAdapter = false,
                    ResponseLines = new[]
                    {
                        new
                        {
                            SourceOrder = 0,
                            Text = "Audited response",
                            LocalizationState = "Resolved",
                        },
                    },
                    Diagnostics = Array.Empty<object>(),
                };
                dialogueAuditGrid.ItemsSource = new[] { auditInfo };
                dialogueAuditGrid.SelectedItem = auditInfo;
                Assert.IsType<TabControl>(
                    window.FindName("WorkspaceTabControl")).SelectedItem =
                    dialogueAuditTab;
                window.UpdateLayout();
                Assert.True(dialogueAuditTab.IsSelected);
                Assert.Equal(405, inspectorColumn.Width.Value);
                Assert.True(graph.IsEditMode);
                Assert.NotEmpty(graph.SelectedAuthoringPins);
                var elevatedBackground = Assert.IsType<SolidColorBrush>(
                    application.FindResource("Brush.ElevatedBackground"));
                var checkBoxStyle = Assert.IsType<Style>(
                    application.FindResource(typeof(CheckBox)));
                Assert.Contains(checkBoxStyle.Setters.OfType<Setter>(), setter =>
                    setter.Property == Control.ForegroundProperty);
                var minimapToggle = Assert.IsType<ToggleButton>(
                    window.FindName("MinimapToggleButton"));
                var stageSelector = Assert.IsType<ComboBox>(
                    window.FindName("QuestStageFocusComboBox"));
                var enhancedConnectionsToggle = Assert.IsType<ToggleButton>(
                    window.FindName("EnhancedGraphConnectionsToggleButton"));
                var enhancedConnectionsMenu = Assert.IsType<MenuItem>(
                    header.FindName("EnhancedGraphConnectionsMenuItem"));
                Assert.True(enhancedConnectionsToggle.IsChecked);
                Assert.True(enhancedConnectionsMenu.IsChecked);
                Assert.False(minimapToggle.IsChecked);
                minimapToggle.IsChecked = true;
                minimapToggle.RaiseEvent(
                    new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.True(graph.IsMinimapVisible);

                var nextSource = new SkyrimTopologySourceIdentity(
                    "next-quest",
                    "HearthFires.esm",
                    SkyrimTopologySourceScope.PresentInSelectedPlugin);
                var nextTopology = new SkyrimQuestTopology(
                    nextSource.Identifier,
                    [new SkyrimTopologyElement(
                        nextSource,
                        SkyrimTopologyElementKind.Quest,
                        "Next quest")],
                    [],
                    new SkyrimQuestTopologyCompleteness(
                        true,
                        "Selected plugin",
                        []),
                    []);
                var nextProjection = new SkyrimNarrativeProjection(
                    nextSource.Identifier,
                    [new SkyrimNarrativeNode(
                        "next-entry",
                        SkyrimNarrativeNodeKind.DialogueEntry,
                        "Next topic",
                        [nextSource],
                        SkyrimNarrativeSourceState.Resolved)],
                    [],
                    [],
                    true);
                typeof(MainWindow).GetMethod(
                        "ShowNarrativeGraph",
                        BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(window, [nextProjection, nextTopology]);
                var nextGraph = Assert.IsType<NarrativeGraphViewData>(
                    panel.DataContext);
                Assert.True(nextGraph.IsMinimapVisible);
                Assert.True(minimapToggle.IsChecked);

                enhancedConnectionsToggle.IsChecked = false;
                enhancedConnectionsToggle.RaiseEvent(
                    new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.False(nextGraph.UseEnhancedConnections);
                Assert.False(enhancedConnectionsMenu.IsChecked);
                Assert.Equal(
                    elevatedBackground.Color,
                    Assert.IsType<SolidColorBrush>(
                        minimapToggle.Background).Color);
                Assert.Equal(
                    elevatedBackground.Color,
                    Assert.IsType<SolidColorBrush>(
                        stageSelector.Background).Color);
                Assert.NotNull(minimapToggle.Template);
                Assert.NotNull(stageSelector.Template);

                var undockButton = Assert.IsType<Button>(
                    window.FindName("UndockDiagnosticsButton"));
                undockButton.RaiseEvent(
                    new RoutedEventArgs(Button.ClickEvent));
                var diagnosticsWindow = Assert.Single(
                    window.OwnedWindows.Cast<Window>());
                Assert.IsType<DiagnosticsWindow>(diagnosticsWindow);
                Assert.Equal(
                    ResizeMode.CanResizeWithGrip,
                    diagnosticsWindow.ResizeMode);
                Assert.Equal(
                    Visibility.Collapsed,
                    Assert.IsType<Border>(
                        window.FindName("DiagnosticsPanel")).Visibility);

                var dockButton = Assert.IsType<Button>(
                    diagnosticsWindow.FindName("DockButton"));
                dockButton.RaiseEvent(
                    new RoutedEventArgs(Button.ClickEvent));
                Assert.Empty(window.OwnedWindows.Cast<Window>());
                Assert.Equal(
                    Visibility.Visible,
                    Assert.IsType<Border>(
                        window.FindName("DiagnosticsPanel")).Visibility);

                window.Close();
                var savedLayout = new InspectorLayoutSettingsStore(settingsPath)
                    .Load();
                Assert.Equal(405, savedLayout.InspectorWidth);
                Assert.False(savedLayout.UseEnhancedGraphConnections);
                Assert.True(savedLayout.ShowNarrativeGraphMinimap);
                application.Shutdown();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                Environment.SetEnvironmentVariable(
                    "NARRATIVE_WORKBENCH_UI_SETTINGS",
                    null);
                Environment.SetEnvironmentVariable(
                    CodeSourceSettingsStore.OverrideEnvironmentVariable,
                    null);
                var directory = Path.GetDirectoryName(settingsPath);
                if (directory is not null && Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static IEnumerable<T> FindVisualDescendants<T>(
        DependencyObject root)
        where T : DependencyObject
    {
        if (root is T match)
        {
            yield return match;
        }

        for (var index = 0;
             index < VisualTreeHelper.GetChildrenCount(root);
             index++)
        {
            foreach (var descendant in FindVisualDescendants<T>(
                         VisualTreeHelper.GetChild(root, index)))
            {
                yield return descendant;
            }
        }
    }

    private static IEnumerable<T> FindLogicalDescendants<T>(
        DependencyObject root)
        where T : class
    {
        if (root is T match)
        {
            yield return match;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(root).Cast<object>())
        {
            if (child is T childMatch)
            {
                yield return childMatch;
            }
            if (child is DependencyObject dependencyObject)
            {
                foreach (var descendant in FindLogicalDescendants<T>(
                    dependencyObject))
                {
                    yield return descendant;
                }
            }
            else if (child is IEnumerable enumerable and not string)
            {
                foreach (var item in enumerable.OfType<DependencyObject>())
                {
                    foreach (var descendant in FindLogicalDescendants<T>(item))
                    {
                        yield return descendant;
                    }
                }
            }
        }
    }

    private sealed class NeverInvokedActorSourceContextLoader
        : ISkyrimActorSourceContextLoader
    {
        public Task<SkyrimActorSourceContextResult> LoadAsync(
            SkyrimActorSourceContextRequest request,
            IProgress<SkyrimActorSourceContextProgress>? progress = null,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The binding test does not load source context.");
    }
}
