using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.PluginBench;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimPluginImportPolicy : IPluginImportPolicy
{
    public const string AdapterId = "bethesda.skyrim.se";

    public const string GameFolderId = "SkyrimSE";

    private static readonly IReadOnlySet<string> ProtectedMasters =
        new HashSet<string>(
            [
                "Skyrim.esm",
                "Update.esm",
                "Dawnguard.esm",
                "HearthFires.esm",
                "Dragonborn.esm",
            ],
            StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<string> OfficialProtectedMasterNames { get; } =
        ProtectedMasters.OrderBy(
            value => value,
            StringComparer.OrdinalIgnoreCase).ToArray();

    public PluginImportEligibilityResult Evaluate(
        PluginBenchPluginMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        if (!string.Equals(
                metadata.AdapterId,
                AdapterId,
                StringComparison.Ordinal))
        {
            return new PluginImportEligibilityResult(
                PluginImportEligibility.Uncertain,
                "The plugin metadata belongs to an unsupported adapter. "
                + "Import remains disabled.");
        }

        if (ProtectedMasters.Contains(metadata.PluginFilename))
        {
            return new PluginImportEligibilityResult(
                PluginImportEligibility.ReferenceOnly,
                $"'{metadata.PluginFilename}' is an official protected "
                + "Skyrim master. It remains available for read-only "
                + "inspection and NWREF resolution but cannot become an "
                + "editable PluginBench project.");
        }

        if (metadata.IsMaster && metadata.DeclaredMasters.Count == 0)
        {
            return new PluginImportEligibilityResult(
                PluginImportEligibility.Uncertain,
                "This root master has no declared masters and is not in the "
                + "known official-name registry. Workbench cannot reliably "
                + "distinguish a renamed official file from a user master, "
                + "so it remains read-only.");
        }

        return metadata.PluginType switch
        {
            PluginBenchPluginType.Esp =>
                Eligible("Ordinary Skyrim ESP plugins are importable."),
            PluginBenchPluginType.Esl =>
                Eligible(
                    "Skyrim light plugins are importable; their light flag "
                    + "and constraints are preserved in the manifest."),
            PluginBenchPluginType.Esm =>
                Eligible(
                    "This ESM is not in the official protected-master "
                    + "registry. User-authored and third-party masters are "
                    + "eligible while retaining master metadata."),
            _ => new PluginImportEligibilityResult(
                PluginImportEligibility.Unsupported,
                "The selected file is not a supported Skyrim plugin type."),
        };
    }

    public bool IsOfficialProtectedMaster(string pluginFilename) =>
        ProtectedMasters.Contains(Path.GetFileName(pluginFilename));

    private static PluginImportEligibilityResult Eligible(string reason) =>
        new(PluginImportEligibility.Eligible, reason);
}

public static class SkyrimReferenceProfile
{
    // NWREF uses a format-facing game identifier that predates the host
    // adapter identifier used by PluginBench and authoring documents.
    public const string NwrefAdapterIdentifier = "bethesda.skyrimse";

    public static GameReferenceProfile Create(
        string? dataDirectory,
        string referenceLibraryPath)
    {
        var normalizedData = string.IsNullOrWhiteSpace(dataDirectory)
            ? null
            : Path.GetFullPath(dataDirectory);
        var installedOfficialMasters = normalizedData is not null
            && Directory.Exists(normalizedData)
                ? SkyrimPluginImportPolicy.OfficialProtectedMasterNames
                    .Where(master => File.Exists(Path.Combine(
                        normalizedData,
                        master)))
                : [];
        return new GameReferenceProfile(
            NwrefAdapterIdentifier,
            "Skyrim Special Edition",
            normalizedData,
            referenceLibraryPath,
            installedOfficialMasters);
    }
}

public sealed class MutagenSkyrimPluginMetadataReader
    : IPluginMetadataReader
{
    public Task<PluginBenchPluginMetadata> ReadAsync(
        string pluginPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginPath);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(
            async () =>
            {
                var fullPath = Path.GetFullPath(pluginPath);
                if (!File.Exists(fullPath))
                {
                    throw new FileNotFoundException(
                        "The selected Skyrim plugin does not exist.",
                        fullPath);
                }

                var filename = Path.GetFileName(fullPath);
                if (!ModKey.TryFromNameAndExtension(
                        filename,
                        out var modKey))
                {
                    throw new PluginBenchException(
                        "The source must be a valid .esp, .esl, or .esm "
                        + "Skyrim plugin.");
                }

                cancellationToken.ThrowIfCancellationRequested();
                var fingerprint =
                    await PluginBenchFingerprintService.CalculateAsync(
                        fullPath,
                        cancellationToken);
                var modPath = new ModPath(modKey, fullPath);
                using var mod = SkyrimMod.Create(SkyrimRelease.SkyrimSE)
                    .FromPath(modPath)
                    .Construct();
                cancellationToken.ThrowIfCancellationRequested();
                var flags = Enum.GetValues<SkyrimModHeader.HeaderFlag>()
                    .Where(flag => mod.ModHeader.Flags.HasFlag(flag))
                    .Select(flag => flag.ToString())
                    .ToArray();
                var extension = Path.GetExtension(filename);
                var type = extension.Equals(
                        ".esp",
                        StringComparison.OrdinalIgnoreCase)
                    ? PluginBenchPluginType.Esp
                    : extension.Equals(
                        ".esl",
                        StringComparison.OrdinalIgnoreCase)
                        ? PluginBenchPluginType.Esl
                        : PluginBenchPluginType.Esm;
                var isLight = type == PluginBenchPluginType.Esl
                    || mod.ModHeader.Flags.HasFlag(
                        SkyrimModHeader.HeaderFlag.Small);
                var isMaster = type == PluginBenchPluginType.Esm
                    || mod.ModHeader.Flags.HasFlag(
                        SkyrimModHeader.HeaderFlag.Master);
                return new PluginBenchPluginMetadata(
                    SkyrimPluginImportPolicy.AdapterId,
                    filename,
                    modKey.FileName.String,
                    type,
                    flags,
                    isLight,
                    isMaster,
                    mod.MasterReferences.Select(reference =>
                        reference.Master.FileName.String),
                    fingerprint);
            },
            cancellationToken);
    }
}
