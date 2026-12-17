using System.Text;
using System.Text.RegularExpressions;
using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.PluginBench;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum SkyrimScribeRecoveryState
{
    None,
    Available,
    Unreadable,
}

public sealed record SkyrimScribeScript(
    string ScriptName,
    string Path,
    string Text,
    DateTimeOffset LastModifiedUtc,
    SkyrimScribeRecoveryState RecoveryState,
    string? RecoveryText = null,
    string? Diagnostic = null,
    bool IsVisible = true,
    string? DeclaredScriptName = null)
{
    public string DisplayScriptName => DeclaredScriptName ?? ScriptName;
}

public sealed class SkyrimScribeWorkspaceService
{
    private static readonly Regex ScriptNamePattern = new(
        "^[A-Za-z_][A-Za-z0-9_]*$",
        RegexOptions.CultureInvariant);
    private readonly PluginBenchProject _project;

    public SkyrimScribeWorkspaceService(PluginBenchProject project)
    {
        _project = project ?? throw new ArgumentNullException(nameof(project));
        RootDirectory = Contained(Path.Combine(project.DraftsDirectory, "Scribe"));
        RecoveryDirectory = Contained(Path.Combine(RootDirectory, ".recovery"));
        VerificationDirectory = Contained(Path.Combine(RootDirectory, ".verify"));
    }

    public string RootDirectory { get; }
    public string RecoveryDirectory { get; }
    public string VerificationDirectory { get; }

