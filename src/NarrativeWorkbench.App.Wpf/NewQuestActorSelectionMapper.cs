using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public static class NewQuestActorSelectionMapper
{
    public static InitialQuestParticipant ToParticipant(
        SkyrimActorSearchSelection selection,
        NarrativeRoleKind role,
        bool requiresAliasPlan)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (selection.Kind == SkyrimActorSelectionKind.UnresolvedIdentity)
        {
            throw new InvalidOperationException(
                "An unresolved Actor Search result cannot be used as a quest "
                + "participant.");
        }

        var (identityKind, bindingIntent) = selection.Kind switch
        {
            SkyrimActorSelectionKind.ActorBaseIdentity =>
                (NarrativeIdentityKind.ActorIdentity,
                    NarrativeBindingIntent.ExistingActorIdentity),
            SkyrimActorSelectionKind.PlacedReferenceIdentity =>
                (NarrativeIdentityKind.PlacedReference,
                    NarrativeBindingIntent.ExistingPlacedReference),
            SkyrimActorSelectionKind.PlayerIdentity =>
                (NarrativeIdentityKind.Player,
                    NarrativeBindingIntent.Player),
            _ => throw new InvalidOperationException(
                $"Actor selection kind '{selection.Kind}' is not supported."),
        };
        return new InitialQuestParticipant(
            new NarrativeIdentityReference(
                selection.SelectedIdentity,
                selection.DisplayName,
                identityKind),
            selection.DisplayName,
            role,
            bindingIntent,
            requiresAliasPlan,
            requiresAliasPlan ? role.ToString() : null);
    }
}
