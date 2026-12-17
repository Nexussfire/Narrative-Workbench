using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public static class ActorReferenceContextPresenter
{
    public static string Describe(
        SkyrimActorSearchRecord actor,
        SkyrimQuestReadResult? result)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return Describe(
            actor.SourceIdentity,
            actor.ActorBaseIdentity,
            actor.SourceScope,
            result);
    }

    public static string Describe(
        string sourceIdentity,
        string? actorBaseIdentity,
        SkyrimActorSourceScope sourceScope,
        SkyrimQuestReadResult? result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        var lines = new List<string>
        {
            "Authoring use: selecting this actor creates a new draft-owned cast/binding relationship.",
            "Source ownership: the actor/reference remains immutable and is not copied into the draft.",
        };

        if (result is null)
        {
            lines.Add("Source associations: selected-plugin context is unavailable.");
            return string.Join(Environment.NewLine, lines);
        }

        var identities = new[] { sourceIdentity, actorBaseIdentity }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var associations = result.NpcQuestAssociations
            .Where(value => identities.Contains(value.SourceIdentity))
            .ToArray();
        if (associations.Length > 0)
        {
            lines.Add("Known selected-plugin source associations:");
            foreach (var quest in associations.SelectMany(value => value.Quests)
                         .GroupBy(value => value.QuestSourceIdentifier, StringComparer.Ordinal)
                         .Select(group => group.First())
                         .OrderBy(value => value.DisplayLabel, StringComparer.OrdinalIgnoreCase))
            {
                lines.Add($"- {quest.DisplayLabel}: {string.Join(", ", quest.Evidence)}");
            }
        }
        else if (!result.AreNpcQuestAssociationsLoaded)
        {
            lines.Add("Source associations: selected-plugin topology is still loading; no association is claimed yet.");
        }
        else
        {
            lines.Add("Source associations: no known participation was found in the selected plugin topology.");
        }

        if (sourceScope == SkyrimActorSourceScope.DeclaredMaster)
        {
            lines.Add("Master context limit: NWREF supplies identity metadata only; master quest/dialogue topology is not imported.");
        }
        lines.Add("Extending existing source dialogue is a separate protected overlay operation.");
        return string.Join(Environment.NewLine, lines);
    }
}
