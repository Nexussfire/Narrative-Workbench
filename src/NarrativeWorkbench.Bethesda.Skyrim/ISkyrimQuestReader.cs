namespace NarrativeWorkbench.Bethesda.Skyrim;

public interface ISkyrimQuestReader
{
    Task<SkyrimQuestReadResult> ReadQuestsAsync(
        SkyrimPluginReadRequest request,
        CancellationToken cancellationToken = default);
}
