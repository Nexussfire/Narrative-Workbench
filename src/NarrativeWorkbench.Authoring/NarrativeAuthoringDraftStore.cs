namespace NarrativeWorkbench.Authoring;

public sealed class NarrativeAuthoringDocumentReader
{
    private readonly NarrativeAuthoringDocumentSerializer _serializer;
    private readonly NarrativeAuthoringDocumentValidator _validator;

    public NarrativeAuthoringDocumentReader(
        NarrativeAuthoringDocumentSerializer? serializer = null,
        NarrativeAuthoringDocumentValidator? validator = null)
    {
        _serializer = serializer ?? new NarrativeAuthoringDocumentSerializer();
        _validator = validator ?? new NarrativeAuthoringDocumentValidator();
    }

    public async Task<NarrativeAuthoringDocument> ReadAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        try
        {
            var bytes = await File.ReadAllBytesAsync(
                fullPath,
                cancellationToken);
            var document = _serializer.Deserialize(bytes, fullPath);
            _validator.Validate(document);
            return document;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (NarrativeAuthoringDraftException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException)
        {
            throw new NarrativeAuthoringDraftException(
                $"Could not read Workbench draft '{fullPath}': "
                + exception.Message,
                exception);
        }
    }
}

public sealed class NarrativeAuthoringDocumentWriter
{
    private readonly NarrativeAuthoringDocumentSerializer _serializer;
    private readonly NarrativeAuthoringDocumentReader _reader;
    private readonly NarrativeAuthoringDocumentValidator _validator;

    public NarrativeAuthoringDocumentWriter(
        NarrativeAuthoringDocumentSerializer? serializer = null,
        NarrativeAuthoringDocumentReader? reader = null,
        NarrativeAuthoringDocumentValidator? validator = null)
    {
        _serializer = serializer ?? new NarrativeAuthoringDocumentSerializer();
        _validator = validator ?? new NarrativeAuthoringDocumentValidator();
        _reader = reader ?? new NarrativeAuthoringDocumentReader(
            _serializer,
            _validator);
    }

    public async Task<NarrativeAuthoringDocument> WriteAsync(
        NarrativeAuthoringDocument document,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        cancellationToken.ThrowIfCancellationRequested();

        var fullPath = Path.GetFullPath(outputPath);
        _validator.Validate(document);
        _validator.ValidateOutputPath(fullPath, document.SourcePluginPath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new NarrativeAuthoringDraftException(
                $"Draft path '{fullPath}' has no output directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        var backupPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.bak");
        var destinationExisted = File.Exists(fullPath);
        var promoted = false;
        try
        {
            var cleanDocument = document.Clone();
            cleanDocument.MarkSaved(cleanDocument.ModifiedUtc);
            var json = _serializer.Serialize(cleanDocument);
            await File.WriteAllBytesAsync(
                temporaryPath,
                json,
                cancellationToken);

            var temporaryDocument = await _reader.ReadAsync(
                temporaryPath,
                cancellationToken);
            VerifyEquivalent(cleanDocument, temporaryDocument);
            cancellationToken.ThrowIfCancellationRequested();

            if (destinationExisted)
            {
                File.Replace(
                    temporaryPath,
                    fullPath,
                    backupPath,
                    ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temporaryPath, fullPath);
            }

            promoted = true;
            var verified = await _reader.ReadAsync(fullPath, cancellationToken);
            VerifyEquivalent(cleanDocument, verified);
            TryDelete(backupPath);

            return verified;
        }
        catch (Exception primaryException)
        {
            try
            {
                if (promoted)
                {
                    if (File.Exists(backupPath))
                    {
                        File.Move(backupPath, fullPath, overwrite: true);
                    }
                    else if (!destinationExisted && File.Exists(fullPath))
                    {
                        File.Delete(fullPath);
                    }
                }
            }
            catch (Exception rollbackException) when (
                rollbackException is IOException
                or UnauthorizedAccessException)
            {
                throw new NarrativeAuthoringDraftException(
                    "Draft write failed and the previous file could not be "
                    + "restored.",
                    new AggregateException(
                        primaryException,
                        rollbackException));
            }

            throw;
        }
        finally
        {
            TryDelete(temporaryPath);
            TryDelete(backupPath);
        }
    }

    private void VerifyEquivalent(
        NarrativeAuthoringDocument expected,
        NarrativeAuthoringDocument actual)
    {
        if (!_serializer.Serialize(expected).AsSpan().SequenceEqual(
                _serializer.Serialize(actual)))
        {
            throw new NarrativeAuthoringDraftException(
                "Draft verification failed after serialization.");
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
            // Cleanup is best effort; the primary write result remains authoritative.
        }
    }
}
