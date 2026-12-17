using System.Text.Json;

namespace NarrativeWorkbench.PluginBench;

public static class PluginBenchAuthoringGate
{
    public static PluginBenchAuthoringGateResult Evaluate(
        PluginBenchProject? project,
        PluginImportEligibilityResult? directOpenEligibility)
    {
        if (project is null)
        {
            return directOpenEligibility?.Eligibility
                == PluginImportEligibility.ReferenceOnly
                ? new PluginBenchAuthoringGateResult(
                    PluginBenchAuthoringGateState.ReferenceOnly,
                    directOpenEligibility.Reason)
                : new PluginBenchAuthoringGateResult(
                    PluginBenchAuthoringGateState.ImportRequired,
                    "Authoring requires a protected PluginBench copy. "
                    + "The original plugin will remain unchanged.");
        }

        if (!project.IsAuthoringAllowed)
        {
            return new PluginBenchAuthoringGateResult(
                PluginBenchAuthoringGateState.BaselineInvalid,
                $"Edit Mode is disabled because the PluginBench Source "
                + $"baseline is {project.BaselineStatus}.");
        }

        return new PluginBenchAuthoringGateResult(
            PluginBenchAuthoringGateState.Allowed,
            "The validated PluginBench baseline permits draft authoring.");
    }

    public static string RequireActiveBaseline(
        PluginBenchProject project,
        string activePluginPath)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(activePluginPath);
        if (!project.IsAuthoringAllowed)
        {
            throw new PluginBenchException(
                "Authoring requires a valid PluginBench Source baseline.");
        }

        var baselinePath = Path.GetFullPath(project.BaselinePath);
        var activePath = Path.GetFullPath(activePluginPath);
        if (!string.Equals(
                baselinePath,
                activePath,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new PluginBenchException(
                "Edit Mode must use the verified PluginBench Source baseline, "
                + "not the original plugin.");
        }

        return baselinePath;
    }
}

