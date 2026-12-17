using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf.Tests;

[CollectionDefinition("Wpf UI", DisableParallelization = true)]
public sealed class WpfUiCollection;

[Collection("Wpf UI")]
public sealed class WorkspaceHeaderViewTests
{
    [Fact]
    public void ModeClickRaisesOneTypedRequestAndStateIsPresentationOnly()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current is null)
                {
                    var application = new App();
                    application.InitializeComponent();
                }
                var header = new WorkspaceHeaderView
                {
                    Presentation = new WorkspaceHeaderPresentationState(
                        Commands: new WorkspaceHeaderCommandAvailability(
                            CanEnterEdit: true)),
                };
                var requests = new List<WorkspaceHeaderRequest>();
                header.RequestRaised += (_, args) => requests.Add(args.Request);

                Assert.Equal(GraphInteractionMode.View, header.CommittedMode);
                var edit = Assert.IsType<Button>(
                    header.FindName("WorkspaceEditModeButton"));
                edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                var request = Assert.Single(requests);
                Assert.Equal(
                    GraphInteractionMode.Edit,
                    Assert.IsType<WorkspaceHeaderModeRequest>(request).Mode);
                Assert.Equal(GraphInteractionMode.View, header.CommittedMode);

                header.CommittedMode = GraphInteractionMode.Edit;
                Assert.Equal(GraphInteractionMode.Edit, header.CommittedMode);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void RecreatedHeaderAcceptsStateWithoutRaisingRequests()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current is null)
                {
                    var application = new App();
                    application.InitializeComponent();
                }
                var state = new WorkspaceHeaderPresentationState(
                    IsLoading: false,
                    Commands: new WorkspaceHeaderCommandAvailability(
                        CanLoad: true),
                    Search: new WorkspaceHeaderSearchPresentation(
                        Visibility.Visible));
                var header = new WorkspaceHeaderView();
                var requestCount = 0;
                header.RequestRaised += (_, _) => requestCount++;
                header.PluginPath = "C:\\Plugins\\Example.esp";
                header.DataDirectory = "C:\\Skyrim\\Data";
                header.SearchQuery = "dialogue";
                header.SearchResults = Array.Empty<WorkspaceSearchResult>();
                header.Presentation = state;

                var recreated = new WorkspaceHeaderView
                {
                    PluginPath = header.PluginPath,
                    DataDirectory = header.DataDirectory,
                    SearchQuery = header.SearchQuery,
                    SearchResults = header.SearchResults,
                    CommittedMode = GraphInteractionMode.Edit,
                    Presentation = state,
                };
                Assert.Equal(header.PluginPath, recreated.PluginPath);
                Assert.Equal(header.DataDirectory, recreated.DataDirectory);
                Assert.Equal(header.SearchQuery, recreated.SearchQuery);
                Assert.Same(state, recreated.Presentation);
                Assert.Equal(0, requestCount);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
