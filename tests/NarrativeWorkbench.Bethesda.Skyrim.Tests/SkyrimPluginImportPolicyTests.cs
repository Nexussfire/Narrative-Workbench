using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimPluginImportPolicyTests
{
    [Fact]
    public void ReferenceProfileUsesBuilderNwrefAdapterIdentifier()
    {
        var profile = SkyrimReferenceProfile.Create(
            dataDirectory: null,
            Path.GetTempPath());

        Assert.Equal(
            "bethesda.skyrimse",
            profile.AdapterIdentifier);
        Assert.NotEqual(
            SkyrimPluginImportPolicy.AdapterId,
            profile.AdapterIdentifier);
    }

    [Theory]
    [InlineData("Mod.esp", PluginBenchPluginType.Esp, false, false)]
    [InlineData("Light.esl", PluginBenchPluginType.Esl, true, false)]
    [InlineData("ThirdParty.esm", PluginBenchPluginType.Esm, false, true)]
    public void UserPluginsAreEligible(
        string filename,
        PluginBenchPluginType type,
        bool light,
        bool master)
    {
        var result = new SkyrimPluginImportPolicy().Evaluate(
            Metadata(filename, type, light, master));

        Assert.Equal(PluginImportEligibility.Eligible, result.Eligibility);
        Assert.True(result.IsImportable);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Theory]
    [InlineData("Skyrim.esm")]
    [InlineData("UPDATE.ESM")]
    [InlineData("dawnguard.esm")]
    [InlineData("HearthFires.esm")]
    [InlineData("Dragonborn.esm")]
    public void OfficialMastersAreCaseInsensitiveAndReferenceOnly(
        string filename)
    {
        var result = new SkyrimPluginImportPolicy().Evaluate(
            Metadata(
                filename,
                PluginBenchPluginType.Esm,
                false,
                true));

        Assert.Equal(
            PluginImportEligibility.ReferenceOnly,
            result.Eligibility);
        Assert.Contains(
            "official protected",
            result.Reason,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WrongAdapterFailsClosed()
    {
        var metadata = Metadata(
            "Unknown.esm",
            PluginBenchPluginType.Esm,
            false,
            true,
            "unknown.adapter");

        var result = new SkyrimPluginImportPolicy().Evaluate(metadata);

        Assert.Equal(PluginImportEligibility.Uncertain, result.Eligibility);
        Assert.False(result.IsImportable);
    }

    [Fact]
    public void UnknownRootMasterFailsClosed()
    {
        var metadata = new PluginBenchPluginMetadata(
            SkyrimPluginImportPolicy.AdapterId,
            "RenamedRoot.esm",
            "RenamedRoot.esm",
            PluginBenchPluginType.Esm,
            ["Master"],
            false,
            true,
            [],
            new PluginBenchFingerprint(
                1,
                DateTimeOffset.UnixEpoch,
                new string('A', 64)));

        var result = new SkyrimPluginImportPolicy().Evaluate(metadata);

        Assert.Equal(PluginImportEligibility.Uncertain, result.Eligibility);
        Assert.Contains("renamed official", result.Reason);
    }

    private static PluginBenchPluginMetadata Metadata(
        string filename,
        PluginBenchPluginType type,
        bool light,
        bool master,
        string adapter = SkyrimPluginImportPolicy.AdapterId) =>
        new(
            adapter,
            filename,
            filename,
            type,
            [],
            light,
            master,
            ["Skyrim.esm"],
            new PluginBenchFingerprint(
                1,
                DateTimeOffset.UnixEpoch,
                new string('A', 64)));
}