public sealed class PluginBenchValidationService
{
    public void ValidateManifest(PluginBenchManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (manifest.FormatVersion != PluginBenchManifestVersion.Current)
        {
            throw new PluginBenchException(
                $"Unsupported PluginBench manifest version "
                + $"'{manifest.FormatVersion}'.");
        }

        if (!manifest.ImportEligibility.IsImportable)
        {
            throw new PluginBenchException(
                "A PluginBench project manifest must describe an eligible "
                + "import.");
        }

        ValidateRelative(manifest.BaselineRelativePath, "baseline");
        ValidateRelative(manifest.DraftsRelativePath, "Drafts");
        ValidateRelative(manifest.OutputRelativePath, "Output");
        if (!manifest.BaselineRelativePath.StartsWith(
                "Source/",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new PluginBenchException(
                "The baseline must be located under Source/.");
        }

        var internalPaths = new[]
        {
            manifest.BaselineRelativePath,
            manifest.DraftsRelativePath,
            manifest.OutputRelativePath,
        };
        if (internalPaths.Distinct(
                StringComparer.OrdinalIgnoreCase).Count()
            != internalPaths.Length)
        {
            throw new PluginBenchException(
                "PluginBench internal paths must be distinct.");
        }
    }

    public void ValidateProjectPaths(
        string projectDirectory,
        PluginBenchManifest manifest,
        PluginBenchWorkspacePathService paths)
    {
        var manifestPath = Path.Combine(projectDirectory, "project.json");
        var baseline = paths.ResolveInternalPath(
            projectDirectory,
            manifest.BaselineRelativePath);
        var drafts = paths.ResolveInternalPath(
            projectDirectory,
            manifest.DraftsRelativePath);
        var output = paths.ResolveInternalPath(
            projectDirectory,
            manifest.OutputRelativePath);
        if (string.Equals(
                manifestPath,
                baseline,
                StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                baseline,
                drafts,
                StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                baseline,
                output,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new PluginBenchException(
                "The baseline, manifest, Drafts, and Output paths must be "
                + "distinct.");
        }
    }

    private static void ValidateRelative(string value, string label)
    {
        if (Path.IsPathRooted(value)
            || value.Split('/', '\\').Any(segment => segment == ".."))
        {
            throw new PluginBenchException(
                $"The {label} path must remain inside the project.");
        }
    }
}

public sealed class PluginBenchProjectService
{
    private readonly PluginBenchWorkspacePathService _paths;
    private readonly PluginBenchManifestStore _store;
    private readonly PluginBenchValidationService _validator;

    public PluginBenchProjectService(
        PluginBenchWorkspacePathService paths,
        PluginBenchManifestStore? store = null,
        PluginBenchValidationService? validator = null)
    {
        _paths = paths;
        _validator = validator ?? new PluginBenchValidationService();
        _store = store ?? new PluginBenchManifestStore(_validator);
    }

    public async Task<PluginBenchProject> OpenAsync(
        string projectPath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(projectPath);
        var manifestPath = Directory.Exists(fullPath)
            ? Path.Combine(fullPath, "project.json")
            : fullPath;
        if (!string.Equals(
                Path.GetFileName(manifestPath),
                "project.json",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new PluginBenchException(
                "Select a PluginBench project.json manifest or directory.");
        }

        var projectDirectory = Path.GetDirectoryName(manifestPath)
            ?? throw new PluginBenchException(
                "The PluginBench manifest has no project directory.");
        var manifest = await _store.ReadAsync(
            manifestPath,
            cancellationToken);
        _validator.ValidateProjectPaths(projectDirectory, manifest, _paths);
        var baselinePath = _paths.ResolveInternalPath(
            projectDirectory,
            manifest.BaselineRelativePath);
        var draftsDirectory = _paths.ResolveInternalPath(
            projectDirectory,
            manifest.DraftsRelativePath);
        var outputDirectory = _paths.ResolveInternalPath(
            projectDirectory,
            manifest.OutputRelativePath);
        Directory.CreateDirectory(draftsDirectory);
        Directory.CreateDirectory(outputDirectory);

        var baselineInspection = await InspectBaselineAsync(
            baselinePath,
            manifest.BaselineFingerprint,
            cancellationToken);
        var originalInspection = await InspectOriginalAsync(
            manifest.OriginalPluginPath,
            manifest.OriginalFingerprint,
            cancellationToken);
        var baselineStatus = baselineInspection.Status;
        var originalStatus = originalInspection.Status;
        var status = baselineStatus == PluginBenchBaselineStatus.Valid
            ? originalStatus == PluginBenchOriginalSourceStatus.Unchanged
                ? "PluginBench baseline and original source are unchanged."
                : $"Baseline is valid; original source is {originalStatus}."
            : $"PluginBench baseline is {baselineStatus}.";
        return new PluginBenchProject(
            projectDirectory,
            manifestPath,
            manifest,
            baselinePath,
            draftsDirectory,
            outputDirectory,
            originalStatus,
            baselineStatus,
            originalInspection.Fingerprint,
            baselineInspection.Fingerprint,
            status);
    }

    public async Task<PluginBenchProjectLookupResult> FindForPluginAsync(
        string gameFolderId,
        string pluginPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolderId);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginPath);

        var requestedPath = Path.GetFullPath(pluginPath);
        var diagnostics = new List<string>();
        var root = _paths.ResolvePluginBenchRoot(gameFolderId);
        foreach (var manifestPath in Directory.EnumerateFiles(
                     root,
                     "project.json",
                     SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var project = await OpenAsync(manifestPath, cancellationToken);
                var originalPath = Path.GetFullPath(
                    project.Manifest.OriginalPluginPath);
                var baselinePath = Path.GetFullPath(project.BaselinePath);
                if (string.Equals(
                        requestedPath,
                        originalPath,
                        StringComparison.OrdinalIgnoreCase)
                    || string.Equals(
                        requestedPath,
                        baselinePath,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return new PluginBenchProjectLookupResult(
                        project,
                        diagnostics.AsReadOnly());
                }
            }
            catch (Exception exception) when (
                exception is PluginBenchException
                or UnauthorizedAccessException
                or IOException
                or JsonException)
            {
                diagnostics.Add(
                    $"Could not inspect PluginBench project '{manifestPath}': "
                    + exception.Message);
            }
        }

        return new PluginBenchProjectLookupResult(
            null,
            diagnostics.AsReadOnly());
    }

    public string ResolveAssociatedBaseline(
        PluginBenchProject project,
        string projectId,
        string baselineRelativePath)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        ArgumentException.ThrowIfNullOrWhiteSpace(baselineRelativePath);
        if (!string.Equals(
                project.Manifest.ProjectId.Value,
                projectId,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new PluginBenchException(
                "The draft PluginBench project ID does not match the "
                + "opened project.");
        }

        if (!string.Equals(
                project.Manifest.BaselineRelativePath,
                baselineRelativePath.Replace('\\', '/'),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new PluginBenchException(
                "The draft baseline path does not match the project "
                + "manifest.");
        }

        return project.BaselinePath;
    }

    private static async Task<(
        PluginBenchBaselineStatus Status,
        PluginBenchFingerprint? Fingerprint)> InspectBaselineAsync(
        string path,
        PluginBenchFingerprint expected,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return (PluginBenchBaselineStatus.Missing, null);
        }

        try
        {
            var actual = await PluginBenchFingerprintService.CalculateAsync(
                path,
                cancellationToken);
            return (
                FingerprintsMatch(actual, expected)
                    ? PluginBenchBaselineStatus.Valid
                    : PluginBenchBaselineStatus.ChangedExternally,
                actual);
        }
        catch (IOException)
        {
            return (PluginBenchBaselineStatus.Corrupt, null);
        }
    }

    private static async Task<(
        PluginBenchOriginalSourceStatus Status,
        PluginBenchFingerprint? Fingerprint)> InspectOriginalAsync(
            string path,
            PluginBenchFingerprint expected,
            CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return (PluginBenchOriginalSourceStatus.Missing, null);
        }

        try
        {
            var info = new FileInfo(path);
            if (info.Length == expected.FileSize
                && new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)
                    == expected.LastModifiedUtc)
            {
                return (
                    PluginBenchOriginalSourceStatus.Unchanged,
                    expected);
            }

            var actual = await PluginBenchFingerprintService.CalculateAsync(
                path,
                cancellationToken);
            return (
                FingerprintsMatch(actual, expected)
                    ? PluginBenchOriginalSourceStatus.Unchanged
                    : PluginBenchOriginalSourceStatus.Changed,
                actual);
        }
        catch (Exception exception)
            when (exception is IOException
                or UnauthorizedAccessException)
        {
            return (PluginBenchOriginalSourceStatus.Unavailable, null);
        }
    }

