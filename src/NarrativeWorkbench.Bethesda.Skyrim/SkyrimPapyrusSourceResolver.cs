using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimPapyrusSourceResolution
{
    public SkyrimPapyrusSourceResolution(
        string scriptName,
        SkyrimScriptSourceState state,
        string? sourcePath = null,
        string? content = null,
        string? sha256 = null,
        string? encodingName = null,
        IEnumerable<string>? candidates = null,
        string? diagnostic = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptName);
        ScriptName = scriptName.Trim();
        State = state;
        SourcePath = Normalize(sourcePath);
        Content = content;
        Sha256 = Normalize(sha256);
        EncodingName = Normalize(encodingName);
        Candidates = Array.AsReadOnly((candidates ?? []).ToArray());
        Diagnostic = Normalize(diagnostic);
    }

    public string ScriptName { get; }

    public SkyrimScriptSourceState State { get; }

    public string? SourcePath { get; }

    public string? Content { get; }

    public string? Sha256 { get; }

    public string? EncodingName { get; }

    public IReadOnlyList<string> Candidates { get; }

    public string? Diagnostic { get; }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class SkyrimPapyrusSourceResolver
{
    public async Task<SkyrimPapyrusSourceResolution> ResolveAsync(
        string scriptName,
        string dataDirectory,
        IEnumerable<string>? preferredSourceDirectories = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptName);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedName = Path.GetFileNameWithoutExtension(scriptName.Trim());
        var fileName = normalizedName + ".psc";
        var preferredRoots = (preferredSourceDirectories ?? [])
            .Where(Directory.Exists)
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var defaultRoots = new[]
            {
                Path.Combine(dataDirectory, "Source", "Scripts"),
                Path.Combine(dataDirectory, "Scripts", "Source"),
            }
            .Where(Directory.Exists)
            .Select(Path.GetFullPath)
            .Where(root => !preferredRoots.Contains(
                root,
                StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var enumerationOptions = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            MatchCasing = MatchCasing.CaseInsensitive,
        };
        List<string> FindMatches(string root)
        {
            var matches = new List<string>();
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var candidatePath in Directory.EnumerateFiles(
                         root,
                         "*.psc",
                         enumerationOptions))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.Equals(
                        Path.GetFileName(candidatePath),
                        fileName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(Path.GetFullPath(candidatePath));
                }
            }
            return matches
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        List<string> matches = [];
        string? matchingRoot = null;
        foreach (var root in preferredRoots.Concat(defaultRoots))
        {
            matches = FindMatches(root);
            if (matches.Count > 0)
            {
                matchingRoot = root;
                break;
            }
        }
        if (matches.Count > 1)
        {
            return new SkyrimPapyrusSourceResolution(
                normalizedName,
                SkyrimScriptSourceState.SourceAmbiguous,
                candidates: matches,
                diagnostic:
                    $"Multiple source files match script '{normalizedName}' "
                    + $"within source root '{matchingRoot}'.");
        }

        if (matches.Count == 0)
        {
            var compiledPath = Path.Combine(
                dataDirectory,
                "Scripts",
                normalizedName + ".pex");
            return File.Exists(compiledPath)
                ? new SkyrimPapyrusSourceResolution(
                    normalizedName,
                    SkyrimScriptSourceState.CompiledOnly,
                    candidates: [Path.GetFullPath(compiledPath)],
                    diagnostic:
                        "Compiled Papyrus bytecode exists, but editable "
                        + "source was not found. Workbench does not decompile "
                        + ".pex files.")
                : new SkyrimPapyrusSourceResolution(
                    normalizedName,
                    SkyrimScriptSourceState.SourceMissing,
                    diagnostic:
                        $"No .psc source was found for '{normalizedName}'.");
        }

        var path = matches[0];
        return await ReadExplicitAsync(
            normalizedName,
            path,
            cancellationToken);
    }

    public async Task<SkyrimPapyrusSourceResolution> ReadExplicitAsync(
        string scriptName,
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptName);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        cancellationToken.ThrowIfCancellationRequested();
        var normalizedName = Path.GetFileNameWithoutExtension(scriptName.Trim());
        var path = Path.GetFullPath(sourcePath);
        if (!File.Exists(path))
        {
            return new SkyrimPapyrusSourceResolution(
                normalizedName,
                SkyrimScriptSourceState.SourceMissing,
                diagnostic: $"Papyrus source file '{path}' does not exist.");
        }
        if (!string.Equals(
                Path.GetFileNameWithoutExtension(path),
                normalizedName,
                StringComparison.OrdinalIgnoreCase))
        {
            return new SkyrimPapyrusSourceResolution(
                normalizedName,
                SkyrimScriptSourceState.SourceMissing,
                diagnostic:
                    $"Selected source '{Path.GetFileName(path)}' does not "
                    + $"match script '{normalizedName}'.");
        }

        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(
                   buffer,
                   cancellationToken)) > 0)
        {
            hasher.AppendData(buffer, 0, count);
            await memory.WriteAsync(
                buffer.AsMemory(0, count),
                cancellationToken);
        }

        memory.Position = 0;
        using var reader = new StreamReader(
            memory,
            new UTF8Encoding(
                encoderShouldEmitUTF8Identifier: false,
                throwOnInvalidBytes: true),
            detectEncodingFromByteOrderMarks: true);
        string content;
        try
        {
            content = await reader.ReadToEndAsync(cancellationToken);
        }
        catch (DecoderFallbackException exception)
        {
            return new SkyrimPapyrusSourceResolution(
                normalizedName,
                SkyrimScriptSourceState.SourceUnreadable,
                path,
                sha256: Convert.ToHexString(hasher.GetHashAndReset()),
                candidates: [path],
                diagnostic: "Papyrus source is not valid UTF-8 and has no "
                    + "recognized byte-order mark. Select or convert the "
                    + "source encoding before editing. " + exception.Message);
        }
        return new SkyrimPapyrusSourceResolution(
            normalizedName,
            SkyrimScriptSourceState.SourceResolved,
            path,
            content,
            Convert.ToHexString(hasher.GetHashAndReset()),
            reader.CurrentEncoding.WebName,
            [path]);
    }
}

public static class SkyrimPapyrusFragmentLocator
{
    public static int? FindLine(string sourceText, string? fragmentName)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        if (string.IsNullOrWhiteSpace(fragmentName))
        {
            return null;
        }

        var expected = fragmentName.Trim();
        var lines = sourceText.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimStart();
            if (StartsDeclaration(line, "Function", expected)
                || StartsDeclaration(line, "Event", expected))
            {
                return index + 1;
            }
        }

        return null;
    }

    private static bool StartsDeclaration(
        string line,
        string keyword,
        string expected)
    {
        if (!line.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var remainder = line[keyword.Length..].TrimStart();
        var end = remainder.IndexOfAny(['(', ' ', '\t']);
        var name = end < 0 ? remainder : remainder[..end];
        return string.Equals(name, expected, StringComparison.OrdinalIgnoreCase);
    }
}
