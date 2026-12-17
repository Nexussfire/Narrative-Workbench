using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace NarrativeWorkbench.Bethesda.Papyrus;

public enum PapyrusKnowledgeEvidenceState
{
    Exact,
    Documented,
    Derived,
    Curated,
    Observed,
    Unknown,
    Conflict,
}

public enum PapyrusKnowledgeSourceClass
{
    BethesdaPsc,
    CreationKitWiki,
    CreationKitCompilerReference,
    PapyrusIndex,
    OpenPapyrus,
    PapyrusLang,
    CommunityDocumentation,
    DerivedSemanticClassification,
    ManualCuration,
    StructuralCatalog,
    SkyrimPluginObservation,
}

public enum PapyrusKnowledgeSymbolKind
{
    Function,
    Event,
    Property,
}

public enum PapyrusKnowledgeDefinitionCompleteness
{
    Full,
    Partial,
    StructuralOnly,
    Conflict,
    ExcludedFragment,
}

public static class PapyrusGeneratedFragmentClassifier
{
    private static readonly string[] OwnerPrefixes =
        ["QF_", "TIF_", "SF_", "PF_", "PRKF_"];

    public static bool IsGeneratedOwner(string? owner) =>
        !string.IsNullOrWhiteSpace(owner)
        && OwnerPrefixes.Any(prefix => owner.StartsWith(
            prefix, StringComparison.OrdinalIgnoreCase));
}

public enum PapyrusKnowledgeOrigin
{
    BaseApi,
    BethesdaShippedScript,
    ExternalLibrary,
    ProjectScript,
}

public enum PapyrusRuntimeSourceKind
{
    VanillaSkyrim,
    SkyrimScriptExtender,
    OtherScriptExtender,
    BethesdaShippedScript,
    UnknownOrUnverified,
}

public sealed record PapyrusRuntimeSource
{
    [JsonConstructor]
    public PapyrusRuntimeSource(
        PapyrusRuntimeSourceKind kind,
        string displayLabel,
        string? extenderName = null,
        string? versionRequirement = null,
        IReadOnlyList<string>? evidence = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);
        Kind = kind;
        DisplayLabel = displayLabel.Trim();
        ExtenderName = string.IsNullOrWhiteSpace(extenderName) ? null : extenderName.Trim();
        VersionRequirement = string.IsNullOrWhiteSpace(versionRequirement)
            ? null : versionRequirement.Trim();
        Evidence = Array.AsReadOnly((evidence ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    public PapyrusRuntimeSourceKind Kind { get; }
    public string DisplayLabel { get; }
    public string? ExtenderName { get; }
    public string? VersionRequirement { get; }
    public IReadOnlyList<string> Evidence { get; }

    public static PapyrusRuntimeSource Unknown { get; } = new(
        PapyrusRuntimeSourceKind.UnknownOrUnverified,
        "Unknown or unverified runtime source");
}

public static class PapyrusKnowledgeLibraryFormat
{
    public const int CurrentVersion = 3;
    public const int MinimumReadableVersion = 1;
}

public sealed record PapyrusKnowledgeLibraryHeader(
    string LibraryId,
    int SelectionPolicyVersion,
    string SourceCatalogSha256,
    int FunctionCount,
    int EventCount,
    int PropertyCount = 0,
    int LocalSymbolCount = 0,
    int ExternalDocumentedSymbolCount = 0,
    int DocumentationPolicyVersion = 0,
    int DocumentedSymbolCount = 0,
    string? BaseLibrarySha256 = null,
    string? DocumentationLicense = null,
    string? DocumentationLicenseUrl = null);

public enum PapyrusKnowledgeRelationshipKind
{
    AliasOf,
    ReadCounterpart,
    WriteCounterpart,
    InverseOperation,
    RelatedStateQuery,
    RegistersEvent,
    ProducesEvent,
    CancelsEvent,
    MayTrigger,
    MayExecuteFragment,
    ReturnsType,
    OperatesOn,
    ConvenienceWrapperFor,
    SeeAlso,
}

public sealed record PapyrusKnowledgeProvenance(
    string Id,
    PapyrusKnowledgeSourceClass SourceClass,
    string Locator,
    string? Note = null,
    string? PageTitle = null,
    string? SourceUrl = null,
    long? SourceRevisionId = null,
    DateTimeOffset? RetrievedAtUtc = null,
    string? ContentSha256 = null,
    string? License = null,
    string? LicenseUrl = null);

public sealed class PapyrusKnowledgeFact
{
    public PapyrusKnowledgeFact(
        string field,
        IReadOnlyList<string>? values,
        PapyrusKnowledgeEvidenceState evidence,
        IReadOnlyList<string>? provenanceIds = null,
        double confidence = 1.0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        Field = field.Trim();
        Values = ReadOnly((values ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim()));
        Evidence = evidence;
        ProvenanceIds = ReadOnly((provenanceIds ?? [])
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal));
        Confidence = Math.Clamp(confidence, 0, 1);
    }

    public string Field { get; }
    public IReadOnlyList<string> Values { get; }
    public PapyrusKnowledgeEvidenceState Evidence { get; }
    public IReadOnlyList<string> ProvenanceIds { get; }
    public double Confidence { get; }

    private static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> values) =>
        Array.AsReadOnly(values.ToArray());
}

