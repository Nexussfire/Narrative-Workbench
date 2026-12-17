using Mutagen.Bethesda.Plugins;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimFormKeyNormalizationTests
{
    [Fact]
    public void NullableAndFormKeyNullAreAbsent()
    {
        Assert.False(SkyrimFormKeyNormalization.TryGetNonNullFormKey(
            null,
            out _));
        Assert.False(SkyrimFormKeyNormalization.TryGetNonNullFormKey(
            FormKey.Null,
            out _));
    }

    [Fact]
    public void ValidFormKeyIsPreserved()
    {
        var expected = new FormKey(
            ModKey.FromNameAndExtension("Skyrim.esm"),
            0x14);

        Assert.True(SkyrimFormKeyNormalization.TryGetNonNullFormKey(
            expected,
            out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("Null", false)]
    [InlineData("000014:Skyrim.esm", true)]
    public void LegacySerializedNullIsNormalized(
        string? value,
        bool expected)
    {
        Assert.Equal(
            expected,
            SkyrimFormKeyNormalization.TryGetSerializedIdentity(
                value,
                out _));
    }
}
