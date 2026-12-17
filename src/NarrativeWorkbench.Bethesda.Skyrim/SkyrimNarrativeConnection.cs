namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimNarrativeConnection
{
    public SkyrimNarrativeConnection(
        string projectionIdentifier,
        string sourceNodeIdentifier,
        string targetNodeIdentifier,
        string? displayLabel = null,
        SkyrimNarrativeConnectionKind kind =
            SkyrimNarrativeConnectionKind.Flow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectionIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceNodeIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetNodeIdentifier);

        ProjectionIdentifier = projectionIdentifier;
        SourceNodeIdentifier = sourceNodeIdentifier;
        TargetNodeIdentifier = targetNodeIdentifier;
        DisplayLabel = string.IsNullOrWhiteSpace(displayLabel)
            ? null
            : displayLabel.Trim();
        Kind = kind;
    }

    public string ProjectionIdentifier { get; }

    public string SourceNodeIdentifier { get; }

    public string TargetNodeIdentifier { get; }

    public string? DisplayLabel { get; }

    public SkyrimNarrativeConnectionKind Kind { get; }
}
