using System.Diagnostics;

namespace NarrativeWorkbench.ReferenceFormat;

public interface IReferenceLibrary
{
    string LibraryPath { get; }

    ReferenceLibraryLoadResult? Current { get; }

    Task<ReferenceLibraryLoadResult> RefreshAsync(
        string? dataDirectory = null,
        bool verifyHashes = false,
        CancellationToken cancellationToken = default);

    Task<ReferenceLibraryLoadResult> RefreshSelectedAsync(
        IEnumerable<string> sourcePluginNames,
        string? dataDirectory = null,
        bool verifyHashes = false,
        CancellationToken cancellationToken = default);

    IIdentityResolver CreateResolver(
        IEnumerable<string>? includedPlugins = null);
}

public sealed class ReferenceLibrary : IReferenceLibrary
{
    private readonly IReferenceLibraryPathResolver _pathResolver;
    private readonly INwrefReader _reader;
    private readonly Dictionary<string, CachedRead> _readCache =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();
    private long _refreshGeneration;

    public ReferenceLibrary(
        IReferenceLibraryPathResolver? pathResolver = null,
        INwrefReader? reader = null)
    {
        _pathResolver = pathResolver ?? new ReferenceLibraryPathResolver();
        _reader = reader ?? new NwrefReader();
        LibraryPath = _pathResolver.ResolvePath();
    }

    public string LibraryPath { get; }

    public ReferenceLibraryLoadResult? Current { get; private set; }

    public Task<ReferenceLibraryLoadResult> RefreshAsync(
        string? dataDirectory = null,
        bool verifyHashes = false,
        CancellationToken cancellationToken = default)
    {
        var generation = Interlocked.Increment(ref _refreshGeneration);
        return Task.Run(
            () => RefreshCoreAsync(
                null,
                dataDirectory,
                verifyHashes,
                generation,
                cancellationToken),
            cancellationToken);
    }

