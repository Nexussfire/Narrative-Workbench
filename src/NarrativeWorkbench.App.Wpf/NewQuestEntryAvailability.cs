using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.App.Wpf;

public sealed record NewQuestEntryAvailability(
    bool IsAllowed,
    bool IsFirstQuest,
    string Message)
{
    public static NewQuestEntryAvailability Evaluate(
        PluginBenchAuthoringGateResult authoringGate,
        string? activePluginPath,
        int sourceQuestCount)
    {
        ArgumentNullException.ThrowIfNull(authoringGate);
        if (!authoringGate.IsAllowed)
        {
            return new(false, sourceQuestCount == 0, authoringGate.Message);
        }

        if (string.IsNullOrWhiteSpace(activePluginPath))
        {
            return new(false, sourceQuestCount == 0,
                "New quest authoring requires an active verified PluginBench baseline.");
        }

        return sourceQuestCount == 0
            ? new(true, true,
                "Create the first draft-owned quest in this blank PluginBench project.")
            : new(true, false,
                "Create a draft-owned quest in the active PluginBench project.");
    }
}