public sealed record PapyrusKnowledgeParameterDeclaration(
    string Name,
    string Type,
    string? DefaultValue);

public sealed class PapyrusKnowledgeDeclaration
{
    public PapyrusKnowledgeDeclaration(
        string signature,
        string? returnType,
        IReadOnlyList<PapyrusKnowledgeParameterDeclaration> parameters,
        bool isNative,
        bool isGlobal,
        string? baseScript,
        string provenanceId,
        PapyrusKnowledgeEvidenceState evidence = PapyrusKnowledgeEvidenceState.Exact)
    {
        Signature = signature;
        ReturnType = returnType;
        Parameters = Array.AsReadOnly(parameters.ToArray());
        IsNative = isNative;
        IsGlobal = isGlobal;
        BaseScript = baseScript;
        ProvenanceId = provenanceId;
        Evidence = evidence;
    }

    public string Signature { get; }
    public string? ReturnType { get; }
    public IReadOnlyList<PapyrusKnowledgeParameterDeclaration> Parameters { get; }
    public bool IsNative { get; }
    public bool IsGlobal { get; }
    public string? BaseScript { get; }
    public string ProvenanceId { get; }
    public PapyrusKnowledgeEvidenceState Evidence { get; }
}

public sealed class PapyrusKnowledgeParameterSemantics
{
    public PapyrusKnowledgeParameterSemantics(
        string parameterName,
        PapyrusKnowledgeFact meaning,
        PapyrusKnowledgeFact valueDomain,
        PapyrusKnowledgeFact constraints,
        PapyrusKnowledgeFact units,
        PapyrusKnowledgeFact polymorphism,
        PapyrusKnowledgeFact caveats)
    {
        ParameterName = parameterName;
        Meaning = meaning;
        ValueDomain = valueDomain;
        Constraints = constraints;
        Units = units;
        Polymorphism = polymorphism;
        Caveats = caveats;
    }

    public string ParameterName { get; }
    public PapyrusKnowledgeFact Meaning { get; }
    public PapyrusKnowledgeFact ValueDomain { get; }
    public PapyrusKnowledgeFact Constraints { get; }
    public PapyrusKnowledgeFact Units { get; }
    public PapyrusKnowledgeFact Polymorphism { get; }
    public PapyrusKnowledgeFact Caveats { get; }
}

public sealed class PapyrusKnowledgeRelationship
{
    public PapyrusKnowledgeRelationship(
        PapyrusKnowledgeRelationshipKind kind,
        string targetIdentity,
        PapyrusKnowledgeEvidenceState evidence,
        IReadOnlyList<string> provenanceIds,
        string? note = null)
    {
        Kind = kind;
        TargetIdentity = targetIdentity;
        Evidence = evidence;
        ProvenanceIds = Array.AsReadOnly(provenanceIds
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray());
        Note = note;
    }

    public PapyrusKnowledgeRelationshipKind Kind { get; }
    public string TargetIdentity { get; }
    public PapyrusKnowledgeEvidenceState Evidence { get; }
    public IReadOnlyList<string> ProvenanceIds { get; }
    public string? Note { get; }
}

