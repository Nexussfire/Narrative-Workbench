namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimTopologySourceIdentity
{
    public SkyrimTopologySourceIdentity(
        string identifier,
        string sourcePlugin,
        SkyrimTopologySourceScope scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePlugin);

        Identifier = identifier;
        SourcePlugin = sourcePlugin;
        Scope = scope;
    }

    public string Identifier { get; }

    public string SourcePlugin { get; }

    public SkyrimTopologySourceScope Scope { get; }
}