    private static bool FingerprintsMatch(
        PluginBenchFingerprint actual,
        PluginBenchFingerprint expected) =>
        actual.FileSize == expected.FileSize
        && string.Equals(
            actual.Sha256,
            expected.Sha256,
            StringComparison.OrdinalIgnoreCase);
}

public sealed class PluginBenchImportService
{
    private readonly PluginBenchWorkspacePathService _paths;
    private readonly IPluginMetadataReader _metadataReader;
    private readonly IPluginImportPolicy _importPolicy;
    private readonly PluginBenchManifestStore _manifestStore;
    private readonly PluginBenchProjectService _projectService;

    public PluginBenchImportService(
        PluginBenchWorkspacePathService paths,
        IPluginMetadataReader metadataReader,
        IPluginImportPolicy importPolicy,
        PluginBenchManifestStore? manifestStore = null,
        PluginBenchProjectService? projectService = null)
    {
        _paths = paths;
        _metadataReader = metadataReader;
        _importPolicy = importPolicy;
        _manifestStore = manifestStore ?? new PluginBenchManifestStore();
        _projectService = projectService
            ?? new PluginBenchProjectService(paths, _manifestStore);
    }

    public async Task<PluginBenchImportResult> ImportAsync(
        PluginBenchImportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var sourcePath = Path.GetFullPath(request.SourcePluginPath);
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException(
                "The selected plugin does not exist.",
                sourcePath);
        }

        var metadata = await _metadataReader.ReadAsync(
            sourcePath,
            cancellationToken);
        var eligibility = _importPolicy.Evaluate(metadata);
        if (!eligibility.IsImportable)
        {
            throw new PluginBenchException(eligibility.Reason);
        }

