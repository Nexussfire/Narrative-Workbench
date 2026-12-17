namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimTopologyRelationship
{
    public SkyrimTopologyRelationship(
        string sourceIdentifier,
        SkyrimTopologyRelationshipKind kind,
        string targetIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetIdentifier);

        SourceIdentifier = sourceIdentifier;
        Kind = kind;
        TargetIdentifier = targetIdentifier;
    }

    public string SourceIdentifier { get; }

    public SkyrimTopologyRelationshipKind Kind { get; }

    public string TargetIdentifier { get; }
}