public sealed record PapyrusKnowledgeUnresolvedField(
    string Field,
    string Reason);

public sealed class PapyrusKnowledgeEntry
{
    public PapyrusKnowledgeEntry(
        string identity,
        string gameProfile,
        PapyrusKnowledgeSymbolKind symbolKind,
        string canonicalName,
        string owner,
        IReadOnlyList<string> sourceSpellings,
        PapyrusKnowledgeOrigin origin,
        PapyrusKnowledgeDeclaration declaration,
        IReadOnlyList<PapyrusKnowledgeFact> execution,
        IReadOnlyList<PapyrusKnowledgeFact> semantics,
        IReadOnlyList<PapyrusKnowledgeParameterSemantics> parameterSemantics,
        IReadOnlyList<PapyrusKnowledgeFact> returnSemantics,
        IReadOnlyList<PapyrusKnowledgeRelationship> relationships,
        IReadOnlyList<PapyrusKnowledgeFact> documentation,
        IReadOnlyList<PapyrusKnowledgeProvenance> provenance,
        IReadOnlyList<PapyrusKnowledgeUnresolvedField> unresolvedFields,
        PapyrusRuntimeSource? runtimeSource = null)
    {
        Identity = identity;
        GameProfile = gameProfile;
        SymbolKind = symbolKind;
        CanonicalName = canonicalName;
        Owner = owner;
        SourceSpellings = Array.AsReadOnly(sourceSpellings
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        Origin = origin;
        Declaration = declaration;
        Execution = SortFacts(execution);
        Semantics = SortFacts(semantics);
        ParameterSemantics = Array.AsReadOnly(parameterSemantics
            .OrderBy(value => value.ParameterName, StringComparer.OrdinalIgnoreCase)
            .ToArray());
        ReturnSemantics = SortFacts(returnSemantics);
        Relationships = Array.AsReadOnly(relationships
            .OrderBy(value => value.Kind)
            .ThenBy(value => value.TargetIdentity, StringComparer.Ordinal)
            .ToArray());
        Documentation = SortFacts(documentation);
        Provenance = Array.AsReadOnly(provenance
            .GroupBy(value => value.Id, StringComparer.Ordinal)
            .Select(group => group.Single())
            .OrderBy(value => value.Id, StringComparer.Ordinal)
            .ToArray());
        UnresolvedFields = Array.AsReadOnly(unresolvedFields
            .OrderBy(value => value.Field, StringComparer.Ordinal)
            .ToArray());
        RuntimeSource = runtimeSource ?? PapyrusRuntimeSource.Unknown;
    }

    public string Identity { get; }
    public string GameProfile { get; }
    public PapyrusKnowledgeSymbolKind SymbolKind { get; }
    public string CanonicalName { get; }
    public string Owner { get; }
    public IReadOnlyList<string> SourceSpellings { get; }
    public PapyrusKnowledgeOrigin Origin { get; }
    public PapyrusKnowledgeDeclaration Declaration { get; }
    public IReadOnlyList<PapyrusKnowledgeFact> Execution { get; }
    public IReadOnlyList<PapyrusKnowledgeFact> Semantics { get; }
    public IReadOnlyList<PapyrusKnowledgeParameterSemantics> ParameterSemantics { get; }
    public IReadOnlyList<PapyrusKnowledgeFact> ReturnSemantics { get; }
    public IReadOnlyList<PapyrusKnowledgeRelationship> Relationships { get; }
    public IReadOnlyList<PapyrusKnowledgeFact> Documentation { get; }
    public IReadOnlyList<PapyrusKnowledgeProvenance> Provenance { get; }
    public IReadOnlyList<PapyrusKnowledgeUnresolvedField> UnresolvedFields { get; }
    public PapyrusRuntimeSource RuntimeSource { get; }

    public IEnumerable<PapyrusKnowledgeFact> AllFacts() =>
        Execution.Concat(Semantics)
            .Concat(ReturnSemantics)
            .Concat(Documentation)
            .Concat(ParameterSemantics.SelectMany(value => new[]
            {
                value.Meaning,
                value.ValueDomain,
                value.Constraints,
                value.Units,
                value.Polymorphism,
                value.Caveats,
            }));

    private static IReadOnlyList<PapyrusKnowledgeFact> SortFacts(
        IEnumerable<PapyrusKnowledgeFact> values) => Array.AsReadOnly(values
        .OrderBy(value => value.Field, StringComparer.Ordinal).ToArray());
}

public sealed class PapyrusKnowledgeLibrary
{
    [JsonConstructor]
    public PapyrusKnowledgeLibrary(
        int formatVersion,
        string gameProfile,
        IReadOnlyList<PapyrusKnowledgeEntry> entries,
        PapyrusKnowledgeLibraryHeader? header = null)
    {
        FormatVersion = formatVersion;
        GameProfile = gameProfile;
        Header = header;
        Entries = Array.AsReadOnly(entries
            .OrderBy(value => value.Identity, StringComparer.Ordinal)
            .ToArray());
        Validate();
    }

