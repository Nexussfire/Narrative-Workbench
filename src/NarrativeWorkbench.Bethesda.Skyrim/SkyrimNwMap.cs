using System.Collections.ObjectModel;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public static class SkyrimNwMapFormat
{
    public const int CurrentVersion = 2;
    public const int ScannerSemanticsVersion = 3;
    public const int MinimumReadableVersion = 1;
}

public static class SkyrimNwMapIdentity
{
    public static string CreateObservationId(
        string sourcePluginSha256,
        int scannerSemanticsVersion,
        string ownerIdentity,
        string structuralPath,
        int sourceOrdinal,
        string normalizedSymbolIdentity) => Create("obs",
            sourcePluginSha256,
            scannerSemanticsVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ownerIdentity,
            structuralPath,
            sourceOrdinal.ToString(System.Globalization.CultureInfo.InvariantCulture),
            normalizedSymbolIdentity);

    public static string CreateSourceObservationId(
        string sourcePluginSha256,
        int scannerSemanticsVersion,
        string sourceFileSha256,
        string scriptIdentity,
        int sourceOrdinal,
        int sourceOffset,
        string normalizedSymbolIdentity) => Create("src",
            sourcePluginSha256,
            scannerSemanticsVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            sourceFileSha256,
            scriptIdentity,
            sourceOrdinal.ToString(System.Globalization.CultureInfo.InvariantCulture),
            sourceOffset.ToString(System.Globalization.CultureInfo.InvariantCulture),
            normalizedSymbolIdentity);

