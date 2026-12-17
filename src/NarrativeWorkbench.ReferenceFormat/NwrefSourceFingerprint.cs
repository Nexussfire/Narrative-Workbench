using System.Security.Cryptography;

namespace NarrativeWorkbench.ReferenceFormat;

public sealed record NwrefSourceFingerprint(
    long FileSize,
    DateTimeOffset LastModifiedUtc,
    string Sha256);

public static class NwrefSourceFingerprinter
{
    public static async Task<NwrefSourceFingerprint> CalculateAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new FileNotFoundException(
                "The source plugin does not exist.",
                info.FullName);
        }

        await using var stream = new FileStream(
            info.FullName,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        info.Refresh();
        return new NwrefSourceFingerprint(
            info.Length,
            new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
            Convert.ToHexString(hash));
    }
}
