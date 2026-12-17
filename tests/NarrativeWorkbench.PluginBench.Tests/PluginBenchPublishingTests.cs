using System.Text;
using System.Text.Json.Nodes;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.PluginBench.Tests;

public sealed class PluginBenchPublishingTests
{
    [Fact]
    public void DeclaredMastersSeedProvenPublishingDependencies()
    {
        var manifest = CreateManifest();

        Assert.Equal(["Skyrim.esm", "Update.esm"], manifest.PublishingIntent.PlannedOutputMasters);
        Assert.All(manifest.PublishingIntent.RequiredDependencies, dependency =>
        {
            Assert.Equal(PluginBenchDeploymentEvidence.PluginHeader, dependency.Evidence);
            Assert.Equal(PluginBenchDeploymentIntentStatus.Proven, dependency.Status);
        });
    }

    [Fact]
    public void PublishingIntentNormalizesDeterministicOrdering()
    {
        var intent = new PluginBenchPublishingIntent(
            ["Update.esm", "skyrim.esm", "Update.esm"],
            [
                new("Update.esm", PluginBenchDeploymentEvidence.PluginHeader, PluginBenchDeploymentIntentStatus.Proven),
                new("Skyrim.esm", PluginBenchDeploymentEvidence.PluginHeader, PluginBenchDeploymentIntentStatus.Proven),
            ],
            [],
            [],
            [],
            []);

        Assert.Equal(["skyrim.esm", "Update.esm"], intent.PlannedOutputMasters);
        Assert.Equal(["Skyrim.esm", "Update.esm"], intent.RequiredDependencies.Select(item => item.PluginFilename));
    }

    [Fact]
    public void ValidatorRejectsMissingOutputMasterAndContradictoryOrdering()
    {
        var manifest = CreateManifest(new PluginBenchPublishingIntent(
            ["Skyrim.esm", "Update.esm"],
            [
                new("Skyrim.esm", PluginBenchDeploymentEvidence.PluginHeader, PluginBenchDeploymentIntentStatus.Proven),
                new("Update.esm", PluginBenchDeploymentEvidence.PluginHeader, PluginBenchDeploymentIntentStatus.Proven),
                new("Other.esm", PluginBenchDeploymentEvidence.UserDeclaration, PluginBenchDeploymentIntentStatus.UserDeclared, "Uses shared records."),
            ],
            [
                new("Patch.esp", PluginBenchRelativeOrder.Before, PluginBenchDeploymentEvidence.UserDeclaration, PluginBenchDeploymentIntentStatus.UserDeclared, "Compatibility requirement."),
                new("Patch.esp", PluginBenchRelativeOrder.After, PluginBenchDeploymentEvidence.UserDeclaration, PluginBenchDeploymentIntentStatus.UserDeclared, "Compatibility requirement."),
            ],
            [],
            [],
            []));

        var result = new PluginBenchPublishingIntentValidator().Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, item => item.Code == "DEP_NOT_PLANNED");
        Assert.Contains(result.Diagnostics, item => item.Code == "ORDER_CYCLE");
    }

    [Fact]
    public void ValidatorRequiresReasonsForExplicitRules()
    {
        var manifest = CreateManifest(new PluginBenchPublishingIntent(
            ["Skyrim.esm", "Update.esm"],
            PluginBenchPublishingIntent.FromDeclaredMasters(["Skyrim.esm", "Update.esm"]).RequiredDependencies,
            [new("Patch.esp", PluginBenchRelativeOrder.After, PluginBenchDeploymentEvidence.UserDeclaration, PluginBenchDeploymentIntentStatus.UserDeclared, string.Empty)],
            [new("Late Loaders", PluginBenchDeploymentEvidence.UserDeclaration, PluginBenchDeploymentIntentStatus.UserDeclared, string.Empty)],
            [],
            [new("Conflict.esp", PluginBenchDeploymentEvidence.UserDeclaration, PluginBenchDeploymentIntentStatus.UserDeclared, string.Empty)]));

        var codes = new PluginBenchPublishingIntentValidator().Validate(manifest)
            .Diagnostics.Select(item => item.Code).ToArray();

        Assert.Contains("ORDER_REASON_REQUIRED", codes);
        Assert.Contains("GROUP_REASON_REQUIRED", codes);
        Assert.Contains("INCOMPATIBILITY_REASON_REQUIRED", codes);
    }

    [Fact]
    public void VersionOneManifestMigratesWithDerivedDependencies()
    {
        var store = new PluginBenchManifestStore();
        var json = JsonNode.Parse(store.Serialize(CreateManifest()))!.AsObject();
        json["formatVersion"] = 1;
        json.Remove("publishingIntent");

        var migrated = store.Deserialize(
            Encoding.UTF8.GetBytes(json.ToJsonString()),
            "legacy project");

        Assert.Equal(PluginBenchManifestVersion.Current, migrated.FormatVersion);
        Assert.Equal(["Skyrim.esm", "Update.esm"], migrated.PublishingIntent.PlannedOutputMasters);
        Assert.Equal(2, migrated.PublishingIntent.RequiredDependencies.Count);
    }

    private static PluginBenchManifest CreateManifest(
        PluginBenchPublishingIntent? publishingIntent = null)
    {
        var fingerprint = new PluginBenchFingerprint(
            12,
            DateTimeOffset.UnixEpoch,
            new string('A', 64));
        return new PluginBenchManifest(
            PluginBenchManifestVersion.Current,
            new PluginBenchProjectId("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "Test Project",
            "bethesda.skyrim.se",
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            Path.Combine(Path.GetTempPath(), "Test.esp"),
            "Test.esp",
            "Test.esp",
            fingerprint,
            "Source/Test.esp",
            fingerprint,
            PluginBenchPluginType.Esp,
            [],
            false,
            false,
            ["Skyrim.esm", "Update.esm"],
            new PluginImportEligibilityResult(PluginImportEligibility.Eligible, "Allowed."),
            "Drafts",
            "Output",
            publishingIntent);
    }
}
