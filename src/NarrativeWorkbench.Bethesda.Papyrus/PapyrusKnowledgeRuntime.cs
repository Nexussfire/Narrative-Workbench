using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NarrativeWorkbench.Bethesda.Papyrus;

public enum PapyrusKnowledgeRuntimeState
{
    Ready,
    Missing,
    Corrupt,
    UnsupportedVersion,
    Failed,
}

public enum PapyrusKnowledgeRuntimeDiagnosticSeverity
{
    Information,
    Warning,
    Error,
}

public sealed record PapyrusKnowledgeRuntimeDiagnostic(
    PapyrusKnowledgeRuntimeDiagnosticSeverity Severity,
    string Message,
    string? SourceContext = null);

public enum PapyrusKnowledgeImplementationFilter
{
    All,
    Native,
    PscDefined,
}

public sealed record PapyrusKnowledgeSearchQuery(
    string? Text = null,
    PapyrusKnowledgeSymbolKind? Kind = PapyrusKnowledgeSymbolKind.Function,
    PapyrusKnowledgeImplementationFilter Implementation = PapyrusKnowledgeImplementationFilter.All,
    PapyrusRuntimeSourceKind? RuntimeSource = null,
    PapyrusKnowledgeOrigin? Origin = null,
    PapyrusKnowledgeEvidenceState? DeclarationEvidence = null,
    bool DocumentedOnly = false,
    PapyrusKnowledgeDefinitionCompleteness? DefinitionCompleteness = null);

public sealed class PapyrusKnowledgeRuntimeEntry
{
    private static readonly HashSet<string> DefinitionFields = new(
        ["definitionSummary", "definitionCompleteness", "definitionBasis",
         "sourceBehaviorSummary", "observedUsageSummary"],
        StringComparer.Ordinal);

    public PapyrusKnowledgeRuntimeEntry(
        string identity,
        string gameProfile,
        PapyrusKnowledgeSymbolKind symbolKind,
        string canonicalName,
        string owner,
        PapyrusKnowledgeOrigin origin,
        PapyrusKnowledgeDeclaration declaration,
        IReadOnlyList<PapyrusKnowledgeFact>? execution = null,
        IReadOnlyList<PapyrusKnowledgeFact>? semantics = null,
        IReadOnlyList<PapyrusKnowledgeParameterSemantics>? parameterSemantics = null,
        IReadOnlyList<PapyrusKnowledgeFact>? returnSemantics = null,
        IReadOnlyList<PapyrusKnowledgeRelationship>? relationships = null,
        IReadOnlyList<PapyrusKnowledgeFact>? documentation = null,
        IReadOnlyList<PapyrusKnowledgeProvenance>? provenance = null,
        IReadOnlyList<PapyrusKnowledgeUnresolvedField>? unresolvedFields = null,
        PapyrusRuntimeSource? runtimeSource = null)
    {
        Identity = identity;
        GameProfile = gameProfile;
        SymbolKind = symbolKind;
        CanonicalName = canonicalName;
        Owner = owner;
        Origin = origin;
        Declaration = declaration;
        Facts = ReadOnly((execution ?? []).Concat(semantics ?? [])
            .Concat(returnSemantics ?? []).Where(IsUsefulFact));
        ParameterSemantics = ReadOnly((parameterSemantics ?? []).Where(IsUseful));
        Relationships = ReadOnly(relationships ?? []);
        Documentation = ReadOnly((documentation ?? []).Where(IsUsefulFact));
        Provenance = ReadOnly(provenance ?? []);
        UnresolvedFields = ReadOnly(unresolvedFields ?? []);
        RuntimeSource = runtimeSource ?? PapyrusRuntimeSource.Unknown;
        DefinitionSummary = DefinitionFact("definitionSummary")?.Values.SingleOrDefault();
        DefinitionCompleteness = Enum.TryParse<PapyrusKnowledgeDefinitionCompleteness>(
            DefinitionFact("definitionCompleteness")?.Values.SingleOrDefault(), out var completeness)
            ? completeness
            : null;
        DefinitionBasis = DefinitionFact("definitionBasis")?.Values.SingleOrDefault();
        SourceBehaviorSummary = DefinitionFact("sourceBehaviorSummary")?.Values.SingleOrDefault();
        ObservedUsageSummary = DefinitionFact("observedUsageSummary")?.Values.SingleOrDefault();
        DefinitionEvidence = DefinitionFact("definitionSummary")?.Evidence;
    }

