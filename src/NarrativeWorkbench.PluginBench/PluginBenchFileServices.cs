using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NarrativeWorkbench.PluginBench;

public static class PluginBenchFingerprintService
{
    public static async Task<PluginBenchFingerprint> CalculateAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(path);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
        {
            throw new FileNotFoundException(
                $"Plugin file does not exist: '{fullPath}'.",
                fullPath);
        }

        await using var stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return new PluginBenchFingerprint(
            info.Length,
            new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
            Convert.ToHexString(hash));
    }
}

public sealed class PluginBenchManifestStore
{
    private static readonly JsonSerializerOptions Options = CreateOptions();
    private readonly PluginBenchValidationService _validator;

    public PluginBenchManifestStore(
        PluginBenchValidationService? validator = null)
    {
        _validator = validator ?? new PluginBenchValidationService();
    }

    public byte[] Serialize(PluginBenchManifest manifest)
    {
        _validator.ValidateManifest(manifest);
        return JsonSerializer.SerializeToUtf8Bytes(manifest, Options);
    }

    public PluginBenchManifest Deserialize(
        ReadOnlySpan<byte> json,
        string sourceContext)
    {
        try
        {
            using var parsed = JsonDocument.Parse(json.ToArray());
            if (!parsed.RootElement.TryGetProperty(
                    "formatVersion",
                    out var version)
                || !version.TryGetInt32(out var value)
                || value < PluginBenchManifestVersion.OldestSupported
                || value > PluginBenchManifestVersion.Current)
            {
                throw new PluginBenchException(
                    $"Project '{sourceContext}' uses an unsupported or "
                    + "missing manifest version.");
            }

            var manifest = JsonSerializer.Deserialize<PluginBenchManifest>(
                    json,
                    Options)
                ?? throw new PluginBenchException(
                    $"Project '{sourceContext}' has no manifest content.");
            if (manifest.FormatVersion < PluginBenchManifestVersion.Current)
            {
                manifest = manifest.UpgradeToCurrentVersion();
            }

            _validator.ValidateManifest(manifest);
            return manifest;
        }
        catch (PluginBenchException)
        {
            throw;
        }
        catch (Exception exception)
            when (exception is JsonException
                or ArgumentException
                or InvalidOperationException)
        {
            throw new PluginBenchException(
                $"Project manifest '{sourceContext}' is corrupt or invalid: "
                + exception.Message,
                exception);
        }
    }

    public async Task<PluginBenchManifest> ReadAsync(
        string manifestPath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(manifestPath);
        try
        {
            var bytes = await File.ReadAllBytesAsync(
                fullPath,
                cancellationToken);
            return Deserialize(bytes, fullPath);
        }
        catch (PluginBenchException)
        {
            throw;
        }
        catch (Exception exception)
            when (exception is IOException
                or UnauthorizedAccessException)
        {
            throw new PluginBenchException(
                $"Could not read PluginBench project '{fullPath}': "
                + exception.Message,
                exception);
        }
    }

    public async Task WriteAtomicAsync(
        PluginBenchManifest manifest,
        string manifestPath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(manifestPath);
        Directory.CreateDirectory(
            Path.GetDirectoryName(fullPath)
            ?? throw new PluginBenchException(
                "The project manifest has no parent directory."));
        var temporary = fullPath + $".{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(
                temporary,
                Serialize(manifest),
                cancellationToken);
            var verified = await ReadAsync(temporary, cancellationToken);
            if (verified.ProjectId != manifest.ProjectId)
            {
                throw new PluginBenchException(
                    "Temporary manifest verification returned a different "
                    + "project ID.");
            }

            File.Move(temporary, fullPath, true);
            _ = await ReadAsync(fullPath, cancellationToken);
        }
        finally
        {
            TryDelete(temporary);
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
            // Cleanup must not replace the manifest write failure.
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
