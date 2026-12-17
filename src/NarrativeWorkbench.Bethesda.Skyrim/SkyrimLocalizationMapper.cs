using Mutagen.Bethesda.Strings;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimLocalizationMapper
{
    public static SkyrimLocalizedText Map(ITranslatedStringGetter? source)
    {
        if (source is null)
        {
            return new SkyrimLocalizedText(null, SkyrimLocalizationState.Absent);
        }

        if (source.TryLookup(source.TargetLanguage, out var text))
        {
            return new SkyrimLocalizedText(text, SkyrimLocalizationState.Resolved);
        }

        return new SkyrimLocalizedText(null, SkyrimLocalizationState.Unresolved);
    }
}

internal sealed record SkyrimLocalizedText(
    string? Text,
    SkyrimLocalizationState State);
