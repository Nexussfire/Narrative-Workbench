using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimQuestTopology
{
    private readonly IReadOnlyDictionary<string, SkyrimTopologyElement> _elementsById;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<SkyrimTopologyRelationship>> _incoming;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<SkyrimTopologyRelationship>> _outgoing;

    public SkyrimQuestTopology(
        string questSourceIdentifier,
        IEnumerable<SkyrimTopologyElement> elements,
        IEnumerable<SkyrimTopologyRelationship> relationships,
        SkyrimQuestTopologyCompleteness completeness,
        IEnumerable<QuestReadDiagnostic> diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questSourceIdentifier);
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(relationships);
        ArgumentNullException.ThrowIfNull(completeness);
        ArgumentNullException.ThrowIfNull(diagnostics);

        QuestSourceIdentifier = questSourceIdentifier;
        Elements = Array.AsReadOnly(elements.ToArray());
        Relationships = Array.AsReadOnly(relationships.ToArray());
        Completeness = completeness;
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());

        var elementsById = Elements.ToDictionary(
            element => element.SourceIdentifier,
            StringComparer.Ordinal);
        _elementsById = new ReadOnlyDictionary<string, SkyrimTopologyElement>(
            elementsById);
        _incoming = BuildIndex(Relationships, relationship => relationship.TargetIdentifier);
        _outgoing = BuildIndex(Relationships, relationship => relationship.SourceIdentifier);

        if (!elementsById.ContainsKey(questSourceIdentifier))
        {
            throw new ArgumentException(
                "The topology must contain its quest root element.",
                nameof(elements));
        }

        var missingEndpoint = Relationships.FirstOrDefault(relationship =>
            !elementsById.ContainsKey(relationship.SourceIdentifier)
            || !elementsById.ContainsKey(relationship.TargetIdentifier));
        if (missingEndpoint is not null)
        {
            throw new ArgumentException(
                "Every relationship endpoint must be present in the topology.",
                nameof(relationships));
        }
    }

    public string QuestSourceIdentifier { get; }

    public IReadOnlyList<SkyrimTopologyElement> Elements { get; }

    public IReadOnlyList<SkyrimTopologyRelationship> Relationships { get; }

    public SkyrimQuestTopologyCompleteness Completeness { get; }

    public IReadOnlyList<QuestReadDiagnostic> Diagnostics { get; }

    public SkyrimTopologyElement? FindElement(string sourceIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        return _elementsById.GetValueOrDefault(sourceIdentifier);
    }

    public IReadOnlyList<SkyrimTopologyRelationship> GetIncoming(
        string sourceIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        return _incoming.GetValueOrDefault(
            sourceIdentifier,
            Array.Empty<SkyrimTopologyRelationship>());
    }

    public IReadOnlyList<SkyrimTopologyRelationship> GetOutgoing(
        string sourceIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        return _outgoing.GetValueOrDefault(
            sourceIdentifier,
            Array.Empty<SkyrimTopologyRelationship>());
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<SkyrimTopologyRelationship>>
        BuildIndex(
            IEnumerable<SkyrimTopologyRelationship> relationships,
            Func<SkyrimTopologyRelationship, string> keySelector)
    {
        return new ReadOnlyDictionary<string, IReadOnlyList<SkyrimTopologyRelationship>>(
            relationships
                .GroupBy(keySelector, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<SkyrimTopologyRelationship>)
                        Array.AsReadOnly(group.ToArray()),
                    StringComparer.Ordinal));
    }
}
