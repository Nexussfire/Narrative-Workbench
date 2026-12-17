using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.Authoring.Tests;

public sealed class AuthoringDocumentTests
{
    [Fact]
    public void ModeTransitionsAreDeterministicAndDoNotDuplicateDocument()
    {
        var document = CreateDocument();
        var session = new AuthoringSession(document);

        session.EnterEditMode();
        session.EnterEditMode();
        session.EnterViewMode();
        session.EnterEditMode();

        Assert.Equal(GraphInteractionMode.Edit, session.Mode);
        Assert.Same(document, session.Document);
        Assert.Single(session.Document.Nodes);
        Assert.False(session.IsDirty);
    }

    [Fact]
    public void SessionRejectsMutationInViewMode()
    {
        var session = new AuthoringSession(CreateDocument());

        var exception = Assert.Throws<InvalidOperationException>(() =>
            session.CreateNode(
                AuthoringNodeKind.DialogueEntry,
                new AuthoringPoint(10, 20)));

        Assert.Contains("Edit mode", exception.Message, StringComparison.Ordinal);
        Assert.Single(session.Document.Nodes);
        Assert.False(session.IsDirty);

        session.EnterEditMode();
        Assert.NotNull(session.CreateNode(
            AuthoringNodeKind.DialogueEntry,
            new AuthoringPoint(10, 20)));
    }

    [Fact]
    public void MovingNodeMarksOnlyLayoutDraftDirty()
    {
        var document = CreateDocument();

        Assert.True(document.MoveNode(
            "entry",
            new AuthoringPoint(90, 120),
            DateTimeOffset.UnixEpoch.AddHours(1)));

        Assert.True(document.IsDirty);
        Assert.Equal(
            AuthoringChangeState.Modified,
            document.FindNode("entry")?.ChangeState);
        Assert.Equal(
            new AuthoringPoint(90, 120),
            document.FindNode("entry")?.Position);
    }

    [Fact]
    public void DiscardRestoresSourceOrLastSavedSnapshot()
    {
        var session = new AuthoringSession(CreateDocument());
        session.Document.MoveNode("entry", new AuthoringPoint(10, 20));
        session.DiscardChanges();

        Assert.Equal(
            new AuthoringPoint(1, 2),
            session.Document.FindNode("entry")?.Position);
        Assert.False(session.IsDirty);

        session.Document.MoveNode("entry", new AuthoringPoint(30, 40));
        session.MarkSaved("saved.nwdraft");
        session.Document.MoveNode("entry", new AuthoringPoint(50, 60));
        session.DiscardChanges();

        Assert.Equal(
            new AuthoringPoint(30, 40),
            session.Document.FindNode("entry")?.Position);
        Assert.False(session.IsDirty);
    }

    [Fact]
    public void SessionManagerSeparatesQuestsAndReusesExistingSession()
    {
        var manager = new AuthoringSessionManager();
        var first = manager.GetOrCreate("quest-a", () => CreateDocument());
        var repeated = manager.GetOrCreate(
            "quest-a",
            () => throw new InvalidOperationException());
        var second = manager.GetOrCreate(
            "quest-b",
            () => CreateDocument("quest-b"));

        Assert.Same(first, repeated);
        Assert.NotSame(first, second);
        Assert.Equal(2, manager.Sessions.Count);
    }

    [Theory]
    [InlineData(AuthoringNodeKind.DialogueEntry, 1, 1)]
    [InlineData(AuthoringNodeKind.NpcResponse, 2, 1)]
    [InlineData(AuthoringNodeKind.PlayerChoice, 2, 1)]
    [InlineData(AuthoringNodeKind.Condition, 0, 1)]
    [InlineData(AuthoringNodeKind.QuestStageReference, 1, 1)]
    [InlineData(AuthoringNodeKind.SceneTransition, 1, 1)]
    [InlineData(AuthoringNodeKind.ScriptOrFragment, 1, 1)]
    [InlineData(AuthoringNodeKind.Terminal, 1, 0)]
    public void PinRegistryDefinesKnownNodeKinds(
        AuthoringNodeKind kind,
        int expectedInputs,
        int expectedOutputs)
    {
        var pins = AuthoringPinRegistry.Default.GetPins(kind, false, false);

        Assert.Equal(
            expectedInputs,
            pins.Count(pin =>
                pin.Direction == AuthoringPinDirection.Input));
        Assert.Equal(
            expectedOutputs,
            pins.Count(pin =>
                pin.Direction == AuthoringPinDirection.Output));
        Assert.Equal(
            pins.Count,
            pins.Select(pin => pin.PinId).Distinct().Count());
    }

    [Fact]
    public void UnresolvedPinsOnlyRepresentExistingRelationships()
    {
        var none = AuthoringPinRegistry.Default.GetPins(
            AuthoringNodeKind.Unresolved,
            false,
            false);
        var incoming = AuthoringPinRegistry.Default.GetPins(
            AuthoringNodeKind.Unresolved,
            true,
            false);

        Assert.Empty(none);
        Assert.Single(incoming);
        Assert.Equal(AuthoringPinDirection.Input, incoming[0].Direction);
    }

    internal static NarrativeAuthoringDocument CreateDocument(
        string quest = "quest-a")
    {
        var pins = AuthoringPinRegistry.Default.GetPins(
            AuthoringNodeKind.DialogueEntry,
            false,
            true);
        return new NarrativeAuthoringDocument(
            $"document-{quest}",
            "test.adapter",
            "Test.esp",
            @"C:\Games\Data\Test.esp",
            new AuthoringSourceFingerprint(
                10,
                DateTimeOffset.UnixEpoch,
                new string('A', 64)),
            quest,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            [
                new NarrativeAuthoringNode(
                    "entry",
                    "projection-entry",
                    AuthoringNodeKind.DialogueEntry,
                    "Entry",
                    new AuthoringPoint(1, 2),
                    true,
                    AuthoringChangeState.Unchanged,
                    [new AuthoringSourceLink("000001:Test.esp", "Test.esp")],
                    pins),
            ],
            []);
    }
}
