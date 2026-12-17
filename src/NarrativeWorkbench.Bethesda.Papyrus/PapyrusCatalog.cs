using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace NarrativeWorkbench.Bethesda.Papyrus;

public enum PapyrusCatalogState
{
    Loaded,
    Missing,
    Corrupt,
    UnsupportedSchema,
}

public sealed record PapyrusCatalogParameter(
    string Name,
    string Type,
    string? DefaultValue);

public sealed record PapyrusCatalogCallable
{
    public PapyrusCatalogCallable(
        string name,
        string signature,
        string? returnType,
        bool isNative,
        IEnumerable<PapyrusCatalogParameter>? parameters = null,
        bool isGlobal = false,
        string? description = null)
    {
        Name = name;
        Signature = signature;
        ReturnType = returnType;
        IsNative = isNative;
        IsGlobal = isGlobal;
        Description = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();
        Parameters = PapyrusReadOnly.List(parameters ?? []);
    }

    public string Name { get; }
    public string Signature { get; }
    public string? ReturnType { get; }
    public bool IsNative { get; }
    public bool IsGlobal { get; }
    public string? Description { get; }
    public IReadOnlyList<PapyrusCatalogParameter> Parameters { get; }
}

public sealed record PapyrusCatalogProperty(
    string Name,
    string Type,
    bool IsReadOnly,
    bool IsConditional,
    bool IsHidden);

public sealed record PapyrusCatalogOwnedCallable(
    string Owner,
    PapyrusCatalogCallable Declaration);