    public int FormatVersion { get; }
    public string GameProfile { get; }
    public PapyrusKnowledgeLibraryHeader? Header { get; }
    public IReadOnlyList<PapyrusKnowledgeEntry> Entries { get; }

    private void Validate()
    {
        if (FormatVersion is < PapyrusKnowledgeLibraryFormat.MinimumReadableVersion
            or > PapyrusKnowledgeLibraryFormat.CurrentVersion)
        {
            throw new InvalidDataException(
                $"Unsupported Papyrus Knowledge Library version {FormatVersion}.");
        }
        if (Entries.Select(value => value.Identity)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != Entries.Count)
            throw new InvalidDataException("The Papyrus Knowledge Library contains duplicate symbol identities.");
        if (FormatVersion < 2) return;
        if (Header is null)
            throw new InvalidDataException("Papyrus Knowledge Library v2 requires a header.");
        if (string.IsNullOrWhiteSpace(Header.LibraryId)
            || Header.SelectionPolicyVersion <= 0
            || string.IsNullOrWhiteSpace(Header.SourceCatalogSha256))
            throw new InvalidDataException("Papyrus Knowledge Library v2 header metadata is incomplete.");
        var functions = Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function);
        var events = Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Event);
        var properties = Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Property);
        if (Header.FunctionCount != functions || Header.EventCount != events
            || Header.PropertyCount != properties)
            throw new InvalidDataException("Papyrus Knowledge Library header counts do not match its entries.");
        if (FormatVersion >= 3)
        {
            if (Header.LocalSymbolCount < 0 || Header.ExternalDocumentedSymbolCount < 0
                || Header.LocalSymbolCount + Header.ExternalDocumentedSymbolCount != Entries.Count)
                throw new InvalidDataException("Papyrus Knowledge Library v3 ownership counts do not match its entries.");
            foreach (var entry in Entries.Where(value => value.RuntimeSource.Kind
                         is PapyrusRuntimeSourceKind.SkyrimScriptExtender
                         or PapyrusRuntimeSourceKind.OtherScriptExtender))
            {
                if (string.IsNullOrWhiteSpace(entry.RuntimeSource.ExtenderName)
                    || entry.RuntimeSource.Evidence is not { Count: > 0 })
                    throw new InvalidDataException(
                        $"Script Extender entry '{entry.Identity}' lacks explicit extender evidence.");
                if (entry.RuntimeSource.Kind == PapyrusRuntimeSourceKind.SkyrimScriptExtender
                    && !entry.RuntimeSource.DisplayLabel.Contains(
                        "Skyrim Script Extender (SKSE)", StringComparison.Ordinal))
                    throw new InvalidDataException(
                        $"SKSE entry '{entry.Identity}' is not explicitly labeled as Skyrim Script Extender (SKSE).");
            }
        }
    }
}

public static class PapyrusKnowledgeLibraryValidator
{
    public static void ValidateCatalogFingerprint(
        PapyrusKnowledgeLibrary library,
        string sourceCatalogSha256)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceCatalogSha256);
        if (library.Header is { } header
            && !header.SourceCatalogSha256.Equals(sourceCatalogSha256,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "The Knowledge Library catalog fingerprint does not match the supplied catalog fingerprint.");
        }
    }
}