    internal static string Create(string prefix, params string[] parts)
    {
        var canonical = string.Join('\u001f', parts);
        return prefix + ":" + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}

public enum SkyrimPapyrusObservationKind
{
    ScriptAttachment,
    PropertyBinding,
    PropertyElement,
    ObjectReferenceBinding,
    FragmentAttachment,
}

public enum SkyrimPapyrusRelationshipKind
{
    RecordAttachesScript,
    ScriptBindsProperty,
    PropertyReferencesIdentity,
    RecordOwnsFragment,
    FragmentBelongsToScript,
    AdapterSlotOwnsFragment,
    QuestAliasOwnsScript,
    SourceScriptDeclaresCallable,
    SourceCallableContainsStatement,
    SourceStatementContainsCall,
    SourceControlFlowContainsStatement,
    SourceCallResolvesCatalogSymbol,
    SourceDeclarationResolvesCatalogSymbol,
    StructuralAttachmentMatchesSourceScript,
    StructuralFragmentMatchesSourceCallable,
}

public enum SkyrimPapyrusEvidenceClass
{
    ObservedStructural,
    ObservedSourceCall,
    ObservedSourceControlFlow,
}

public enum SkyrimPapyrusSourceObservationKind
{
    Script,
    Function,
    Event,
    Statement,
    Call,
    ControlFlow,
}

public enum SkyrimPapyrusSourceParseStatus
{
    Complete,
    Partial,
    Failed,
}

public enum SkyrimNwMapResolutionState
{
    Resolved,
    Unresolved,
    Absent,
    NotApplicable,
}

public enum SkyrimNwMapDimensionStatus
{
    Complete,
    Partial,
    Unavailable,
}

public enum SkyrimNwMapDiagnosticSeverity
{
    Information,
    Warning,
    Error,
}

public sealed record SkyrimNwMapHeader(
    int FormatVersion,
    int ScannerSemanticsVersion,
    string GameProfile,
    string SourcePluginFilename,
    long SourceFileSize,
    string SourcePluginSha256,
    int NwrefFormatVersion,
    string NwrefSha256,
    string PapyrusCatalogSha256,
    int ObservationCount,
    int RelationshipCount,
    string? PapyrusSourceCorpusSha256 = null,
    int SourceFileCount = 0,
    int SourceObservationCount = 0);

public sealed record SkyrimPapyrusSymbolReference(
    string SourceSpelling,
    string NormalizedIdentity,
    SkyrimNwMapResolutionState CatalogResolution,
    int CatalogMatchCount = 0);

public sealed record SkyrimPapyrusObservation(
    string Id,
    SkyrimPapyrusObservationKind Kind,
    string OwnerIdentity,
    string OwnerRecordType,
    string StructuralPath,
    int SourceOrdinal,
    SkyrimPapyrusSymbolReference? Symbol,
    string? ValueType,
    string? CanonicalValue,
    string? ReferencedIdentity,
    SkyrimNwMapResolutionState IdentityResolution);

public sealed record SkyrimPapyrusRelationship(
    string Id,
    SkyrimPapyrusRelationshipKind Kind,
    string SourceObservationId,
    string? TargetObservationId,
    string? TargetIdentity);

public sealed record SkyrimPapyrusSourceArgument(
    int Ordinal,
    string? Name,
    string Expression,
    string ExpressionKind,
    string? LiteralValue,
    string? InferredType,
    string? CatalogParameterName,
    string? CatalogParameterType,
    SkyrimNwMapResolutionState CatalogResolution);

public sealed record SkyrimPapyrusControlFlowFrame(
    string ObservationId,
    string Kind,
    string? Branch,
    int SourceOffset,
    int SourceLength,
    string? ConditionExpression);

public sealed class SkyrimPapyrusSourceObservation
{
    [JsonConstructor]
    public SkyrimPapyrusSourceObservation(
        string id,
        SkyrimPapyrusEvidenceClass evidenceClass,
        SkyrimPapyrusSourceObservationKind kind,
        string scriptIdentity,
        string relativePath,
        string sourceFileSha256,
        int sourceOrdinal,
        int line,
        int column,
        int sourceOffset,
        int sourceLength,
        string? parentObservationId = null,
        string? stateName = null,
        string? callableName = null,
        string? statementKind = null,
        string? displayExpression = null,
        SkyrimPapyrusSymbolReference? symbol = null,
        string? receiverExpression = null,
        string? receiverType = null,
        SkyrimNwMapResolutionState receiverResolution = SkyrimNwMapResolutionState.NotApplicable,
        IReadOnlyList<SkyrimPapyrusSourceArgument>? arguments = null,
        IReadOnlyList<SkyrimPapyrusControlFlowFrame>? controlFlow = null,
        SkyrimPapyrusSourceParseStatus? parseStatus = null,
        IReadOnlyList<string>? diagnosticCodes = null)
    {
        Id = id;
        EvidenceClass = evidenceClass;
        Kind = kind;
        ScriptIdentity = scriptIdentity;
        RelativePath = relativePath;
        SourceFileSha256 = sourceFileSha256;
        SourceOrdinal = sourceOrdinal;
        Line = line;
        Column = column;
        SourceOffset = sourceOffset;
        SourceLength = sourceLength;
        ParentObservationId = parentObservationId;
        StateName = stateName;
        CallableName = callableName;
        StatementKind = statementKind;
        DisplayExpression = displayExpression;
        Symbol = symbol;
        ReceiverExpression = receiverExpression;
        ReceiverType = receiverType;
        ReceiverResolution = receiverResolution;
        Arguments = Array.AsReadOnly((arguments ?? []).OrderBy(value => value.Ordinal).ToArray());
        ControlFlow = Array.AsReadOnly((controlFlow ?? []).ToArray());
        ParseStatus = parseStatus;
        DiagnosticCodes = Array.AsReadOnly((diagnosticCodes ?? [])
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    }

    public string Id { get; }
    public SkyrimPapyrusEvidenceClass EvidenceClass { get; }
    public SkyrimPapyrusSourceObservationKind Kind { get; }
    public string ScriptIdentity { get; }
    public string RelativePath { get; }
    public string SourceFileSha256 { get; }
    public int SourceOrdinal { get; }
    public int Line { get; }
    public int Column { get; }
    public int SourceOffset { get; }
    public int SourceLength { get; }
    public string? ParentObservationId { get; }
    public string? StateName { get; }
    public string? CallableName { get; }
    public string? StatementKind { get; }
    public string? DisplayExpression { get; }
    public SkyrimPapyrusSymbolReference? Symbol { get; }
    public string? ReceiverExpression { get; }
    public string? ReceiverType { get; }
    public SkyrimNwMapResolutionState ReceiverResolution { get; }
    public IReadOnlyList<SkyrimPapyrusSourceArgument> Arguments { get; }
    public IReadOnlyList<SkyrimPapyrusControlFlowFrame> ControlFlow { get; }
    public SkyrimPapyrusSourceParseStatus? ParseStatus { get; }
    public IReadOnlyList<string> DiagnosticCodes { get; }
}

public sealed record SkyrimNwMapDiagnostic(
    SkyrimNwMapDiagnosticSeverity Severity,
    string Code,
    string Message,
    string? SourceContext = null);

public sealed record SkyrimNwMapCompletenessDimension(
    string Name,
    long ExaminedCount,
    long MappedCount,
    long UnresolvedCount,
    long UnsupportedCount,
    long MalformedCount,
    SkyrimNwMapDimensionStatus Status,
    IReadOnlyList<string> DiagnosticCodes);

public sealed class SkyrimNwMapCompleteness
{
    public SkyrimNwMapCompleteness(
        IReadOnlyList<SkyrimNwMapCompletenessDimension> dimensions)
    {
        Dimensions = Array.AsReadOnly(dimensions
            .OrderBy(value => value.Name, StringComparer.Ordinal).ToArray());
    }

