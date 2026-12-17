using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class NewQuestActorSelectionMapperTests
{
    [Fact]
    public void ActorBaseMapsToExistingActorBinding()
    {
        var participant = NewQuestActorSelectionMapper.ToParticipant(
            Selection(
                SkyrimActorSelectionKind.ActorBaseIdentity,
                "0001414D:Skyrim.esm",
                SkyrimActorRepresentation.UniqueActorConfirmed),
            NarrativeRoleKind.QuestGiver,
            requiresAliasPlan: true);

        Assert.Equal(
            NarrativeIdentityKind.ActorIdentity,
            participant.ActorIdentity.Kind);
        Assert.Equal(
            NarrativeBindingIntent.ExistingActorIdentity,
            participant.BindingIntent);
        Assert.Equal("0001414D:Skyrim.esm", participant.ActorIdentity.SourceIdentity);
        Assert.True(participant.RequiresAliasPlan);
    }

    [Fact]
    public void PlacedReferenceMapsToExistingReferenceBinding()
    {
        var participant = NewQuestActorSelectionMapper.ToParticipant(
            Selection(
                SkyrimActorSelectionKind.PlacedReferenceIdentity,
                "000A2C94:Skyrim.esm",
                SkyrimActorRepresentation.PlacedReference),
            NarrativeRoleKind.PrimarySpeaker,
            requiresAliasPlan: true);

        Assert.Equal(
            NarrativeIdentityKind.PlacedReference,
            participant.ActorIdentity.Kind);
        Assert.Equal(
            NarrativeBindingIntent.ExistingPlacedReference,
            participant.BindingIntent);
        Assert.Equal("000A2C94:Skyrim.esm", participant.ActorIdentity.SourceIdentity);
    }

    [Fact]
    public void PlayerMapsToPlayerBinding()
    {
        var participant = NewQuestActorSelectionMapper.ToParticipant(
            Selection(
                SkyrimActorSelectionKind.PlayerIdentity,
                "00000014:Skyrim.esm",
                SkyrimActorRepresentation.Player),
            NarrativeRoleKind.Participant,
            requiresAliasPlan: false);

        Assert.Equal(NarrativeIdentityKind.Player, participant.ActorIdentity.Kind);
        Assert.Equal(NarrativeBindingIntent.Player, participant.BindingIntent);
        Assert.False(participant.RequiresAliasPlan);
    }

    [Fact]
    public void UnresolvedIdentityCannotBecomeParticipant()
    {
        var selection = Selection(
            SkyrimActorSelectionKind.UnresolvedIdentity,
            "00001234:Missing.esm",
            SkyrimActorRepresentation.Unresolved);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            NewQuestActorSelectionMapper.ToParticipant(
                selection,
                NarrativeRoleKind.Participant,
                requiresAliasPlan: false));

        Assert.Contains("unresolved", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static SkyrimActorSearchSelection Selection(
        SkyrimActorSelectionKind kind,
        string identity,
        SkyrimActorRepresentation representation) => new(
            kind,
            identity,
            kind == SkyrimActorSelectionKind.PlacedReferenceIdentity
                ? "0001414D:Skyrim.esm"
                : identity,
            "Skyrim.esm",
            kind == SkyrimActorSelectionKind.PlayerIdentity
                ? "Player"
                : "Test Actor",
            representation,
            SkyrimActorSourceScope.DeclaredMaster);
}
