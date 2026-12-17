using Mutagen.Bethesda.Strings;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimLocalizationMapperTests
{
    [Fact]
    public void NullFieldIsAbsent()
    {
        var mapped = SkyrimLocalizationMapper.Map(null);

        Assert.Equal(SkyrimLocalizationState.Absent, mapped.State);
        Assert.Null(mapped.Text);
    }

    [Fact]
    public void AvailableTargetLanguageIsResolved()
    {
        var source = new TranslatedString(
            Language.English,
            "Resolved text");

        var mapped = SkyrimLocalizationMapper.Map(source);

        Assert.Equal(SkyrimLocalizationState.Resolved, mapped.State);
        Assert.Equal("Resolved text", mapped.Text);
    }

    [Fact]
    public void MissingTargetLanguageIsUnresolved()
    {
        var source = new TranslatedString(
            Language.English,
            new KeyValuePair<Language, string>(
                Language.French,
                "Texte disponible"));

        var mapped = SkyrimLocalizationMapper.Map(source);

        Assert.Equal(SkyrimLocalizationState.Unresolved, mapped.State);
        Assert.Null(mapped.Text);
    }
}
