using System.Diagnostics;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimPapyrusCompilerSettings(
    string? CompilerPath,
    string? FlagsPath,
    IReadOnlyList<string> ImportDirectories,
    TimeSpan Timeout)
{
    public static SkyrimPapyrusCompilerSettings Disabled { get; } =
        new(null, null, [], TimeSpan.FromSeconds(30));
}

public sealed record SkyrimPapyrusCompilerDiagnostic(
    string Message,
    int? Line = null,
    int? Column = null,
    bool IsError = true);

public sealed record SkyrimPapyrusCompilerResult(
    bool IsConfigured,
    bool Succeeded,
    bool WasCancelled,
    bool TimedOut,
    int? ExitCode,
    string SourceSha256,
    TimeSpan Duration,
    IReadOnlyList<SkyrimPapyrusCompilerDiagnostic> Diagnostics,
    string StandardOutput,
    string StandardError,
    string? CleanupDiagnostic = null);

public sealed record SkyrimPapyrusProcessRequest(
    string ExecutablePath,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    TimeSpan Timeout);

public sealed record SkyrimPapyrusProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut);

public interface ISkyrimPapyrusProcessRunner
{
    Task<SkyrimPapyrusProcessResult> RunAsync(
        SkyrimPapyrusProcessRequest request,
        CancellationToken cancellationToken = default);
}

public sealed class SkyrimPapyrusProcessRunner : ISkyrimPapyrusProcessRunner
{
    public async Task<SkyrimPapyrusProcessResult> RunAsync(
        SkyrimPapyrusProcessRequest request,
        CancellationToken cancellationToken = default)
    {
        var start = new ProcessStartInfo(request.ExecutablePath)
        {
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in request.Arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        if (!process.Start()) throw new InvalidOperationException(
            "The Papyrus compiler process could not be started.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        timeout.CancelAfter(request.Timeout);
        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            timedOut = true;
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
        }
        return new SkyrimPapyrusProcessResult(
            process.ExitCode,
            await output,
            await error,
            timedOut);
    }
}

public sealed class SkyrimPapyrusCompilerService
{
    private static readonly Regex LocationPattern = new(
        @"(?:(?:\(|\[)?(?<line>\d+)(?:,|:)(?<column>\d+)(?:\)|\])?)",
        RegexOptions.CultureInvariant);
    private readonly ISkyrimPapyrusProcessRunner _runner;

    public SkyrimPapyrusCompilerService(
        ISkyrimPapyrusProcessRunner? runner = null) =>
        _runner = runner ?? new SkyrimPapyrusProcessRunner();

    public async Task<SkyrimPapyrusCompilerResult> VerifyAsync(
        SkyrimScribeWorkspaceService workspace,
        SkyrimPapyrusCompilerSettings settings,
        string scriptName,
        string sourceText,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(settings);
        SkyrimScribeWorkspaceService.ValidateName(scriptName);
        ArgumentNullException.ThrowIfNull(sourceText);
        var hash = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(sourceText)));
        string? cleanupDiagnostic = null;
        if (string.IsNullOrWhiteSpace(settings.CompilerPath)
            || !File.Exists(settings.CompilerPath))
            return Result(false, false, false, false, null, TimeSpan.Zero,
                [new SkyrimPapyrusCompilerDiagnostic(
                    "PapyrusCompiler.exe is not configured or does not exist.")],
                string.Empty, string.Empty);
        if (!string.IsNullOrWhiteSpace(settings.FlagsPath)
            && !File.Exists(settings.FlagsPath))
            return Result(true, false, false, false, null, TimeSpan.Zero,
                [new SkyrimPapyrusCompilerDiagnostic(
                    $"Papyrus flags file does not exist: '{settings.FlagsPath}'.")],
                string.Empty, string.Empty);
        var missingImport = settings.ImportDirectories.FirstOrDefault(
            path => !string.IsNullOrWhiteSpace(path) && !Directory.Exists(path));
        if (missingImport is not null)
            return Result(true, false, false, false, null, TimeSpan.Zero,
                [new SkyrimPapyrusCompilerDiagnostic(
                    $"Papyrus import directory does not exist: '{missingImport}'.")],
                string.Empty, string.Empty);

