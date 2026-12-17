using System.IO.Compression;
using System.Text.Json;

namespace NarrativeWorkbench.ReferenceFormat;

public sealed class NwrefWriter
{
    public async Task WriteAsync(
        string path,
        NwrefDocument document,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(document);
        NwrefValidator.ValidateForWrite(document);

        await using var file = new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var gzip = new GZipStream(
            file,
            CompressionLevel.SmallestSize,
            leaveOpen: false);
        await JsonSerializer.SerializeAsync(
            gzip,
            document,
            NwrefJson.Options,
            cancellationToken);
    }
}