    public string Identity { get; }
    public string GameProfile { get; }
    public PapyrusKnowledgeSymbolKind SymbolKind { get; }
    public string CanonicalName { get; }
    public string Owner { get; }
    public string QualifiedName => $"{Owner}.{CanonicalName}";
    public PapyrusKnowledgeOrigin Origin { get; }
    public PapyrusKnowledgeDeclaration Declaration { get; }
    public IReadOnlyList<PapyrusKnowledgeFact> Facts { get; }
    public IReadOnlyList<PapyrusKnowledgeParameterSemantics> ParameterSemantics { get; }
    public IReadOnlyList<PapyrusKnowledgeRelationship> Relationships { get; }
    public IReadOnlyList<PapyrusKnowledgeFact> Documentation { get; }
    public IReadOnlyList<PapyrusKnowledgeProvenance> Provenance { get; }
    public IReadOnlyList<PapyrusKnowledgeUnresolvedField> UnresolvedFields { get; }
    public PapyrusRuntimeSource RuntimeSource { get; }
    public string? DefinitionSummary { get; }
    public PapyrusKnowledgeDefinitionCompleteness? DefinitionCompleteness { get; }
    public string? DefinitionBasis { get; }
    public string? SourceBehaviorSummary { get; }
    public string? ObservedUsageSummary { get; }
    public PapyrusKnowledgeEvidenceState? DefinitionEvidence { get; }
    public string ImplementationLabel => Declaration.IsNative
        ? "Native"
        : "PSC-defined";
    public bool HasDocumentation => Documentation.Any(value =>
            !DefinitionFields.Contains(value.Field) && IsUsefulFact(value))
        || Provenance.Any(value => value.SourceClass == PapyrusKnowledgeSourceClass.CreationKitWiki);

    private PapyrusKnowledgeFact? DefinitionFact(string field)
    {
        var values = Documentation.Where(value => value.Field == field).ToArray();
        if (values.Length > 1)
            throw new InvalidDataException(
                $"Papyrus Knowledge entry '{Identity}' contains duplicate '{field}' facts.");
        return values.SingleOrDefault();
    }

    private static bool IsUseful(PapyrusKnowledgeParameterSemantics value) =>
        IsUsefulFact(value.Meaning) || IsUsefulFact(value.ValueDomain)
        || IsUsefulFact(value.Constraints) || IsUsefulFact(value.Units)
        || IsUsefulFact(value.Polymorphism) || IsUsefulFact(value.Caveats);

    private static bool IsUsefulFact(PapyrusKnowledgeFact value) =>
        value.Evidence != PapyrusKnowledgeEvidenceState.Unknown || value.Values.Count > 0;

    private static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> values) =>
        Array.AsReadOnly(values.ToArray());
}

public sealed class PapyrusKnowledgeSearchResult
{
    public PapyrusKnowledgeSearchResult(
        PapyrusKnowledgeSearchQuery query,
        IEnumerable<PapyrusKnowledgeRuntimeEntry> entries,
        int totalMatches,
        TimeSpan duration)
    {
        Query = query;
        Entries = Array.AsReadOnly(entries.ToArray());
        TotalMatches = totalMatches;
        Duration = duration;
    }

    public PapyrusKnowledgeSearchQuery Query { get; }
    public IReadOnlyList<PapyrusKnowledgeRuntimeEntry> Entries { get; }
    public int TotalMatches { get; }
    public TimeSpan Duration { get; }
}

public interface IPapyrusKnowledgeRuntime
{
    IReadOnlyList<PapyrusKnowledgeRuntimeEntry> Entries { get; }

    bool TryGetByIdentity(string identity,
        out PapyrusKnowledgeRuntimeEntry? entry);

    IReadOnlyList<PapyrusKnowledgeRuntimeEntry> FindExact(
        PapyrusKnowledgeSymbolKind kind,
        string canonicalName) => Entries.Where(value =>
            value.SymbolKind == kind
            && value.CanonicalName.Equals(canonicalName,
                StringComparison.OrdinalIgnoreCase))
        .OrderBy(value => value.Owner, StringComparer.OrdinalIgnoreCase)
        .ThenBy(value => value.Declaration.Signature, StringComparer.Ordinal)
        .ToArray();

    Task<PapyrusKnowledgeSearchResult> SearchAsync(
        PapyrusKnowledgeSearchQuery query,
        CancellationToken cancellationToken = default);
}