        var projectId = PluginBenchProjectId.Create();
        var projectDirectory = _paths.CreateUniqueProjectDirectory(
            request.GameFolderId,
            request.ProjectDisplayName,
            projectId);
        var sourceDirectoryPath = (Path.GetDirectoryName(sourcePath)
                ?? string.Empty)
            .TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (string.Equals(
                Path.GetFileName(
                    sourceDirectoryPath.TrimEnd(
                        Path.DirectorySeparatorChar)),
                "Data",
                StringComparison.OrdinalIgnoreCase)
            && projectDirectory.StartsWith(
                sourceDirectoryPath,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new PluginBenchException(
                "The PluginBench workspace cannot be created inside the "
                + "selected plugin's source/Data directory.");
        }
        var stagingDirectory = projectDirectory + ".importing";
        try
        {
            Directory.CreateDirectory(stagingDirectory);
            var sourceDirectory = Path.Combine(stagingDirectory, "Source");
            var draftsDirectory = Path.Combine(stagingDirectory, "Drafts");
            var outputDirectory = Path.Combine(stagingDirectory, "Output");
            Directory.CreateDirectory(sourceDirectory);
            Directory.CreateDirectory(draftsDirectory);
            Directory.CreateDirectory(outputDirectory);
            var baselinePath = Path.Combine(
                sourceDirectory,
                metadata.PluginFilename);
            await CopyReadOnlyAsync(
                sourcePath,
                baselinePath,
                cancellationToken);
            var baselineFingerprint =
                await PluginBenchFingerprintService.CalculateAsync(
                    baselinePath,
                    cancellationToken);
            if (!FingerprintBytesMatch(
                    metadata.Fingerprint,
                    baselineFingerprint))
            {
                throw new PluginBenchException(
                    "The imported baseline bytes do not match the original.");
            }
            File.SetAttributes(
                baselinePath,
                File.GetAttributes(baselinePath)
                    | FileAttributes.ReadOnly);

            var now = DateTimeOffset.UtcNow;
            var manifest = new PluginBenchManifest(
                PluginBenchManifestVersion.Current,
                projectId,
                request.ProjectDisplayName,
                metadata.AdapterId,
                now,
                now,
                sourcePath,
                metadata.PluginFilename,
                metadata.ModKey,
                metadata.Fingerprint,
                $"Source/{metadata.PluginFilename}",
                baselineFingerprint,
                metadata.PluginType,
                metadata.HeaderFlags,
                metadata.IsLight,
                metadata.IsMaster,
                metadata.DeclaredMasters,
                eligibility,
                "Drafts",
                "Output");
            await _manifestStore.WriteAtomicAsync(
                manifest,
                Path.Combine(stagingDirectory, "project.json"),
                cancellationToken);
            Directory.Move(stagingDirectory, projectDirectory);
            var project = await _projectService.OpenAsync(
                projectDirectory,
                cancellationToken);
            return new PluginBenchImportResult(
                project,
                baselineFingerprint.FileSize);
        }
        catch (Exception primaryException)
        {
            var cleanupExceptions = new[]
            {
                TryDeleteDirectory(stagingDirectory),
                TryDeleteDirectory(projectDirectory),
            }.Where(exception => exception is not null).Cast<Exception>()
                .ToArray();
            if (cleanupExceptions.Length > 0)
            {
                throw new PluginBenchException(
                    "PluginBench import failed and temporary project cleanup "
                    + "was incomplete.",
                    new AggregateException(
                        [primaryException, .. cleanupExceptions]));
            }

            throw;
        }
    }

    private static async Task CopyReadOnlyAsync(
        string source,
        string destination,
        CancellationToken cancellationToken)
    {
        await using var input = new FileStream(
            source,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var output = new FileStream(
            destination,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await input.CopyToAsync(output, cancellationToken);
        await output.FlushAsync(cancellationToken);
    }

    private static bool FingerprintBytesMatch(
        PluginBenchFingerprint left,
        PluginBenchFingerprint right) =>
        left.FileSize == right.FileSize
        && string.Equals(
            left.Sha256,
            right.Sha256,
            StringComparison.OrdinalIgnoreCase);

    private static Exception? TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                foreach (var file in Directory.EnumerateFiles(
                             path,
                             "*",
                             SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }
                Directory.Delete(path, true);
            }

            return null;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException)
        {
            return exception;
        }
    }
}
