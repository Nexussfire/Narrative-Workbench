using System.Security.Cryptography;
using System.Text;

namespace NarrativeWorkbench.Bethesda.Papyrus;

public sealed record PapyrusFullKnowledgeBuildExpectations(
    int ScriptCount,
    int FunctionCount,
    int EventCount,
    int PropertyCount)
{
    public int TotalCount => FunctionCount + EventCount + PropertyCount;

    public static PapyrusFullKnowledgeBuildExpectations SkyrimSeCurrent { get; } =
        new(14301, 21315, 5212, 43507);
}

public sealed record PapyrusFullKnowledgeBuildResult(
    PapyrusKnowledgeLibrary Library,
    PapyrusKnowledgeCoverageReport Coverage,
    string HumanReport);

public static class PapyrusKnowledgeIdentity
{
    public static string Callable(
        string gameProfile,
        string owner,
        string name,
        IEnumerable<PapyrusCatalogParameter> parameters) =>
        $"{gameProfile.ToLowerInvariant()}:{owner.ToLowerInvariant()}."
        + $"{name.ToLowerInvariant()}("
        + string.Join(',', parameters.Select(value => value.Type.ToLowerInvariant()))
        + ")";

    public static string Property(string gameProfile, string owner, string name) =>
        $"{gameProfile.ToLowerInvariant()}:{owner.ToLowerInvariant()}."
        + $"{name.ToLowerInvariant()}:property";
}

public sealed class PapyrusFullKnowledgeBuilder
{
    public const string LibraryId = "skyrimse-papyrus-knowledge";
    public const int SelectionPolicyVersion = 2;

    private const string CatalogProvenance = "catalog:skyrim-functions";

