using System.IO.Compression;
using System.Text.Json;

namespace NarrativeWorkbench.ReferenceFormat;

public interface INwrefReader
{
    Task<NwrefDocument> ReadAsync(
        string path,
        CancellationToken cancellationToken = default);
}

public sealed class NwrefReader : INwrefReader
{
    public async Task<NwrefDocument> ReadAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        try
        {
            await using var file = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                64 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var gzip = new GZipStream(
                file,
                CompressionMode.Decompress,
                leaveOpen: false);
            var document = await JsonSerializer.DeserializeAsync<NwrefDocument>(
                gzip,
                NwrefJson.Options,
                cancellationToken);
            if (document is null)
            {
                throw new JsonException("The NWREF payload was empty.");
            }

            NwrefValidator.Validate(document);
            return document;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (NwrefValidationException)
        {
            throw;
        }
        catch (Exception exception)
            when (exception is IOException
                or InvalidDataException
                or JsonException
                or NotSupportedException)
        {
            throw new NwrefReadException(
                $"Failed to read NWREF file '{Path.GetFullPath(path)}': "
                + exception.Message,
                exception);
        }
    }
}