    public IReadOnlyList<SkyrimNwMapCompletenessDimension> Dimensions { get; }
}

public sealed class SkyrimNwMapDocument
{
    [JsonConstructor]
    public SkyrimNwMapDocument(
        SkyrimNwMapHeader header,
        IReadOnlyList<SkyrimPapyrusObservation> observations,
        IReadOnlyList<SkyrimPapyrusRelationship> relationships,
        SkyrimNwMapCompleteness completeness,
        IReadOnlyList<SkyrimNwMapDiagnostic> diagnostics,
        IReadOnlyList<SkyrimPapyrusSourceObservation>? sourceObservations = null)
    {
        Header = header;
        Observations = Array.AsReadOnly(observations
            .OrderBy(value => value.Id, StringComparer.Ordinal).ToArray());
        Relationships = Array.AsReadOnly(relationships
            .OrderBy(value => value.Id, StringComparer.Ordinal).ToArray());
        SourceObservations = Array.AsReadOnly((sourceObservations ?? [])
            .OrderBy(value => value.Id, StringComparer.Ordinal).ToArray());
        Completeness = completeness;
        Diagnostics = Array.AsReadOnly(diagnostics
            .OrderBy(value => value.Code, StringComparer.Ordinal)
            .ThenBy(value => value.SourceContext, StringComparer.Ordinal).ToArray());
    }