public sealed record PapyrusKnowledgeRuntimeLoadResult(
    PapyrusKnowledgeRuntimeState State,
    string LibraryPath,
    IPapyrusKnowledgeRuntime? Runtime,
    TimeSpan Duration,
    long CompressedBytes,
    IReadOnlyList<PapyrusKnowledgeRuntimeDiagnostic> Diagnostics)
{
    public bool IsReady => State == PapyrusKnowledgeRuntimeState.Ready
        && Runtime is not null;
}

public sealed class PapyrusKnowledgeLibraryPathResolver
{
    public const string DefaultDirectory = "PapyrusKnowledge";
    public const string DefaultFilename = "skyrimse-papyrus-knowledge-v3.json.gz";

    private readonly string _applicationDirectory;

    public PapyrusKnowledgeLibraryPathResolver(string? applicationDirectory = null)
    {
        _applicationDirectory = Path.GetFullPath(applicationDirectory
            ?? AppContext.BaseDirectory);
    }

    public string Resolve(string? configuredPath = null)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
            return Path.Combine(_applicationDirectory, DefaultDirectory, DefaultFilename);
        return Path.IsPathFullyQualified(configuredPath)
            ? Path.GetFullPath(configuredPath)
            : Path.GetFullPath(configuredPath, _applicationDirectory);
    }
}

public sealed class PapyrusKnowledgeRuntimeService
{
    private readonly object _sync = new();
    private readonly PapyrusKnowledgeLibraryPathResolver _pathResolver;
    private string? _configuredPath;
    private string? _activePath;
    private Task<PapyrusKnowledgeRuntimeLoadResult>? _loadTask;

    public PapyrusKnowledgeRuntimeService(
        string? configuredPath = null,
        PapyrusKnowledgeLibraryPathResolver? pathResolver = null)
    {
        _configuredPath = NormalizeOptional(configuredPath);
        _pathResolver = pathResolver ?? new();
    }

    public string LibraryPath
    {
        get { lock (_sync) return _pathResolver.Resolve(_configuredPath); }
    }

    public void Configure(string? configuredPath)
    {
        var normalized = NormalizeOptional(configuredPath);
        lock (_sync)
        {
            var next = _pathResolver.Resolve(normalized);
            var current = _pathResolver.Resolve(_configuredPath);
            _configuredPath = normalized;
            if (!next.Equals(current, StringComparison.OrdinalIgnoreCase))
            {
                _activePath = null;
                _loadTask = null;
            }
        }
    }

