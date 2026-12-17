namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimPluginReadRequest(
    string PluginPath,
    string DataDirectory);