    public Task<ReferenceLibraryLoadResult> RefreshSelectedAsync(
        IEnumerable<string> sourcePluginNames,
        string? dataDirectory = null,
        bool verifyHashes = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourcePluginNames);
        var selected = sourcePluginNames
            .Select(Path.GetFileName)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray()!;
        var generation = Interlocked.Increment(ref _refreshGeneration);
        return Task.Run(
            () => RefreshCoreAsync(
                selected,
                dataDirectory,
                verifyHashes,
                generation,
                cancellationToken),
            cancellationToken);
    }

    public IIdentityResolver CreateResolver(
        IEnumerable<string>? includedPlugins = null)
    {
        lock (_sync)
        {
            return Current is null
                ? NwrefIdentityResolver.Empty
                : new NwrefIdentityResolver(
                    Current.Entries,
                    includedPlugins);
        }
    }

    private async Task<ReferenceLibraryLoadResult> RefreshCoreAsync(
        IReadOnlyList<string>? selectedPlugins,
        string? dataDirectory,
        bool verifyHashes,
        long generation,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        Directory.CreateDirectory(LibraryPath);
        var libraryDiagnostics = new List<ReferenceLibraryDiagnostic>();
        var entries = new List<ReferenceLibraryEntry>();
        string[] paths;
        try
        {
            paths = selectedPlugins is null
                ? Directory.GetFiles(
                    LibraryPath,
                    "*.nwref",
                    SearchOption.TopDirectoryOnly)
                : selectedPlugins
                    .Select(plugin => Path.Combine(
                        LibraryPath,
                        plugin + ".nwref"))
                    .Where(File.Exists)
                    .ToArray();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException)
        {
            libraryDiagnostics.Add(new ReferenceLibraryDiagnostic(
                ReferenceLibraryDiagnosticSeverity.Error,
                $"Could not enumerate the reference library: {exception.Message}",
                LibraryPath));
            paths = [];
        }

        foreach (var path in paths.OrderBy(
            value => value,
            StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cached = await ReadCacheAsync(path, cancellationToken);
            entries.Add(await ApplySourceValidityAsync(
                cached,
                dataDirectory,
                verifyHashes,
                cancellationToken));
        }

        entries = MarkDuplicates(entries, libraryDiagnostics);
        stopwatch.Stop();
        libraryDiagnostics.Add(new ReferenceLibraryDiagnostic(
            ReferenceLibraryDiagnosticSeverity.Information,
            $"Loaded {entries.Count} cache file(s) and "
            + $"{entries.Where(entry => entry.CanResolveIdentities).Sum(entry => (long)entry.IdentityCount):N0} "
            + $"usable identities in {stopwatch.Elapsed.TotalSeconds:F2} seconds.",
            LibraryPath));
        var result = new ReferenceLibraryLoadResult(
            LibraryPath,
            entries,
            libraryDiagnostics,
            stopwatch.Elapsed);
        lock (_sync)
        {
            if (generation == Volatile.Read(ref _refreshGeneration))
            {
                Current = result;
            }
        }

        return result;
    }

    private async Task<CachedRead> ReadCacheAsync(
        string path,
        CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        lock (_sync)
        {
            if (_readCache.TryGetValue(path, out var existing)
                && existing.CacheFileSize == info.Length
                && existing.CacheLastModifiedUtc == info.LastWriteTimeUtc)
            {
                return existing;
            }
        }

        var stopwatch = Stopwatch.StartNew();
        var memoryBefore = GC.GetTotalMemory(forceFullCollection: false);
        NwrefDocument? document = null;
        ReferenceLibraryCacheStatus status;
        var diagnostics = new List<ReferenceLibraryDiagnostic>();
        try
        {
            document = await _reader.ReadAsync(path, cancellationToken)
                .ConfigureAwait(false);
            status = ReferenceLibraryCacheStatus.SourceUnavailable;
            if (document.Header.FormatVersion
                == NwrefFormatVersion.IdentityOnly)
            {
                diagnostics.Add(Diagnostic(
                    ReferenceLibraryDiagnosticSeverity.Warning,
                    "This version 1 NWREF cache remains usable for identity "
                    + "display but has no actor index. Rebuild it with "
                    + "NWREF Builder before actor search.",
                    path));
            }
        }
        catch (NwrefUnsupportedVersionException exception)
        {
            status = ReferenceLibraryCacheStatus.UnsupportedVersion;
            diagnostics.Add(Diagnostic(
                ReferenceLibraryDiagnosticSeverity.Error,
                exception.Message,
                path));
        }
        catch (NwrefValidationException exception)
        {
            status = ReferenceLibraryCacheStatus.Incomplete;
            diagnostics.Add(Diagnostic(
                ReferenceLibraryDiagnosticSeverity.Error,
                exception.Message,
                path));
        }
        catch (NwrefReadException exception)
        {
            status = ReferenceLibraryCacheStatus.Corrupt;
            diagnostics.Add(Diagnostic(
                ReferenceLibraryDiagnosticSeverity.Error,
                exception.Message,
                path));
        }

        stopwatch.Stop();
        var cached = new CachedRead(
            path,
            info.Length,
            info.LastWriteTimeUtc,
            document,
            status,
            stopwatch.Elapsed,
            Math.Max(
                0,
                GC.GetTotalMemory(forceFullCollection: false) - memoryBefore),
            diagnostics);
        lock (_sync)
        {
            _readCache[path] = cached;
        }

        return cached;
    }

    private static async Task<ReferenceLibraryEntry> ApplySourceValidityAsync(
        CachedRead cached,
        string? dataDirectory,
        bool verifyHashes,
        CancellationToken cancellationToken)
    {
        if (cached.Document is null)
        {
            return cached.ToEntry(
                cached.ReadStatus,
                cached.Diagnostics);
        }

        var header = cached.Document.Header;
        var diagnostics = cached.Diagnostics.ToList();
        var expectedCacheName = header.SourcePluginFilename + ".nwref";
        if (!Path.GetFileName(cached.CachePath).Equals(
                expectedCacheName,
                StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add(Diagnostic(
                ReferenceLibraryDiagnosticSeverity.Error,
                $"Cache filename must be '{expectedCacheName}'.",
                cached.CachePath));
            return cached.ToEntry(
                ReferenceLibraryCacheStatus.Incomplete,
                diagnostics);
        }

        if (string.IsNullOrWhiteSpace(dataDirectory)
            || !Directory.Exists(dataDirectory))
        {
            diagnostics.Add(Diagnostic(
                ReferenceLibraryDiagnosticSeverity.Information,
                "The source plugin is unavailable; cached identities remain usable for display.",
                header.SourcePluginFilename));
            return cached.ToEntry(
                ReferenceLibraryCacheStatus.SourceUnavailable,
                diagnostics);
        }

        var sourcePath = Path.Combine(
            Path.GetFullPath(dataDirectory),
            header.SourcePluginFilename);
        if (!File.Exists(sourcePath))
        {
            diagnostics.Add(Diagnostic(
                ReferenceLibraryDiagnosticSeverity.Information,
                "The source plugin was not found in the selected Data directory; cached identities remain usable for display.",
                sourcePath));
            return cached.ToEntry(
                ReferenceLibraryCacheStatus.SourceUnavailable,
                diagnostics);
        }

        var source = new FileInfo(sourcePath);
        if (source.Length != header.SourceFileSize)
        {
            diagnostics.Add(Diagnostic(
                ReferenceLibraryDiagnosticSeverity.Warning,
                "The source plugin size differs from the NWREF fingerprint.",
                sourcePath));
            return cached.ToEntry(
                ReferenceLibraryCacheStatus.SourceChanged,
                diagnostics);
        }

        var timestampMatches =
            new DateTimeOffset(source.LastWriteTimeUtc, TimeSpan.Zero)
                == header.SourceLastModifiedUtc;
        if (!timestampMatches || verifyHashes)
        {
            var fingerprint = await NwrefSourceFingerprinter.CalculateAsync(
                sourcePath,
                cancellationToken).ConfigureAwait(false);
            if (!fingerprint.Sha256.Equals(
                    header.SourceSha256,
                    StringComparison.OrdinalIgnoreCase))
            {
                diagnostics.Add(Diagnostic(
                    ReferenceLibraryDiagnosticSeverity.Warning,
                    "The source plugin SHA-256 differs from the NWREF fingerprint.",
                    sourcePath));
                return cached.ToEntry(
                    ReferenceLibraryCacheStatus.SourceChanged,
                    diagnostics);
            }
        }

        return cached.ToEntry(
            ReferenceLibraryCacheStatus.Valid,
            diagnostics);
    }

    private static List<ReferenceLibraryEntry> MarkDuplicates(
        List<ReferenceLibraryEntry> entries,
        ICollection<ReferenceLibraryDiagnostic> diagnostics)
    {
        var duplicatePaths = entries
            .Where(entry => entry.SourcePluginName is not null)
            .GroupBy(
                entry => entry.SourcePluginName!,
                StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Select(entry => entry.CachePath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var identityCandidates = entries.Where(entry =>
                entry.Document is not null && !duplicatePaths.Contains(
                    entry.CachePath))
            .ToArray();
        if (identityCandidates.Length > 1)
        {
            var identityOwners = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var entry in identityCandidates)
            {
                foreach (var identity in entry.Document!.Identities)
                {
                    if (identityOwners.TryGetValue(
                            identity.SourceIdentity,
                            out var owner))
                    {
                        duplicatePaths.Add(owner);
                        duplicatePaths.Add(entry.CachePath);
                    }
                    else
                    {
                        identityOwners.Add(
                            identity.SourceIdentity,
                            entry.CachePath);
                    }
                }
            }
        }

        if (duplicatePaths.Count == 0)
        {
            return entries;
        }

        diagnostics.Add(Diagnostic(
            ReferenceLibraryDiagnosticSeverity.Error,
            "Duplicate source-plugin caches or source identities were detected. Affected caches are excluded from resolution.",
            null));
        return entries.Select(entry =>
            duplicatePaths.Contains(entry.CachePath)
                ? entry.WithStatus(
                    ReferenceLibraryCacheStatus.Duplicate,
                    Diagnostic(
                        ReferenceLibraryDiagnosticSeverity.Error,
                        "This cache duplicates a source plugin or identity in another cache.",
                        entry.CachePath))
                : entry).ToList();
    }

    private static ReferenceLibraryDiagnostic Diagnostic(
        ReferenceLibraryDiagnosticSeverity severity,
        string message,
        string? context) => new(severity, message, context);

    private sealed record CachedRead(
        string CachePath,
        long CacheFileSize,
        DateTime CacheLastModifiedUtc,
        NwrefDocument? Document,
        ReferenceLibraryCacheStatus ReadStatus,
        TimeSpan LoadTime,
        long EstimatedMemoryBytes,
        IReadOnlyList<ReferenceLibraryDiagnostic> Diagnostics)
    {
        public ReferenceLibraryEntry ToEntry(
            ReferenceLibraryCacheStatus status,
            IEnumerable<ReferenceLibraryDiagnostic> diagnostics)
        {
            return new ReferenceLibraryEntry(
                CachePath,
                Document?.Header.SourcePluginFilename,
                Document?.Identities.Count ?? 0,
                CacheFileSize,
                status,
                LoadTime,
                EstimatedMemoryBytes,
                diagnostics,
                Document);
        }
    }
}