    public Task<PapyrusKnowledgeRuntimeLoadResult> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        Task<PapyrusKnowledgeRuntimeLoadResult> task;
        lock (_sync)
        {
            var path = _pathResolver.Resolve(_configuredPath);
            if (_loadTask is null || !path.Equals(_activePath,
                    StringComparison.OrdinalIgnoreCase))
            {
                _activePath = path;
                _loadTask = LoadCoreAsync(path);
            }
            task = _loadTask;
        }
        return task.WaitAsync(cancellationToken);
    }

    private static async Task<PapyrusKnowledgeRuntimeLoadResult> LoadCoreAsync(
        string path)
    {
        if (!File.Exists(path))
            return new(PapyrusKnowledgeRuntimeState.Missing, path, null,
                TimeSpan.Zero, 0, Array.AsReadOnly(new[]
                {
                    new PapyrusKnowledgeRuntimeDiagnostic(
                        PapyrusKnowledgeRuntimeDiagnosticSeverity.Error,
                        $"Papyrus Knowledge Library '{path}' does not exist.", path),
                }));
        try
        {
            var size = new FileInfo(path).Length;
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read, 131072, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return await LoadFromStreamAsync(file, path, size);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException or NotSupportedException)
        {
            return new(PapyrusKnowledgeRuntimeState.Failed, path, null,
                TimeSpan.Zero, 0, Array.AsReadOnly(new[]
                {
                    new PapyrusKnowledgeRuntimeDiagnostic(
                        PapyrusKnowledgeRuntimeDiagnosticSeverity.Error,
                        $"Papyrus Knowledge Library '{path}' could not be opened: {exception.Message}",
                        path),
                }));
        }
    }

    public static async Task<PapyrusKnowledgeRuntimeLoadResult> LoadFromStreamAsync(
        Stream compressedStream,
        string sourceContext,
        long compressedBytes = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compressedStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceContext);
        var timer = Stopwatch.StartNew();
        try
        {
            using var gzip = new GZipStream(compressedStream, CompressionMode.Decompress,
                leaveOpen: true);
            var document = await JsonSerializer.DeserializeAsync<RuntimeDocument>(
                gzip, JsonOptions, cancellationToken);
            if (document is null)
                return Failure(PapyrusKnowledgeRuntimeState.Corrupt,
                    "The Papyrus Knowledge Library was empty.");
            document.Validate();
            var runtime = new PapyrusKnowledgeRuntime(document.Entries);
            timer.Stop();
            return new(PapyrusKnowledgeRuntimeState.Ready, sourceContext, runtime,
                timer.Elapsed, compressedBytes,
                Array.AsReadOnly(new[]
                {
                    new PapyrusKnowledgeRuntimeDiagnostic(
                        PapyrusKnowledgeRuntimeDiagnosticSeverity.Information,
                        $"Loaded {runtime.Entries.Count:N0} Papyrus symbols in "
                        + $"{timer.Elapsed.TotalMilliseconds:N0} ms.", sourceContext),
                }));
        }
        catch (InvalidDataException exception)
        {
            var state = exception.Message.Contains("version", StringComparison.OrdinalIgnoreCase)
                ? PapyrusKnowledgeRuntimeState.UnsupportedVersion
                : PapyrusKnowledgeRuntimeState.Corrupt;
            return Failure(state, exception.Message, exception);
        }
        catch (Exception exception) when (exception is JsonException
            or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Failure(PapyrusKnowledgeRuntimeState.Corrupt,
                $"Papyrus Knowledge Library '{sourceContext}' could not be loaded: {exception.Message}",
                exception);
        }

        PapyrusKnowledgeRuntimeLoadResult Failure(
            PapyrusKnowledgeRuntimeState state,
            string message,
            Exception? exception = null)
        {
            timer.Stop();
            return new(state, sourceContext, null, timer.Elapsed, compressedBytes,
                Array.AsReadOnly(new[]
                {
                    new PapyrusKnowledgeRuntimeDiagnostic(
                        PapyrusKnowledgeRuntimeDiagnosticSeverity.Error,
                        message + (exception?.InnerException is { } inner
                            ? $" Inner error: {inner.Message}" : string.Empty), sourceContext),
                }));
        }
    }

    private static string? NormalizeOptional(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : path.Trim();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new RuntimeEntryConverter(), new JsonStringEnumConverter() },
    };

    private sealed class RuntimeEntryConverter
        : JsonConverter<PapyrusKnowledgeRuntimeEntry>
    {
        public override PapyrusKnowledgeRuntimeEntry Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            var value = JsonSerializer.Deserialize<RuntimeEntryDto>(ref reader, options)
                ?? throw new JsonException("A Papyrus runtime entry was null.");
            return new PapyrusKnowledgeRuntimeEntry(
                value.Identity,
                value.GameProfile,
                value.SymbolKind,
                value.CanonicalName,
                value.Owner,
                value.Origin,
                value.Declaration,
                value.Execution,
                value.Semantics,
                value.ParameterSemantics,
                value.ReturnSemantics,
                value.Relationships,
                value.Documentation,
                value.Provenance,
                value.UnresolvedFields,
                value.RuntimeSource);
        }

        public override void Write(Utf8JsonWriter writer,
            PapyrusKnowledgeRuntimeEntry value,
            JsonSerializerOptions options) =>
            throw new NotSupportedException("Runtime entries are read-only projections.");
    }

    private sealed record RuntimeEntryDto(
        string Identity,
        string GameProfile,
        PapyrusKnowledgeSymbolKind SymbolKind,
        string CanonicalName,
        string Owner,
        PapyrusKnowledgeOrigin Origin,
        PapyrusKnowledgeDeclaration Declaration,
        IReadOnlyList<PapyrusKnowledgeFact>? Execution = null,
        IReadOnlyList<PapyrusKnowledgeFact>? Semantics = null,
        IReadOnlyList<PapyrusKnowledgeParameterSemantics>? ParameterSemantics = null,
        IReadOnlyList<PapyrusKnowledgeFact>? ReturnSemantics = null,
        IReadOnlyList<PapyrusKnowledgeRelationship>? Relationships = null,
        IReadOnlyList<PapyrusKnowledgeFact>? Documentation = null,
        IReadOnlyList<PapyrusKnowledgeProvenance>? Provenance = null,
        IReadOnlyList<PapyrusKnowledgeUnresolvedField>? UnresolvedFields = null,
        PapyrusRuntimeSource? RuntimeSource = null);

    private sealed class RuntimeDocument
    {
        [JsonConstructor]
        public RuntimeDocument(int formatVersion, string gameProfile,
            IReadOnlyList<PapyrusKnowledgeRuntimeEntry> entries,
            PapyrusKnowledgeLibraryHeader? header = null)
        {
            FormatVersion = formatVersion;
            GameProfile = gameProfile;
            Entries = Array.AsReadOnly(entries.ToArray());
            Header = header;
        }

        public int FormatVersion { get; }
        public string GameProfile { get; }
        public IReadOnlyList<PapyrusKnowledgeRuntimeEntry> Entries { get; }
        public PapyrusKnowledgeLibraryHeader? Header { get; }

        public void Validate()
        {
            if (FormatVersion != 3)
                throw new InvalidDataException(
                    $"Unsupported Papyrus Knowledge Library version {FormatVersion}; runtime browsing requires v3.");
            if (Header is null)
                throw new InvalidDataException("Papyrus Knowledge Library v3 header is missing.");
            if (Entries.Select(value => value.Identity).Distinct(
                    StringComparer.OrdinalIgnoreCase).Count() != Entries.Count)
                throw new InvalidDataException("Papyrus Knowledge Library contains duplicate identities.");
            if (Header.LocalSymbolCount + Header.ExternalDocumentedSymbolCount != Entries.Count
                || Header.FunctionCount != Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function)
                || Header.EventCount != Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Event)
                || Header.PropertyCount != Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Property))
                throw new InvalidDataException("Papyrus Knowledge Library header counts do not match runtime entries.");
            foreach (var entry in Entries.Where(value => value.RuntimeSource.Kind
                         is PapyrusRuntimeSourceKind.SkyrimScriptExtender
                         or PapyrusRuntimeSourceKind.OtherScriptExtender))
            {
                if (entry.RuntimeSource.Evidence.Count == 0
                    || string.IsNullOrWhiteSpace(entry.RuntimeSource.ExtenderName))
                    throw new InvalidDataException(
                        $"Script Extender entry '{entry.Identity}' lacks classification evidence.");
                if (entry.RuntimeSource.Kind == PapyrusRuntimeSourceKind.SkyrimScriptExtender
                    && !entry.RuntimeSource.DisplayLabel.Contains(
                        "Skyrim Script Extender (SKSE)", StringComparison.Ordinal))
                    throw new InvalidDataException(
                        $"SKSE entry '{entry.Identity}' lacks the required explicit label.");
            }
        }
    }
}

