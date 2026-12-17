using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimTopologyElement
{
    public SkyrimTopologyElement(
        SkyrimTopologySourceIdentity sourceIdentity,
        SkyrimTopologyElementKind kind,
        string displayLabel,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);

        SourceIdentity = sourceIdentity;
        Kind = kind;
        DisplayLabel = displayLabel;
        Metadata = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(
                metadata ?? new Dictionary<string, string>(),
                StringComparer.Ordinal));
    }

    public SkyrimTopologySourceIdentity SourceIdentity { get; }

    public SkyrimTopologyElementKind Kind { get; }

    public string DisplayLabel { get; }

    public IReadOnlyDictionary<string, string> Metadata { get; }

    public string SourceIdentifier => SourceIdentity.Identifier;
}