public sealed class PapyrusCatalogScript
{
    public PapyrusCatalogScript(
        string name,
        string? baseScript,
        bool isNative,
        IEnumerable<PapyrusCatalogCallable> functions,
        IEnumerable<PapyrusCatalogCallable> events,
        IEnumerable<PapyrusCatalogProperty> properties)
    {
        Name = name;
        BaseScript = baseScript;
        IsNative = isNative;
        FunctionDeclarations = PapyrusReadOnly.List(functions);
        EventDeclarations = PapyrusReadOnly.List(events);
        FunctionGroups = Groups(FunctionDeclarations);
        EventGroups = Groups(EventDeclarations);
        Functions = First(FunctionGroups);
        Events = First(EventGroups);
        Properties = PapyrusReadOnly.Dictionary(
            properties.ToDictionary(value => value.Name, StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
    }

    public string Name { get; }
    public string? BaseScript { get; }
    public bool IsNative { get; }
    public IReadOnlyDictionary<string, PapyrusCatalogCallable> Functions { get; }
    public IReadOnlyDictionary<string, PapyrusCatalogCallable> Events { get; }
    public IReadOnlyList<PapyrusCatalogCallable> FunctionDeclarations { get; }
    public IReadOnlyList<PapyrusCatalogCallable> EventDeclarations { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<PapyrusCatalogCallable>> FunctionGroups { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<PapyrusCatalogCallable>> EventGroups { get; }
    public IReadOnlyDictionary<string, PapyrusCatalogProperty> Properties { get; }

    public IReadOnlyList<PapyrusCatalogCallable> FindFunctions(string name) =>
        FunctionGroups.TryGetValue(name, out var values) ? values : [];

    public IReadOnlyList<PapyrusCatalogCallable> FindEvents(string name) =>
        EventGroups.TryGetValue(name, out var values) ? values : [];

    private static IReadOnlyDictionary<string, IReadOnlyList<PapyrusCatalogCallable>> Groups(
        IEnumerable<PapyrusCatalogCallable> values) =>
        PapyrusReadOnly.Dictionary(
            values.GroupBy(value => value.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<PapyrusCatalogCallable>)Array.AsReadOnly(
                        group.OrderBy(value => value.Signature, StringComparer.Ordinal).ToArray()),
                    StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<string, PapyrusCatalogCallable> First(
        IReadOnlyDictionary<string, IReadOnlyList<PapyrusCatalogCallable>> groups) =>
        PapyrusReadOnly.Dictionary(groups.ToDictionary(
            value => value.Key,
            value => value.Value[0],
            StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
}

public sealed class PapyrusCatalog
{
    private readonly IReadOnlyDictionary<string,
        IReadOnlyList<PapyrusCatalogOwnedCallable>> _functionsByName;

    public PapyrusCatalog(IEnumerable<PapyrusCatalogScript> scripts)
    {
        var values = scripts.ToArray();
        Scripts = PapyrusReadOnly.Dictionary(
            values.ToDictionary(value => value.Name, StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
        _functionsByName = PapyrusReadOnly.Dictionary(values
            .SelectMany(script => script.FunctionDeclarations.Select(callable =>
                new PapyrusCatalogOwnedCallable(script.Name, callable)))
            .GroupBy(value => value.Declaration.Name,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<PapyrusCatalogOwnedCallable>)
                    Array.AsReadOnly(group
                        .OrderBy(value => value.Owner,
                            StringComparer.OrdinalIgnoreCase)
                        .ThenBy(value => value.Declaration.Signature,
                            StringComparer.Ordinal)
                        .ToArray()),
                StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyDictionary<string, PapyrusCatalogScript> Scripts { get; }

    public bool TryGetScript(string name, out PapyrusCatalogScript? script) =>
        Scripts.TryGetValue(name, out script);

    public IReadOnlyList<PapyrusCatalogOwnedCallable> FindFunctions(
        string name) => _functionsByName.TryGetValue(name, out var values)
            ? values : [];
}

public sealed record PapyrusCatalogLoadResult(
    PapyrusCatalogState State,
    string CatalogPath,
    PapyrusCatalog? Catalog,
    long FileSize,
    DateTimeOffset? LastModifiedUtc,
    TimeSpan LoadDuration,
    string? Diagnostic)
{
    public bool IsAvailable => State == PapyrusCatalogState.Loaded
        && Catalog is not null;
}

public sealed class PapyrusCatalogPathResolver
{
    public const string EnvironmentVariable =
        "NARRATIVEWORKBENCH_PAPYRUS_CATALOG";

    public string Resolve(string? configuredPath = null)
    {
        var candidate = string.IsNullOrWhiteSpace(configuredPath)
            ? Environment.GetEnvironmentVariable(EnvironmentVariable)
            : configuredPath;
        return Path.GetFullPath(string.IsNullOrWhiteSpace(candidate)
            ? Path.Combine(
                AppContext.BaseDirectory,
                "PapyrusCatalogs",
                "skyrim_functions.json")
            : candidate);
    }
}

public sealed class PapyrusCatalogLoader
{
    private static readonly ConcurrentDictionary<
        CatalogCacheKey,
        Lazy<Task<PapyrusCatalogLoadResult>>> Cache = new();

    public async Task<PapyrusCatalogLoadResult> LoadAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            return new PapyrusCatalogLoadResult(
                PapyrusCatalogState.Missing,
                fullPath,
                null,
                0,
                null,
                TimeSpan.Zero,
                $"Papyrus catalog '{fullPath}' does not exist.");
        }

        var info = new FileInfo(fullPath);
        var key = new CatalogCacheKey(
            fullPath,
            info.Length,
            info.LastWriteTimeUtc.Ticks);
        var task = Cache.GetOrAdd(
            key,
            value => new Lazy<Task<PapyrusCatalogLoadResult>>(
                () => LoadCoreAsync(value),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        return await task.WaitAsync(cancellationToken);
    }

    private static async Task<PapyrusCatalogLoadResult> LoadCoreAsync(
        CatalogCacheKey key)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            await using var stream = new FileStream(
                key.Path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                131072,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var document = await JsonDocument.ParseAsync(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Failure(PapyrusCatalogState.UnsupportedSchema,
                    "The catalog root must be a script-keyed JSON object.");
            }

            var scripts = new List<PapyrusCatalogScript>();
            foreach (var scriptProperty in document.RootElement.EnumerateObject())
            {
                if (scriptProperty.Value.ValueKind != JsonValueKind.Object)
                {
                    return Failure(PapyrusCatalogState.UnsupportedSchema,
                        $"Catalog script '{scriptProperty.Name}' is not an object.");
                }
                scripts.Add(ParseScript(scriptProperty.Name, scriptProperty.Value));
            }
            if (scripts.Count == 0)
            {
                return Failure(PapyrusCatalogState.UnsupportedSchema,
                    "The catalog contains no script definitions.");
            }

            timer.Stop();
            return new PapyrusCatalogLoadResult(
                PapyrusCatalogState.Loaded,
                key.Path,
                new PapyrusCatalog(scripts),
                key.Size,
                new DateTimeOffset(key.ModifiedTicks, TimeSpan.Zero),
                timer.Elapsed,
                null);
        }
        catch (JsonException exception)
        {
            return Failure(PapyrusCatalogState.Corrupt,
                $"Papyrus catalog JSON is corrupt: {exception.Message}");
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException)
        {
            return Failure(PapyrusCatalogState.Corrupt,
                $"Papyrus catalog could not be read: {exception.Message}");
        }

        PapyrusCatalogLoadResult Failure(
            PapyrusCatalogState state,
            string message)
        {
            timer.Stop();
            return new PapyrusCatalogLoadResult(
                state,
                key.Path,
                null,
                key.Size,
                new DateTimeOffset(key.ModifiedTicks, TimeSpan.Zero),
                timer.Elapsed,
                message);
        }
    }

    private static PapyrusCatalogScript ParseScript(
        string name,
        JsonElement element) => new(
            name,
            Text(element, "extends"),
            Boolean(element, "native"),
            Callables(element, "functions"),
            Callables(element, "events", isEvent: true),
            Properties(element));

    private static IEnumerable<PapyrusCatalogCallable> Callables(
        JsonElement script,
        string propertyName,
        bool isEvent = false)
    {
        if (!script.TryGetProperty(propertyName, out var values)
            || values.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }
        foreach (var property in values.EnumerateObject())
        {
            var value = property.Value;
            yield return new PapyrusCatalogCallable(
                NameFromSignature(property.Name),
                Text(value, "signature") ?? property.Name,
                isEvent ? null : Text(value, "returnType")
                    ?? Text(value, "returns"),
                Boolean(value, "native"),
                Parameters(value),
                Boolean(value, "global"),
                Text(value, "description"));
        }
    }

    private static IEnumerable<PapyrusCatalogParameter> Parameters(
        JsonElement callable)
    {
        if (!callable.TryGetProperty("params", out var values)
            || values.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }
        foreach (var value in values.EnumerateArray())
        {
            yield return new PapyrusCatalogParameter(
                Text(value, "name") ?? "parameter",
                Text(value, "type") ?? "unknown",
                Text(value, "default"));
        }
    }

    private static IEnumerable<PapyrusCatalogProperty> Properties(
        JsonElement script)
    {
        if (!script.TryGetProperty("properties", out var values)
            || values.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }
        foreach (var property in values.EnumerateObject())
        {
            yield return new PapyrusCatalogProperty(
                property.Name,
                Text(property.Value, "type") ?? "unknown",
                Boolean(property.Value, "readonly"),
                Boolean(property.Value, "conditional"),
                Boolean(property.Value, "hidden"));
        }
    }

    private static string NameFromSignature(string value)
    {
        var index = value.IndexOf('(');
        return index < 0 ? value : value[..index];
    }

    private static string? Text(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property)
        && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static bool Boolean(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property)
        && property.ValueKind is JsonValueKind.True;

    private sealed record CatalogCacheKey(
        string Path,
        long Size,
        long ModifiedTicks);
}