internal sealed class PapyrusKnowledgeRuntime : IPapyrusKnowledgeRuntime
{
    private readonly IndexedEntry[] _index;
    private readonly IReadOnlyDictionary<string, PapyrusKnowledgeRuntimeEntry> _byIdentity;
    private readonly IReadOnlyDictionary<string,
        IReadOnlyList<PapyrusKnowledgeRuntimeEntry>> _byExactName;

    public PapyrusKnowledgeRuntime(IEnumerable<PapyrusKnowledgeRuntimeEntry> entries)
    {
        var values = entries.OrderBy(value => value.Owner, StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value.CanonicalName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value.Declaration.Signature, StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value.Identity, StringComparer.Ordinal).ToArray();
        Entries = Array.AsReadOnly(values);
        _index = values.Select(value => new IndexedEntry(value)).ToArray();
        _byIdentity = new System.Collections.ObjectModel.ReadOnlyDictionary<string,
            PapyrusKnowledgeRuntimeEntry>(values.ToDictionary(value => value.Identity,
                StringComparer.OrdinalIgnoreCase));
        _byExactName = new System.Collections.ObjectModel.ReadOnlyDictionary<string,
            IReadOnlyList<PapyrusKnowledgeRuntimeEntry>>(values
                .GroupBy(value => $"{value.SymbolKind}:{value.CanonicalName}",
                    StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<PapyrusKnowledgeRuntimeEntry>)
                        Array.AsReadOnly(group.ToArray()),
                    StringComparer.OrdinalIgnoreCase));
    }

    public IReadOnlyList<PapyrusKnowledgeRuntimeEntry> Entries { get; }

    public bool TryGetByIdentity(string identity,
        out PapyrusKnowledgeRuntimeEntry? entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);
        return _byIdentity.TryGetValue(identity, out entry);
    }

    public IReadOnlyList<PapyrusKnowledgeRuntimeEntry> FindExact(
        PapyrusKnowledgeSymbolKind kind,
        string canonicalName) => _byExactName.TryGetValue(
            $"{kind}:{canonicalName}", out var values) ? values : [];

    public Task<PapyrusKnowledgeSearchResult> SearchAsync(
        PapyrusKnowledgeSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Task.Run(() => Search(query, cancellationToken), cancellationToken);
    }

    private PapyrusKnowledgeSearchResult Search(
        PapyrusKnowledgeSearchQuery query,
        CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        var normalized = Normalize(query.Text);
        var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = new List<(IndexedEntry Entry, int Score)>();
        foreach (var candidate in _index)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = candidate.Entry;
            if (query.Kind is { } kind && entry.SymbolKind != kind) continue;
            if (query.Implementation == PapyrusKnowledgeImplementationFilter.Native
                && !entry.Declaration.IsNative) continue;
            if (query.Implementation == PapyrusKnowledgeImplementationFilter.PscDefined
                && entry.Declaration.IsNative) continue;
            if (query.RuntimeSource is { } runtime && entry.RuntimeSource.Kind != runtime) continue;
            if (query.Origin is { } origin && entry.Origin != origin) continue;
            if (query.DeclarationEvidence is { } evidence
                && entry.Declaration.Evidence != evidence) continue;
            if (query.DocumentedOnly && !entry.HasDocumentation) continue;
            if (query.DefinitionCompleteness is { } completeness
                && entry.DefinitionCompleteness != completeness) continue;
            if (tokens.Length > 0 && tokens.Any(token => !candidate.SearchText.Contains(
                    token, StringComparison.Ordinal))) continue;
            matches.Add((candidate, Score(candidate, normalized, tokens)));
        }
        var ordered = matches.OrderByDescending(value => value.Score)
            .ThenBy(value => value.Entry.Entry.Owner, StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value.Entry.Entry.CanonicalName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value.Entry.Entry.Declaration.Signature, StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value.Entry.Entry.Identity, StringComparer.Ordinal)
            .Select(value => value.Entry.Entry).ToArray();
        timer.Stop();
        return new(query, ordered, ordered.Length, timer.Elapsed);
    }

    private static int Score(IndexedEntry candidate, string query, string[] tokens)
    {
        if (query.Length == 0) return 0;
        if (candidate.Qualified == query) return 1000;
        if (candidate.Name == query) return 900;
        if (candidate.Name.StartsWith(query, StringComparison.Ordinal)) return 700;
        if (tokens.All(token => candidate.Name.Contains(token, StringComparison.Ordinal)
                || candidate.Owner.Contains(token, StringComparison.Ordinal))) return 500;
        if (candidate.Signature.Contains(query, StringComparison.Ordinal)) return 400;
        if (candidate.Documentation.Contains(query, StringComparison.Ordinal)) return 200;
        return 100;
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var builder = new StringBuilder(value.Length);
        var spaced = false;
        foreach (var character in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character) || character is '_' or '.')
            {
                builder.Append(character);
                spaced = false;
            }
            else if (!spaced)
            {
                builder.Append(' ');
                spaced = true;
            }
        }
        return builder.ToString().Trim();
    }

    private sealed class IndexedEntry
    {
        public IndexedEntry(PapyrusKnowledgeRuntimeEntry entry)
        {
            Entry = entry;
            Name = Normalize(entry.CanonicalName);
            Owner = Normalize(entry.Owner);
            Qualified = Normalize(entry.QualifiedName);
            Signature = Normalize(entry.Declaration.Signature);
            Documentation = Normalize(string.Join(' ', entry.Documentation.SelectMany(
                value => value.Values).Concat(entry.ParameterSemantics.SelectMany(value =>
                    value.Meaning.Values)).Concat(entry.Relationships.Select(value =>
                    value.TargetIdentity))));
            SearchText = string.Join(' ', Name, Owner, Qualified, Signature,
                Normalize(entry.RuntimeSource.DisplayLabel),
                Normalize(entry.RuntimeSource.ExtenderName), Documentation);
        }

        public PapyrusKnowledgeRuntimeEntry Entry { get; }
        public string Name { get; }
        public string Owner { get; }
        public string Qualified { get; }
        public string Signature { get; }
        public string Documentation { get; }
        public string SearchText { get; }
    }
}
