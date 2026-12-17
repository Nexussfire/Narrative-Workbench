using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimPluginBenchPublishingValidator
{
    private readonly PluginBenchPublishingIntentValidator _genericValidator = new();
    private readonly SkyrimPluginImportPolicy _importPolicy = new();

    public PluginBenchPublishingValidationResult Validate(PluginBenchManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var diagnostics = _genericValidator.Validate(manifest).Diagnostics.ToList();

        if (!string.Equals(
                manifest.AdapterId,
                SkyrimPluginImportPolicy.AdapterId,
                StringComparison.Ordinal))
        {
            diagnostics.Add(Error(
                "SKYRIM_ADAPTER_MISMATCH",
                "The project does not identify the Skyrim Special Edition adapter.",
                manifest.AdapterId));
        }

        if (_importPolicy.IsOfficialProtectedMaster(manifest.OriginalPluginFilename))
        {
            diagnostics.Add(Error(
                "SKYRIM_PROTECTED_OUTPUT",
                $"Official master '{manifest.OriginalPluginFilename}' cannot be treated as a publishing target.",
                manifest.OriginalPluginFilename));
        }

        if (manifest.PluginType == PluginBenchPluginType.Esl && !manifest.IsLight)
        {
            diagnostics.Add(Error(
                "SKYRIM_ESL_FLAG_MISSING",
                "An .esl project must retain Skyrim light-plugin metadata.",
                manifest.OriginalPluginFilename));
        }

        if (manifest.IsLight)
        {
            diagnostics.Add(new PluginBenchDeploymentDiagnostic(
                PluginBenchDeploymentDiagnosticSeverity.Information,
                "SKYRIM_LIGHT_CAPACITY_DEFERRED",
                "The project retains light-plugin intent. FormID range and record-capacity validation remains deferred until an exporter can inspect generated records.",
                manifest.OriginalPluginFilename));
        }

        return new PluginBenchPublishingValidationResult(
            Array.AsReadOnly(diagnostics.ToArray()));
    }

    private static PluginBenchDeploymentDiagnostic Error(
        string code,
        string message,
        string? context) =>
        new(
            PluginBenchDeploymentDiagnosticSeverity.Error,
            code,
            message,
            context);
}
