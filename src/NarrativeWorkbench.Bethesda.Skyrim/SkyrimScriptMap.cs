using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum SkyrimScriptMapNodeKind
{
    RecordOwner,
    Script,
    Fragment,
}

public enum SkyrimScriptMapRelationshipKind
{
    AttachesScript,
    OwnsFragment,
}

public enum SkyrimScriptSourceState
{
    MetadataOnly,
    SourceResolved,
    SourceMissing,
    SourceAmbiguous,
    SourceUnreadable,
    CompiledOnly,
    DraftModified,
}

public sealed record SkyrimScriptMapNode
{
    public SkyrimScriptMapNode(
        string identifier,
        SkyrimScriptMapNodeKind kind,
        string displayLabel,
        IEnumerable<SkyrimTopologySourceIdentity> sourceIdentities,
        string? scriptName = null,
        string? fragmentName = null,
        SkyrimScriptSourceState sourceState =
            SkyrimScriptSourceState.MetadataOnly,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);
        ArgumentNullException.ThrowIfNull(sourceIdentities);

        Identifier = identifier;
        Kind = kind;
        DisplayLabel = displayLabel;
        SourceIdentities = Array.AsReadOnly(sourceIdentities.ToArray());
        ScriptName = Normalize(scriptName);
        FragmentName = Normalize(fragmentName);
        SourceState = sourceState;
        Metadata = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(
                metadata ?? new Dictionary<string, string>(),
                StringComparer.Ordinal));
    }

    public string Identifier { get; }

    public SkyrimScriptMapNodeKind Kind { get; }

    public string DisplayLabel { get; }

    public IReadOnlyList<SkyrimTopologySourceIdentity> SourceIdentities { get; }

    public string? ScriptName { get; }

    public string? FragmentName { get; }

    public SkyrimScriptSourceState SourceState { get; }

    public IReadOnlyDictionary<string, string> Metadata { get; }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record SkyrimScriptMapRelationship
{
    public SkyrimScriptMapRelationship(
        string sourceIdentifier,
        SkyrimScriptMapRelationshipKind kind,
        string targetIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetIdentifier);
        SourceIdentifier = sourceIdentifier;
        Kind = kind;
        TargetIdentifier = targetIdentifier;
    }

    public string SourceIdentifier { get; }

    public SkyrimScriptMapRelationshipKind Kind { get; }

    public string TargetIdentifier { get; }
}

public sealed class SkyrimScriptMap
{
    private readonly IReadOnlyDictionary<string, SkyrimScriptMapNode> _nodesById;
    private readonly IReadOnlyDictionary<
        string,
        IReadOnlyList<SkyrimScriptMapRelationship>> _incoming;
    private readonly IReadOnlyDictionary<
        string,
        IReadOnlyList<SkyrimScriptMapRelationship>> _outgoing;

    public SkyrimScriptMap(
        string questSourceIdentifier,
        IEnumerable<SkyrimScriptMapNode> nodes,
        IEnumerable<SkyrimScriptMapRelationship> relationships,
        IEnumerable<QuestReadDiagnostic> diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questSourceIdentifier);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(relationships);
        ArgumentNullException.ThrowIfNull(diagnostics);

        QuestSourceIdentifier = questSourceIdentifier;
        Nodes = Array.AsReadOnly(nodes.ToArray());
        Relationships = Array.AsReadOnly(relationships.ToArray());
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());

        var byId = Nodes.ToDictionary(node => node.Identifier, StringComparer.Ordinal);
        _nodesById = new ReadOnlyDictionary<string, SkyrimScriptMapNode>(byId);
        _incoming = BuildIndex(
            Relationships,
            relationship => relationship.TargetIdentifier);
        _outgoing = BuildIndex(
            Relationships,
            relationship => relationship.SourceIdentifier);

        var missingEndpoint = Relationships.FirstOrDefault(relationship =>
            !byId.ContainsKey(relationship.SourceIdentifier)
            || !byId.ContainsKey(relationship.TargetIdentifier));
        if (missingEndpoint is not null)
        {
            throw new ArgumentException(
                "Every script-map relationship endpoint must be present.",
                nameof(relationships));
        }
    }

    public string QuestSourceIdentifier { get; }

    public IReadOnlyList<SkyrimScriptMapNode> Nodes { get; }

    public IReadOnlyList<SkyrimScriptMapRelationship> Relationships { get; }

    public IReadOnlyList<QuestReadDiagnostic> Diagnostics { get; }

    public SkyrimScriptMapNode? FindNode(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        return _nodesById.GetValueOrDefault(identifier);
    }

    public IReadOnlyList<SkyrimScriptMapRelationship> GetIncoming(
        string identifier) =>
        _incoming.GetValueOrDefault(
            identifier,
            Array.Empty<SkyrimScriptMapRelationship>());

    public IReadOnlyList<SkyrimScriptMapRelationship> GetOutgoing(
        string identifier) =>
        _outgoing.GetValueOrDefault(
            identifier,
            Array.Empty<SkyrimScriptMapRelationship>());

    private static IReadOnlyDictionary<
        string,
        IReadOnlyList<SkyrimScriptMapRelationship>> BuildIndex(
        IEnumerable<SkyrimScriptMapRelationship> relationships,
        Func<SkyrimScriptMapRelationship, string> keySelector) =>
        new ReadOnlyDictionary<
            string,
            IReadOnlyList<SkyrimScriptMapRelationship>>(
            relationships
                .GroupBy(keySelector, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<SkyrimScriptMapRelationship>)
                        Array.AsReadOnly(group.ToArray()),
                    StringComparer.Ordinal));
}