    public SkyrimNwMapHeader Header { get; }
    public IReadOnlyList<SkyrimPapyrusObservation> Observations { get; }
    public IReadOnlyList<SkyrimPapyrusRelationship> Relationships { get; }
    public IReadOnlyList<SkyrimPapyrusSourceObservation> SourceObservations { get; }
    public SkyrimNwMapCompleteness Completeness { get; }
    public IReadOnlyList<SkyrimNwMapDiagnostic> Diagnostics { get; }
}

public static class SkyrimNwMapValidator
{
    public static void Validate(SkyrimNwMapDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Header.FormatVersion is < SkyrimNwMapFormat.MinimumReadableVersion
            or > SkyrimNwMapFormat.CurrentVersion)
            throw new InvalidDataException($"Unsupported NWMAP format version {document.Header.FormatVersion}.");
        if (document.Header.ObservationCount != document.Observations.Count
            || document.Header.RelationshipCount != document.Relationships.Count
            || document.Header.SourceObservationCount != document.SourceObservations.Count)
            throw new InvalidDataException("NWMAP header counts do not match the payload.");
        if (document.Header.FormatVersion >= 2
            && string.IsNullOrWhiteSpace(document.Header.PapyrusSourceCorpusSha256))
            throw new InvalidDataException("NWMAP v2 requires a Papyrus source-corpus fingerprint.");
        var ids = document.Observations.Select(value => value.Id)
            .Concat(document.SourceObservations.Select(value => value.Id))
            .ToHashSet(StringComparer.Ordinal);
        if (ids.Count != document.Observations.Count + document.SourceObservations.Count)
            throw new InvalidDataException("NWMAP contains duplicate observation identifiers.");
        if (document.Relationships.Select(value => value.Id).Distinct(StringComparer.Ordinal).Count()
            != document.Relationships.Count)
            throw new InvalidDataException("NWMAP contains duplicate relationship identifiers.");
        foreach (var relationship in document.Relationships)
        {
            if (!ids.Contains(relationship.SourceObservationId)
                || relationship.TargetObservationId is { } target && !ids.Contains(target))
                throw new InvalidDataException($"NWMAP relationship '{relationship.Id}' has a missing endpoint.");
        }
        foreach (var observation in document.SourceObservations)
        {
            if (observation.ParentObservationId is { } parent && !ids.Contains(parent))
                throw new InvalidDataException($"NWMAP source observation '{observation.Id}' has a missing parent.");
            if (observation.ControlFlow.Any(value => !ids.Contains(value.ObservationId)))
                throw new InvalidDataException($"NWMAP source observation '{observation.Id}' has a missing control-flow endpoint.");
        }
        if (document.Header.FormatVersion >= 2
            && document.Header.SourceFileCount != document.SourceObservations.Count(value =>
                value.Kind == SkyrimPapyrusSourceObservationKind.Script))
            throw new InvalidDataException("NWMAP source-file count does not match its script observations.");
    }

    public static void ValidateFingerprints(SkyrimNwMapDocument document,
        string sourcePluginSha256, string nwrefSha256, string papyrusCatalogSha256,
        string? papyrusSourceCorpusSha256 = null)
    {
        Validate(document);
        Match("source plugin", document.Header.SourcePluginSha256, sourcePluginSha256);
        Match("NWREF", document.Header.NwrefSha256, nwrefSha256);
        Match("Papyrus catalog", document.Header.PapyrusCatalogSha256, papyrusCatalogSha256);
        if (papyrusSourceCorpusSha256 is not null)
            Match("Papyrus source corpus", document.Header.PapyrusSourceCorpusSha256,
                papyrusSourceCorpusSha256);

        static void Match(string input, string? recorded, string supplied)
        {
            if (!string.Equals(recorded, supplied, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The {input} fingerprint does not match the NWMAP header.");
        }
    }
}

public static class SkyrimNwMapJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };
}

public sealed class SkyrimNwMapWriter
{
    public async Task WriteAsync(string path, SkyrimNwMapDocument document,
        CancellationToken cancellationToken = default)
    {
        SkyrimNwMapValidator.Validate(document);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporary = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 65536, true))
            await using (var gzip = new GZipStream(file, CompressionLevel.SmallestSize))
                await JsonSerializer.SerializeAsync(gzip, document,
                    SkyrimNwMapJson.Options, cancellationToken);
            var verified = await new SkyrimNwMapReader().ReadAsync(temporary, cancellationToken);
            SkyrimNwMapValidator.Validate(verified);
            File.Move(temporary, fullPath, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

public sealed class SkyrimNwMapReader
{
    public async Task<SkyrimNwMapDocument> ReadAsync(string path,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var file = new FileStream(Path.GetFullPath(path), FileMode.Open,
                FileAccess.Read, FileShare.Read, 65536, true);
            await using var gzip = new GZipStream(file, CompressionMode.Decompress);
            var document = await JsonSerializer.DeserializeAsync<SkyrimNwMapDocument>(
                gzip, SkyrimNwMapJson.Options, cancellationToken)
                ?? throw new InvalidDataException("The NWMAP payload was empty.");
            SkyrimNwMapValidator.Validate(document);
            return document;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is IOException or JsonException
            or NotSupportedException)
        {
            throw new InvalidDataException($"Failed to read NWMAP '{Path.GetFullPath(path)}': {exception.Message}", exception);
        }
    }
}
