namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimNarrativeResponseLine(
    int SourceOrder,
    byte ResponseNumber,
    string? Text,
    SkyrimLocalizationState LocalizationState);
