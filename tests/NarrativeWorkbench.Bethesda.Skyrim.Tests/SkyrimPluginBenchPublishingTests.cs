using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimPluginBenchPublishingTests
{
    [Fact]
    public void OfficialMasterCannotBecomePublishingTarget()
    {
        var result = new SkyrimPluginBenchPublishingValidator().Validate(
            CreateManifest("Skyrim.esm", PluginBenchPluginType.Esm, false));

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, item => item.Code == "SKYRIM_PROTECTED_OUTPUT");
    }

    [Fact]
    public void LightProjectRetainsConstraintDiagnosticWithoutInventingCapacity()
    {
        var result = new SkyrimPluginBenchPublishingValidator().Validate(
            CreateManifest("MyPatch.esl", PluginBenchPluginType.Esl, true));

        Assert.True(result.IsValid);
        Assert.Contains(result.Diagnostics, item => item.Code == "SKYRIM_LIGHT_CAPACITY_DEFERRED");
    }

    private static PluginBenchManifest CreateManifest(
        string filename,
        PluginBenchPluginType pluginType,
        bool isLight)
    {
        var fingerprint = new PluginBenchFingerprint(
            1,
            DateTimeOffset.UnixEpoch,
            new string('B', 64));
        return new PluginBenchManifest(
            PluginBenchManifestVersion.Current,
            new PluginBenchProjectId("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            "Publishing Test",
            SkyrimPluginImportPolicy.AdapterId,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            Path.Combine(Path.GetTempPath(), filename),
            filename,
            filename,
            fingerprint,
            $"Source/{filename}",
            fingerprint,
            pluginType,
            isLight ? ["Small"] : ["Master"],
            isLight,
            pluginType == PluginBenchPluginType.Esm,
            ["Skyrim.esm"],
            new PluginImportEligibilityResult(PluginImportEligibility.Eligible, "Test fixture."),
            "Drafts",
            "Output");
    }
}