        var staging = workspace.CreateVerificationDirectory();
        var timer = Stopwatch.StartNew();
        SkyrimPapyrusCompilerResult? coreResult = null;
        try
        {
            var sourcePath = Path.Combine(staging, scriptName + ".psc");
            var outputPath = Path.Combine(staging, "output");
            Directory.CreateDirectory(outputPath);
            await File.WriteAllTextAsync(sourcePath, sourceText,
                new UTF8Encoding(false), cancellationToken);
            var imports = new[] { workspace.RootDirectory }
                .Concat(settings.ImportDirectories)
                .Where(Directory.Exists)
                .Select(Path.GetFullPath)
                .Distinct(StringComparer.OrdinalIgnoreCase);
            var arguments = new List<string>
            {
                sourcePath,
                "-quiet",
                "-output=" + outputPath,
                "-import=" + string.Join(';', imports),
            };
            if (!string.IsNullOrWhiteSpace(settings.FlagsPath))
                arguments.Add("-flags=" + Path.GetFullPath(settings.FlagsPath));
            SkyrimPapyrusProcessResult process;
            try
            {
                process = await _runner.RunAsync(new SkyrimPapyrusProcessRequest(
                    Path.GetFullPath(settings.CompilerPath), arguments, staging,
                    settings.Timeout <= TimeSpan.Zero
                        ? TimeSpan.FromSeconds(30) : settings.Timeout),
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                timer.Stop();
                coreResult = Result(true, false, true, false, null, timer.Elapsed,
                    [new SkyrimPapyrusCompilerDiagnostic("Compiler verification was cancelled.", IsError: false)],
                    string.Empty, string.Empty);
                process = new SkyrimPapyrusProcessResult(
                    -1, string.Empty, string.Empty, false);
            }
            if (coreResult?.WasCancelled != true)
            {
                timer.Stop();
                var diagnostics = ParseDiagnostics(process.StandardOutput,
                        process.StandardError)
                    .ToList();
                if (process.TimedOut)
                    diagnostics.Add(new SkyrimPapyrusCompilerDiagnostic(
                        $"Papyrus compiler exceeded the {settings.Timeout.TotalSeconds:0}-second timeout."));
                if (process.ExitCode != 0 && diagnostics.Count == 0)
                    diagnostics.Add(new SkyrimPapyrusCompilerDiagnostic(
                        $"Papyrus compiler exited with code {process.ExitCode}."));
                coreResult = Result(true,
                    process.ExitCode == 0 && !process.TimedOut,
                    false, process.TimedOut, process.ExitCode, timer.Elapsed,
                    diagnostics, process.StandardOutput, process.StandardError);
            }
        }
        catch (OperationCanceledException)
        {
            timer.Stop();
            coreResult = Result(true, false, true, false, null, timer.Elapsed,
                [new SkyrimPapyrusCompilerDiagnostic(
                    "Compiler verification was cancelled.", IsError: false)],
                string.Empty, string.Empty);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException or Win32Exception
            or InvalidOperationException)
        {
            timer.Stop();
            coreResult = Result(true, false, false, false, null, timer.Elapsed,
                [new SkyrimPapyrusCompilerDiagnostic(
                    "Papyrus compiler verification could not run: " + exception.Message)],
                string.Empty, string.Empty);
        }
        finally
        {
            try { workspace.DeleteVerificationDirectory(staging); }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException)
            {
                cleanupDiagnostic = "Compiler staging cleanup failed: "
                    + exception.Message;
            }
        }
        return coreResult! with { CleanupDiagnostic = cleanupDiagnostic };

        SkyrimPapyrusCompilerResult Result(
            bool configured, bool succeeded, bool cancelled, bool timedOut,
            int? exitCode, TimeSpan duration,
            IReadOnlyList<SkyrimPapyrusCompilerDiagnostic> diagnostics,
            string output, string error) => new(
                configured, succeeded, cancelled, timedOut, exitCode, hash,
                duration, diagnostics, output, error, cleanupDiagnostic);
    }

    private static IEnumerable<SkyrimPapyrusCompilerDiagnostic> ParseDiagnostics(
        string output,
        string error)
    {
        foreach (var line in output.Split(['\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries)
                 .Concat(error.Split(['\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries))
                 .Distinct(StringComparer.Ordinal))
        {
            var match = LocationPattern.Match(line);
            yield return new SkyrimPapyrusCompilerDiagnostic(
                line.Trim(),
                match.Success ? int.Parse(match.Groups["line"].Value) : null,
                match.Success ? int.Parse(match.Groups["column"].Value) : null,
                line.Contains("error", StringComparison.OrdinalIgnoreCase));
        }
    }
}