    public async Task<IReadOnlyList<SkyrimScribeScript>> EnumerateAsync(
        CancellationToken cancellationToken = default)
    {
        var files = Directory.Exists(RootDirectory)
            ? Directory.EnumerateFiles(
                RootDirectory, "*.psc", SearchOption.TopDirectoryOnly)
            .OrderBy(value => Path.GetFileName(value),
                StringComparer.OrdinalIgnoreCase)
            .ToArray()
            : [];
        var duplicate = files.GroupBy(Path.GetFileName,
                StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new PluginBenchException(
                $"Scribe contains duplicate case-insensitive script name '{duplicate.Key}'.");
        var result = new List<SkyrimScribeScript>();
        foreach (var path in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Add(await ReadPathAsync(path, cancellationToken));
        }
        if (Directory.Exists(RecoveryDirectory))
        {
            var visibleNames = files.Select(Path.GetFileNameWithoutExtension)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var recoveryPath in Directory.EnumerateFiles(
                         RecoveryDirectory, "*.psc.recovery",
                         SearchOption.TopDirectoryOnly)
                     .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var recoveryName = Path.GetFileName(recoveryPath)[..^".psc.recovery".Length];
                if (visibleNames.Contains(recoveryName)) continue;
                ValidateName(recoveryName);
                try
                {
                    var recoveryText = await File.ReadAllTextAsync(
                        recoveryPath, Encoding.UTF8, cancellationToken);
                    result.Add(new SkyrimScribeScript(
                        recoveryName, ScriptPath(recoveryName), string.Empty,
                        File.GetLastWriteTimeUtc(recoveryPath),
                        SkyrimScribeRecoveryState.Available, recoveryText,
                        IsVisible: false,
                        DeclaredScriptName: GetDeclaredScriptName(recoveryText)));
                }
                catch (Exception exception) when (exception is IOException
                    or UnauthorizedAccessException or DecoderFallbackException)
                {
                    result.Add(new SkyrimScribeScript(
                        recoveryName, ScriptPath(recoveryName), string.Empty,
                        File.GetLastWriteTimeUtc(recoveryPath),
                        SkyrimScribeRecoveryState.Unreadable,
                        Diagnostic: "Recovery text could not be read: " + exception.Message,
                        IsVisible: false));
                }
            }
        }
        result.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(
            left.ScriptName, right.ScriptName));
        return result.AsReadOnly();
    }

    public Task<SkyrimScribeScript> ReadAsync(
        string scriptName,
        CancellationToken cancellationToken = default) =>
        ReadPathAsync(ScriptPath(scriptName), cancellationToken);

    public async Task<string?> ReadRecoveryAsync(
        string scriptName,
        CancellationToken cancellationToken = default)
    {
        var path = RecoveryPath(scriptName);
        return File.Exists(path)
            ? await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken)
            : null;
    }

    public async Task<SkyrimScribeScript> SaveAsync(
        string scriptName,
        string declaredScriptName,
        string text,
        CancellationToken cancellationToken = default)
    {
        ValidateName(scriptName);
        ValidateName(declaredScriptName);
        ArgumentNullException.ThrowIfNull(text);
        if (!scriptName.Equals(declaredScriptName,
                StringComparison.OrdinalIgnoreCase))
            throw new PluginBenchException(
                $"Scriptname '{declaredScriptName}' must match file '{scriptName}.psc'.");
        Directory.CreateDirectory(RootDirectory);
        RejectCaseCollision(scriptName);
        var path = ScriptPath(scriptName);
        await WriteAtomicAsync(path, text, cancellationToken);
        await DiscardRecoveryAsync(scriptName, cancellationToken);
        return await ReadPathAsync(path, cancellationToken);
    }

    public async Task<SkyrimScribeScript> RenameAsync(
        string oldScriptName,
        string newScriptName,
        string? currentText = null,
        CancellationToken cancellationToken = default)
    {
        ValidateName(oldScriptName);
        ValidateName(newScriptName);
        var oldPath = ScriptPath(oldScriptName);
        if (!File.Exists(oldPath))
            throw new FileNotFoundException(
                $"Scribe script '{oldScriptName}.psc' does not exist.", oldPath);
        if (oldScriptName.Equals(newScriptName, StringComparison.Ordinal))
            return await ReadPathAsync(oldPath, cancellationToken);
        var source = currentText ?? await File.ReadAllTextAsync(
            oldPath, Encoding.UTF8, cancellationToken);
        var renamedSource = RenameDeclaration(
            source, oldScriptName, newScriptName);
        var newPath = ScriptPath(newScriptName);
        var caseOnly = oldScriptName.Equals(
            newScriptName, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && File.Exists(newPath))
            throw new PluginBenchException(
                $"Scribe script '{newScriptName}.psc' already exists.");
        if (!caseOnly) RejectCaseCollision(newScriptName);

        if (caseOnly)
        {
            var temporary = oldPath + ".rename." + Guid.NewGuid().ToString("N") + ".tmp";
            File.Move(oldPath, temporary);
            try
            {
                await WriteAtomicAsync(newPath, renamedSource, cancellationToken);
                File.Delete(temporary);
            }
            catch
            {
                if (File.Exists(newPath)) File.Delete(newPath);
                if (File.Exists(temporary)) File.Move(temporary, oldPath);
                throw;
            }
        }
        else
        {
            await WriteAtomicAsync(newPath, renamedSource, cancellationToken);
            try { File.Delete(oldPath); }
            catch
            {
                if (File.Exists(newPath)) File.Delete(newPath);
                throw;
            }
        }
        await DiscardRecoveryAsync(oldScriptName, cancellationToken);
        await DiscardRecoveryAsync(newScriptName, cancellationToken);
        return await ReadPathAsync(newPath, cancellationToken);
    }

    public async Task WriteRecoveryAsync(
        string scriptName,
        string text,
        CancellationToken cancellationToken = default)
    {
        ValidateName(scriptName);
        ArgumentNullException.ThrowIfNull(text);
        Directory.CreateDirectory(RecoveryDirectory);
        await WriteAtomicAsync(RecoveryPath(scriptName), text, cancellationToken);
    }

    public Task DiscardRecoveryAsync(
        string scriptName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = RecoveryPath(scriptName);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(
        string scriptName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ScriptPath(scriptName);
        if (File.Exists(path)) File.Delete(path);
        var recovery = RecoveryPath(scriptName);
        if (File.Exists(recovery)) File.Delete(recovery);
        return Task.CompletedTask;
    }

    public string CreateVerificationDirectory()
    {
        Directory.CreateDirectory(VerificationDirectory);
        var path = Contained(Path.Combine(
            VerificationDirectory, Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(path);
        return path;
    }

    public void DeleteVerificationDirectory(string path)
    {
        var contained = Contained(path);
        var root = VerificationDirectory.TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!contained.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new PluginBenchException(
                "Compiler staging cleanup escaped the Scribe verification directory.");
        if (Directory.Exists(contained)) Directory.Delete(contained, recursive: true);
    }

    public static void ValidateName(string scriptName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptName);
        if (!ScriptNamePattern.IsMatch(scriptName.Trim()))
            throw new PluginBenchException(
                "Papyrus script names must begin with a letter or underscore and contain only letters, digits, or underscores.");
    }

    private async Task<SkyrimScribeScript> ReadPathAsync(
        string path,
        CancellationToken cancellationToken)
    {
        path = Contained(path);
        if (!File.Exists(path)) throw new FileNotFoundException(
            $"Scribe script '{path}' does not exist.", path);
        var name = Path.GetFileNameWithoutExtension(path);
        var text = await File.ReadAllTextAsync(path, Encoding.UTF8,
            cancellationToken);
        var recoveryPath = RecoveryPath(name);
        try
        {
            var recovery = File.Exists(recoveryPath)
                ? await File.ReadAllTextAsync(recoveryPath, Encoding.UTF8,
                    cancellationToken)
                : null;
            return new SkyrimScribeScript(
                name,
                path,
                text,
                File.GetLastWriteTimeUtc(path),
                recovery is null
                    ? SkyrimScribeRecoveryState.None
                    : SkyrimScribeRecoveryState.Available,
                recovery,
                DeclaredScriptName: GetDeclaredScriptName(text));
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException or DecoderFallbackException)
        {
            return new SkyrimScribeScript(
                name, path, text, File.GetLastWriteTimeUtc(path),
                SkyrimScribeRecoveryState.Unreadable,
                Diagnostic: "Recovery text could not be read: " + exception.Message);
        }
    }

    private void RejectCaseCollision(string scriptName)
    {
        if (!Directory.Exists(RootDirectory)) return;
        var expected = scriptName + ".psc";
        var conflict = Directory.EnumerateFiles(
                RootDirectory, "*.psc", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .FirstOrDefault(value => value is not null
                && value.Equals(expected, StringComparison.OrdinalIgnoreCase)
                && !value.Equals(expected, StringComparison.Ordinal));
        if (conflict is not null)
            throw new PluginBenchException(
                $"Script '{expected}' conflicts with existing '{conflict}'.");
    }

    private string ScriptPath(string scriptName)
    {
        ValidateName(scriptName);
        return Contained(Path.Combine(RootDirectory, scriptName.Trim() + ".psc"));
    }

    private string RecoveryPath(string scriptName)
    {
        ValidateName(scriptName);
        return Contained(Path.Combine(
            RecoveryDirectory, scriptName.Trim() + ".psc.recovery"));
    }

    private string Contained(string path)
    {
        var projectRoot = Path.GetFullPath(_project.ProjectDirectory)
            .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(path);
        if (!candidate.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
            throw new PluginBenchException(
                $"Scribe path escapes the PluginBench project: '{path}'.");
        return candidate;
    }

    private static async Task WriteAtomicAsync(
        string path,
        string text,
        CancellationToken cancellationToken)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text,
                new UTF8Encoding(false), cancellationToken);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static string? GetDeclaredScriptName(string source)
    {
        var names = new PapyrusParser().Parse(source).Tree.Root
            .DescendantsAndSelf().Where(value =>
                value.Kind == PapyrusSyntaxKind.ScriptHeader)
            .Select(value => value.Name).Where(value => value is not null)
            .ToArray();
        return names.Length == 1 ? names[0] : null;
    }

    private static string RenameDeclaration(
        string source,
        string expectedName,
        string newName)
    {
        var headers = new PapyrusParser().Parse(source).Tree.Root
            .DescendantsAndSelf().Where(value =>
                value.Kind == PapyrusSyntaxKind.ScriptHeader).ToArray();
        if (headers.Length != 1 || headers[0].Name is not { } declared)
            throw new PluginBenchException(
                "Scribe rename requires exactly one valid Scriptname declaration.");
        if (!declared.Equals(expectedName, StringComparison.OrdinalIgnoreCase))
            throw new PluginBenchException(
                $"Declared Scriptname '{declared}' does not match file '{expectedName}.psc'.");
        var tokens = new PapyrusLexer().Lex(source).Tokens;
        var keywordIndex = Array.FindIndex(tokens.ToArray(), value =>
            value.Text.Equals("Scriptname", StringComparison.OrdinalIgnoreCase));
        var nameToken = keywordIndex < 0 ? null : tokens.Skip(keywordIndex + 1)
            .TakeWhile(value => value.Kind != PapyrusTokenKind.NewLine)
            .FirstOrDefault(value => value.Kind is PapyrusTokenKind.Identifier
                or PapyrusTokenKind.Keyword);
        if (nameToken is null)
            throw new PluginBenchException(
                "Scribe could not locate the declared script-name token.");
        return source.Remove(nameToken.Span.Start.Offset, nameToken.Span.Length)
            .Insert(nameToken.Span.Start.Offset, newName);
    }
}
