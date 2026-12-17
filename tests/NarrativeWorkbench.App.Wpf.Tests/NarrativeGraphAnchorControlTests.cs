using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using NarrativeWorkbench.Authoring;
using Nodify;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class NarrativeGraphAnchorControlTests
{
    [Fact]
    public void PassiveUnconnectedPinTracksContainerMovement()
    {
        RunSta(() =>
        {
            var definition = new NarrativeAuthoringNode(
                "response", null, AuthoringNodeKind.NpcResponse, "Response",
                new AuthoringPoint(100, 80), false, AuthoringChangeState.New, [],
                AuthoringPinRegistry.Default.GetPins(
                    AuthoringNodeKind.NpcResponse, false, false));
            var node = new NarrativeGraphNodeViewData(definition);
            node.BindAuthoringState(definition, false);
            var pin = node.OutputPins.Single(value => value.PinId == "continue");
            var anchor = new NarrativeGraphPassivePinAnchor
            {
                Width = 1,
                Height = 1,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                DataContext = pin,
            };
            var content = new Grid { Width = 180, Height = 90 };
            content.Children.Add(anchor);
            var editor = new NodifyEditor();
            var container = new ItemContainer(editor)
            {
                Width = 180,
                Height = 90,
                Location = new Point(100, 80),
                Content = content,
            };
            var window = new Window
            {
                Width = 320,
                Height = 220,
                Content = container,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };

            window.Show();
            window.UpdateLayout();
            var original = pin.Anchor;

            Assert.Equal(0, pin.ConnectionCount);
            Assert.False(pin.IsConnected);
            Assert.True(pin.HasValidAnchor);
            Assert.Equal(
                NarrativeGraphPinAnchorProviderKind.Passive,
                pin.AnchorProvider);

            pin.SetConnectionCount(3);
            Assert.True(pin.IsConnected);
            Assert.Equal(original, pin.Anchor);
            pin.SetConnectionCount(0);
            Assert.True(pin.HasValidAnchor);

            container.Location = new Point(150, 115);
            window.UpdateLayout();

            Assert.Equal(original.X + 50, pin.Anchor.X, 6);
            Assert.Equal(original.Y + 35, pin.Anchor.Y, 6);
            Assert.Equal(
                NarrativeGraphPinAnchorProviderKind.Passive,
                pin.AnchorProvider);
            window.Close();
        });
    }

    [Fact]
    public void RenderedConnectionConsumesSemanticPinGraphCoordinates()
    {
        RunSta(() =>
        {
            var sourceDefinition = new NarrativeAuthoringNode(
                "source", null, AuthoringNodeKind.NpcResponse, "Response",
                new AuthoringPoint(20, 30), false, AuthoringChangeState.New, [],
                AuthoringPinRegistry.Default.GetPins(
                    AuthoringNodeKind.NpcResponse, false, true));
            var targetDefinition = new NarrativeAuthoringNode(
                "target", null, AuthoringNodeKind.Terminal, "Terminal",
                new AuthoringPoint(300, 100), false, AuthoringChangeState.New, [],
                AuthoringPinRegistry.Default.GetPins(
                    AuthoringNodeKind.Terminal, true, false));
            var source = new NarrativeGraphNodeViewData(sourceDefinition);
            var target = new NarrativeGraphNodeViewData(targetDefinition);
            source.BindAuthoringState(sourceDefinition, false);
            target.BindAuthoringState(targetDefinition, false);
            var relationship = new NarrativeAuthoringConnection(
                "edge", null, "source", "continue", "target", "end-flow",
                null, false, AuthoringChangeState.New, []);
            var connection = new NarrativeGraphConnectionViewData(
                relationship, source, target);
            var sourceAnchor = new NarrativeGraphPassivePinAnchor
            {
                DataContext = connection.SourceEndpoint.Pin,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var targetAnchor = new NarrativeGraphPassivePinAnchor
            {
                DataContext = connection.TargetEndpoint.Pin,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var sourceContent = new Grid { Width = 180, Height = 90 };
            sourceContent.Children.Add(sourceAnchor);
            var targetContent = new Grid { Width = 180, Height = 90 };
            targetContent.Children.Add(targetAnchor);
            var editor = new NodifyEditor();
            var sourceContainer = new ItemContainer(editor)
            {
                Width = 180,
                Height = 90,
                Location = new Point(20, 30),
                Content = sourceContent,
            };
            var targetContainer = new ItemContainer(editor)
            {
                Width = 180,
                Height = 90,
                Location = new Point(300, 100),
                Content = targetContent,
            };
            var rendered = new NarrativeGraphConnection
            {
                DataContext = connection,
            };
            BindingOperations.SetBinding(
                rendered,
                BaseConnection.SourceProperty,
                new Binding("SourceEndpoint.Anchor"));
            BindingOperations.SetBinding(
                rendered,
                BaseConnection.TargetProperty,
                new Binding("TargetEndpoint.Anchor"));
            var panel = new Grid();
            panel.Children.Add(rendered);
            panel.Children.Add(sourceContainer);
            panel.Children.Add(targetContainer);
            var window = new Window
            {
                Width = 600,
                Height = 320,
                Content = panel,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };

            window.Show();
            window.UpdateLayout();

            Assert.True(connection.HasValidEndpoints);
            Assert.Equal(connection.SourceEndpoint.Anchor, rendered.Source);
            Assert.Equal(connection.TargetEndpoint.Anchor, rendered.Target);
            var sourceBefore = rendered.Source;

            sourceContainer.Location += new Vector(35, 20);
            window.UpdateLayout();

            Assert.Equal(sourceBefore + new Vector(35, 20), rendered.Source);
            Assert.Equal(connection.SourceEndpoint.Anchor, rendered.Source);
            Assert.Equal(connection.TargetEndpoint.Anchor, rendered.Target);
            window.Close();
        });
    }

    [Fact]
    public void ArrangedUnconnectedPinTracksContainerMovement()
    {
        RunSta(() =>
        {
            var connector = new NarrativeGraphPinConnector
            {
                Width = 12,
                Height = 12,
                IsConnected = false,
            };
            var content = new Grid
            {
                Width = 180,
                Height = 90,
            };
            content.Children.Add(connector);
            var editor = new NodifyEditor();
            var container = new ItemContainer(editor)
            {
                Width = 180,
                Height = 90,
                Location = new Point(100, 80),
                Content = content,
            };
            var window = new Window
            {
                Width = 320,
                Height = 220,
                Content = container,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };

            window.Show();
            window.UpdateLayout();
            var original = connector.Anchor;

            Assert.True(connector.HasMeasuredAnchor);
            Assert.False(connector.IsConnected);

            container.Location = new Point(150, 115);
            window.UpdateLayout();

            Assert.Equal(original.X + 50, connector.Anchor.X, 6);
            Assert.Equal(original.Y + 35, connector.Anchor.Y, 6);
            window.Close();
        });
    }

    [Fact]
    public void CompoundSelectedPathPinUsesInteractiveThenPassiveGeometry()
    {
        RunSta(() =>
        {
            var menuDefinition = new NarrativeAuthoringNode(
                "menu", null, AuthoringNodeKind.DialogueMenu, "Menu",
                new AuthoringPoint(100, 80), false, AuthoringChangeState.New, [],
                AuthoringPinRegistry.Default.GetPins(
                    AuthoringNodeKind.DialogueMenu, true, false));
            var choiceDefinition = new NarrativeAuthoringNode(
                "choice", null, AuthoringNodeKind.PlayerChoice, "Choice",
                new AuthoringPoint(400, 80), false, AuthoringChangeState.New, [],
                AuthoringPinRegistry.Default.GetPins(
                    AuthoringNodeKind.PlayerChoice, true, true));
            var menuNode = new NarrativeGraphNodeViewData(menuDefinition);
            var choiceNode = new NarrativeGraphNodeViewData(choiceDefinition);
            menuNode.BindAuthoringState(menuDefinition, true);
            choiceNode.BindAuthoringState(choiceDefinition, true);
            choiceNode.SetEmbeddedChoice(true, true);
            var row = new NarrativeGraphMenuChoiceViewData(
                choiceNode,
                menuNode,
                1,
                DialogueChoiceReofferPolicy.Unspecified,
                DialogueMenuOrderBasis.AuthorDefined);
            var pin = Assert.Single(row.OutputPins);
            var connector = new NarrativeGraphMenuChoicePinConnector
            {
                Width = 12,
                Height = 12,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                DataContext = pin,
                MenuChoice = row,
            };
            var content = new Grid { Width = 180, Height = 90 };
            content.Children.Add(connector);
            var editor = new NodifyEditor();
            var container = new ItemContainer(editor)
            {
                Width = 180,
                Height = 90,
                Location = menuNode.Location,
                Content = content,
            };
            var window = new Window
            {
                Width = 320,
                Height = 220,
                Content = container,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };

            window.Show();
            window.UpdateLayout();
            var expandedAnchor = pin.Anchor;
            Assert.True(pin.HasValidAnchor);
            Assert.Equal(connector.Anchor, pin.Anchor);
            Assert.Equal(
                NarrativeGraphPinAnchorProviderKind.Interactive,
                pin.AnchorProvider);

            connector.Visibility = Visibility.Collapsed;
            window.UpdateLayout();
            Assert.True(pin.HasValidAnchor);
            Assert.Equal(expandedAnchor, pin.Anchor);
            Assert.Equal(
                NarrativeGraphPinAnchorProviderKind.Passive,
                pin.AnchorProvider);

            var delta = new Vector(50, 35);
            menuNode.Location += delta;
            container.Location += delta;
            window.UpdateLayout();
            Assert.Equal(expandedAnchor + delta, pin.Anchor);

            connector.Visibility = Visibility.Visible;
            window.UpdateLayout();
            Assert.True(pin.HasValidAnchor);
            Assert.Equal(connector.Anchor, pin.Anchor);
            Assert.Equal(expandedAnchor + delta, pin.Anchor);
            Assert.Equal(
                NarrativeGraphPinAnchorProviderKind.Interactive,
                pin.AnchorProvider);

            row.Dispose();
            window.Close();
        });
    }

    [Fact]
    public void CompoundRowDoesNotAdoptStandaloneChoiceNodeAnchor()
    {
        var menuDefinition = new NarrativeAuthoringNode(
            "menu", null, AuthoringNodeKind.DialogueMenu, "Menu",
            new AuthoringPoint(100, 80), false, AuthoringChangeState.New, [],
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.DialogueMenu, true, false));
        var choiceDefinition = new NarrativeAuthoringNode(
            "choice", null, AuthoringNodeKind.PlayerChoice, "Choice",
            new AuthoringPoint(700, 420), false, AuthoringChangeState.New, [],
            AuthoringPinRegistry.Default.GetPins(
                AuthoringNodeKind.PlayerChoice, true, true));
        var menuNode = new NarrativeGraphNodeViewData(menuDefinition);
        var choiceNode = new NarrativeGraphNodeViewData(choiceDefinition);
        choiceNode.SetEmbeddedChoice(true, true);
        var pin = choiceNode.AuthoringPins.Single(value =>
            value.Definition.Semantic == AuthoringPinSemantic.SelectedPath);
        var standaloneProvider = new object();
        var staleStandaloneAnchor = new Point(880, 475);
        pin.SetPassiveAnchor(standaloneProvider, staleStandaloneAnchor);

        using var row = new NarrativeGraphMenuChoiceViewData(
            choiceNode,
            menuNode,
            1,
            DialogueChoiceReofferPolicy.Unspecified,
            DialogueMenuOrderBasis.AuthorDefined);

        Assert.False(row.HasValidAnchor);
        Assert.Equal(staleStandaloneAnchor, pin.Anchor);

        var measuredRowAnchor = new Point(430, 155);
        row.PublishRowAnchor(pin, measuredRowAnchor);

        Assert.True(row.HasValidAnchor);
        Assert.Equal(measuredRowAnchor, pin.Anchor);
    }

    private static void RunSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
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
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
