using System.Diagnostics;
using System.IO;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.ReferenceBuilder;

public sealed class ReferenceBuildService
{
    public const string SkyrimSeAdapterIdentifier = "bethesda.skyrimse";

    private readonly IReferenceIdentityScanner _scanner;
    private readonly NwrefWriter _writer;
    private readonly NwrefReader _reader;

    public ReferenceBuildService()
        : this(
            new MutagenSkyrimIdentityScanner(),
            new NwrefWriter(),
            new NwrefReader())
    {
    }

    public ReferenceBuildService(
        IReferenceIdentityScanner scanner,
        NwrefWriter writer,
        NwrefReader reader)
    {
        _scanner = scanner ?? throw new ArgumentNullException(nameof(scanner));
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
    }

    public async Task<ReferenceBuildResult> BuildAsync(
        ReferenceBuildRequest request,
        IProgress<ReferenceBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sourcePath = ValidateSourcePath(request.SourcePluginPath);
        var outputPath = ValidateOutputPath(request.OutputPath);
        if (string.Equals(
            sourcePath,
            outputPath,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The output path cannot be the source plugin path.",
                nameof(request));
        }

        var outputDirectory = Path.GetDirectoryName(outputPath)!;
        Directory.CreateDirectory(outputDirectory);
        var temporaryPath = Path.Combine(
            outputDirectory,
            $".{Path.GetFileName(outputPath)}.{Guid.NewGuid():N}.tmp");
        var stopwatch = Stopwatch.StartNew();

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new ReferenceBuildProgress(
                "Fingerprinting source",
                0,
                0));
            var fingerprint = await NwrefSourceFingerprinter.CalculateAsync(
                sourcePath,
                cancellationToken);

            var scan = await _scanner.ScanAsync(
                sourcePath,
                progress,
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var identities = scan.Identities
                .OrderBy(
                    identity => identity.SourceIdentity,
                    StringComparer.Ordinal)
                .ToArray();
            var counts = identities
                .GroupBy(identity => identity.RecordType, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.Count(),
                    StringComparer.Ordinal);
            var actors = scan.ActorRecords
                .OrderBy(
                    actor => actor.SourceIdentity,
                    StringComparer.Ordinal)
                .ToArray();
            var actorCounts = actors
                .GroupBy(actor => actor.Kind.ToString(), StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.Count(),
                    StringComparer.Ordinal);
            var header = new NwrefHeader(
                NwrefFormatVersion.Current,
                SkyrimSeAdapterIdentifier,
                Path.GetFileName(sourcePath),
                scan.SourceModKey,
                fingerprint.FileSize,
                fingerprint.LastModifiedUtc,
                fingerprint.Sha256,
                DateTimeOffset.UtcNow,
                identities.Length,
                counts,
                actors.Length,
                actorCounts,
                scan.DeclaredMasters);
            var document = new NwrefDocument(
                header,
                identities,
                actors);

            progress?.Report(new ReferenceBuildProgress(
                "Writing compressed cache",
                identities.Length,
                0));
            await _writer.WriteAsync(
                temporaryPath,
                document,
                cancellationToken);

            progress?.Report(new ReferenceBuildProgress(
                "Verifying cache",
                identities.Length,
                identities.Length));
            var verified = await _reader.ReadAsync(
                temporaryPath,
                cancellationToken);
            Verify(document, verified);

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, outputPath, overwrite: true);
            stopwatch.Stop();
            var outputSize = new FileInfo(outputPath).Length;
            var actorBaseCount = actors.Count(actor =>
                actor.Kind == NwrefActorRecordKind.ActorBase);
            var placedReferenceCount = actors.Count(actor =>
                actor.Kind == NwrefActorRecordKind.PlacedReference);
            var uniqueActorCount = actors.Count(actor =>
                actor.UniquenessState
                    == NwrefActorUniquenessState.UniqueConfirmed);
            var linkedReferenceCount = actors.Count(actor =>
                actor.Kind == NwrefActorRecordKind.PlacedReference
                && actor.ActorBaseIdentity is not null);
            var unresolvedActorLikeCount = actors.Count(actor =>
                actor.Kind == NwrefActorRecordKind.Unresolved
                || (actor.Kind == NwrefActorRecordKind.PlacedReference
                    && actor.ActorBaseIdentity is null));
            progress?.Report(new ReferenceBuildProgress(
                "Complete",
                identities.Length,
                identities.Length));

            return new ReferenceBuildResult(
                sourcePath,
                outputPath,
                fingerprint.FileSize,
                outputSize,
                identities.Length,
                actorBaseCount,
                placedReferenceCount,
                uniqueActorCount,
                linkedReferenceCount,
                unresolvedActorLikeCount,
                stopwatch.Elapsed,
                fingerprint.FileSize == 0
                    ? 0
                    : (double)outputSize / fingerprint.FileSize,
                scan.Omissions.ToArray());
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException)
        {
            // Cleanup must not replace the build or verification failure.
        }
    }

    private static void Verify(
        NwrefDocument expected,
        NwrefDocument actual)
    {
        NwrefValidator.Validate(actual);
        if (actual.Header.FormatVersion != expected.Header.FormatVersion
            || !string.Equals(
                actual.Header.SourcePluginFilename,
                expected.Header.SourcePluginFilename,
                StringComparison.Ordinal)
            || !string.Equals(
                actual.Header.SourceSha256,
                expected.Header.SourceSha256,
                StringComparison.Ordinal)
            || actual.Header.TotalIdentityRecordCount
                != expected.Header.TotalIdentityRecordCount
            || !actual.Identities.SequenceEqual(expected.Identities))
        {
            throw new NwrefValidationException(
                "The reopened cache does not match its source build metadata.");
        }
        if (actual.Header.TotalActorRecordCount
                != expected.Header.TotalActorRecordCount
            || !actual.ActorRecords.SequenceEqual(expected.ActorRecords)
            || !actual.Header.DeclaredMasters.SequenceEqual(
                expected.Header.DeclaredMasters,
                StringComparer.OrdinalIgnoreCase))
        {
            throw new NwrefValidationException(
                "The reopened actor index does not match the generated cache.");
        }
    }

    private static string ValidateSourcePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path.Trim());
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException(
                "The selected source plugin does not exist.",
                fullPath);
        }

        var extension = Path.GetExtension(fullPath);
        if (extension is not (".esm" or ".esp" or ".esl")
            && !extension.Equals(".esm", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".esp", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".esl", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The source plugin must use the .esm, .esp, or .esl extension.",
                nameof(path));
        }

        return fullPath;
    }

    private static string ValidateOutputPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path.Trim());
        if (!Path.GetExtension(fullPath).Equals(
                ".nwref",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The output file must use the .nwref extension.",
                nameof(path));
        }

        return fullPath;
    }
}