    public async Task<PapyrusFullKnowledgeBuildResult> BuildAsync(
        string catalogPath,
        PapyrusFullKnowledgeBuildExpectations? expectations = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(catalogPath);
        var path = Path.GetFullPath(catalogPath);
        var catalogBytes = await File.ReadAllBytesAsync(path, cancellationToken);
        var catalogHash = Convert.ToHexString(SHA256.HashData(catalogBytes));
        var loaded = await new PapyrusCatalogLoader().LoadAsync(path, cancellationToken);
        if (!loaded.IsAvailable)
            throw new InvalidDataException(loaded.Diagnostic ?? "Papyrus catalog unavailable.");

        var catalog = loaded.Catalog!;
        var curated = await new PapyrusBaseApiKnowledgeBuilder().BuildAsync(
            path, cancellationToken: cancellationToken);
        var curatedByIdentity = curated.Library.Entries
            .Where(value => value.Provenance.Any(provenance =>
                provenance.SourceClass == PapyrusKnowledgeSourceClass.ManualCuration))
            .ToDictionary(value => value.Identity, StringComparer.OrdinalIgnoreCase);

        var entries = new List<PapyrusKnowledgeEntry>();
        foreach (var script in catalog.Scripts.Values
                     .OrderBy(value => value.Name, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var runtime = script.FunctionDeclarations.Any(value => value.IsNative)
                ? new PapyrusRuntimeSource(PapyrusRuntimeSourceKind.VanillaSkyrim,
                    "Vanilla Skyrim")
                : new PapyrusRuntimeSource(PapyrusRuntimeSourceKind.BethesdaShippedScript,
                    "Bethesda-shipped Skyrim script");
            foreach (var callable in script.FunctionDeclarations)
                entries.Add(ApplyCurated(BuildCallable(script, callable,
                    PapyrusKnowledgeSymbolKind.Function, runtime), curatedByIdentity));
            foreach (var callable in script.EventDeclarations)
                entries.Add(ApplyCurated(BuildCallable(script, callable,
                    PapyrusKnowledgeSymbolKind.Event, runtime), curatedByIdentity));
            foreach (var property in script.Properties.Values)
                entries.Add(BuildProperty(script, property, runtime));
        }

        var expected = expectations ?? PapyrusFullKnowledgeBuildExpectations.SkyrimSeCurrent;
        Validate(entries, catalog.Scripts.Count, expected, curatedByIdentity.Count);
        var functionCount = entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function);
        var eventCount = entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Event);
        var propertyCount = entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Property);
        var library = new PapyrusKnowledgeLibrary(
            PapyrusKnowledgeLibraryFormat.CurrentVersion,
            "SkyrimSE",
            entries,
            new PapyrusKnowledgeLibraryHeader(
                LibraryId, SelectionPolicyVersion, catalogHash,
                functionCount, eventCount, propertyCount,
                LocalSymbolCount: entries.Count));
        var coverage = PapyrusKnowledgeCoverage.Create(library);
        return new PapyrusFullKnowledgeBuildResult(
            library, coverage, Report(library, catalog.Scripts.Count, curatedByIdentity.Count));
    }

    private static PapyrusKnowledgeEntry ApplyCurated(
        PapyrusKnowledgeEntry generated,
        IReadOnlyDictionary<string, PapyrusKnowledgeEntry> curated) =>
        curated.TryGetValue(generated.Identity, out var value)
            ? CopyWithRuntime(value, generated.RuntimeSource)
            : generated;

    private static PapyrusKnowledgeEntry BuildCallable(
        PapyrusCatalogScript script,
        PapyrusCatalogCallable callable,
        PapyrusKnowledgeSymbolKind kind,
        PapyrusRuntimeSource runtime) => new(
        PapyrusKnowledgeIdentity.Callable("SkyrimSE", script.Name, callable.Name,
            callable.Parameters),
        "SkyrimSE", kind, callable.Name, script.Name, [callable.Name],
        runtime.Kind == PapyrusRuntimeSourceKind.VanillaSkyrim
            ? PapyrusKnowledgeOrigin.BaseApi
            : PapyrusKnowledgeOrigin.BethesdaShippedScript,
        new PapyrusKnowledgeDeclaration(
            callable.Signature, callable.ReturnType,
            callable.Parameters.Select(value => new PapyrusKnowledgeParameterDeclaration(
                value.Name, value.Type, value.DefaultValue)).ToArray(),
            callable.IsNative, callable.IsGlobal, script.BaseScript,
            CatalogProvenance),
        ExecutionUnknown(), SemanticUnknown(),
        callable.Parameters.Select(ParameterUnknown).ToArray(),
        [Unknown("returnMeaning")], [], DocumentationUnknown(),
        [CatalogSource()], Unresolved(callable.Parameters), runtime);

    private static PapyrusKnowledgeEntry BuildProperty(
        PapyrusCatalogScript script,
        PapyrusCatalogProperty property,
        PapyrusRuntimeSource runtime) => new(
        PapyrusKnowledgeIdentity.Property("SkyrimSE", script.Name, property.Name),
        "SkyrimSE", PapyrusKnowledgeSymbolKind.Property,
        property.Name, script.Name, [property.Name],
        runtime.Kind == PapyrusRuntimeSourceKind.VanillaSkyrim
            ? PapyrusKnowledgeOrigin.BaseApi
            : PapyrusKnowledgeOrigin.BethesdaShippedScript,
        new PapyrusKnowledgeDeclaration(
            $"{property.Type} Property {property.Name}", property.Type, [],
            false, false, script.BaseScript, CatalogProvenance),
        ExecutionUnknown(), SemanticUnknown(), [],
        [Unknown("returnMeaning")], [], DocumentationUnknown(),
        [CatalogSource()], Unresolved([]), runtime);

    private static PapyrusKnowledgeEntry CopyWithRuntime(
        PapyrusKnowledgeEntry value,
        PapyrusRuntimeSource runtime) => new(
        value.Identity, value.GameProfile, value.SymbolKind, value.CanonicalName,
        value.Owner, value.SourceSpellings, value.Origin, value.Declaration,
        value.Execution, value.Semantics, value.ParameterSemantics,
        value.ReturnSemantics, value.Relationships, value.Documentation,
        value.Provenance, value.UnresolvedFields, runtime);

    private static PapyrusKnowledgeParameterSemantics ParameterUnknown(
        PapyrusCatalogParameter value) => new(value.Name,
        Unknown("parameterMeaning"), Unknown("valueDomain"), Unknown("constraints"),
        Unknown("units"), Unknown("polymorphism"), Unknown("parameterCaveats"));

    private static PapyrusKnowledgeFact[] ExecutionUnknown() =>
    [
        Unknown("controlFlow"), Unknown("latentStatus"),
        Unknown("menuTimeBehavior"), Unknown("scheduling"),
        Unknown("timeDomain"), Unknown("timingPrecision"),
    ];

    private static PapyrusKnowledgeFact[] SemanticUnknown() =>
    [
        Unknown("domains"), Unknown("narrativeRoles"), Unknown("operation"),
        Unknown("persistentStateImpact"), Unknown("queryOrMutation"),
        Unknown("sideEffects"),
    ];

    private static PapyrusKnowledgeFact[] DocumentationUnknown() =>
        [Unknown("description"), Unknown("caveats"), Unknown("examples")];

    private static PapyrusKnowledgeFact Unknown(string field) =>
        new(field, [], PapyrusKnowledgeEvidenceState.Unknown);

    private static PapyrusKnowledgeProvenance CatalogSource() => new(
        CatalogProvenance, PapyrusKnowledgeSourceClass.StructuralCatalog,
        "skyrim_functions.json", "Script-keyed structural declaration catalog.");

    private static PapyrusKnowledgeUnresolvedField[] Unresolved(
        IEnumerable<PapyrusCatalogParameter> parameters) =>
        ExecutionUnknown().Concat(SemanticUnknown())
            .Concat(DocumentationUnknown())
            .Concat([Unknown("returnMeaning")])
            .Concat(parameters.SelectMany(value => new[]
            {
                Unknown("parameterMeaning"), Unknown("valueDomain"),
                Unknown("constraints"), Unknown("units"),
                Unknown("polymorphism"), Unknown("parameterCaveats"),
            }))
            .Select(value => new PapyrusKnowledgeUnresolvedField(value.Field,
                "The structural catalog does not establish this semantic field."))
            .Distinct()
            .ToArray();

    private static void Validate(
        IReadOnlyList<PapyrusKnowledgeEntry> entries,
        int scripts,
        PapyrusFullKnowledgeBuildExpectations expected,
        int curatedCount)
    {
        var functions = entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function);
        var events = entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Event);
        var properties = entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Property);
        if (scripts != expected.ScriptCount || functions != expected.FunctionCount
            || events != expected.EventCount || properties != expected.PropertyCount)
            throw new InvalidDataException(
                $"Catalog surface was {scripts} scripts, {functions} functions, "
                + $"{events} events, and {properties} properties; expected "
                + $"{expected.ScriptCount}, {expected.FunctionCount}, "
                + $"{expected.EventCount}, and {expected.PropertyCount}.");
        if (entries.Select(value => value.Identity).Distinct(
                StringComparer.OrdinalIgnoreCase).Count() != entries.Count)
            throw new InvalidDataException("Expanded Papyrus corpus contains duplicate identities.");
        if (curatedCount != 30)
            throw new InvalidDataException($"Expected 30 curated entries but found {curatedCount}.");
    }

    private static string Report(
        PapyrusKnowledgeLibrary library,
        int scripts,
        int curated)
    {
        var text = new StringBuilder("# Skyrim Papyrus Knowledge Library v3\n\n");
        text.AppendLine($"Scripts: {scripts}");
        text.AppendLine($"Symbols: {library.Entries.Count}");
        text.AppendLine($"Functions: {library.Header!.FunctionCount}");
        text.AppendLine($"Events: {library.Header.EventCount}");
        text.AppendLine($"Properties: {library.Header.PropertyCount}");
        text.AppendLine($"Curated enrichments retained: {curated}");
        text.AppendLine("\nDocumentation is acquired separately and never replaces exact catalog declarations.");
        return text.ToString();
    }
}
