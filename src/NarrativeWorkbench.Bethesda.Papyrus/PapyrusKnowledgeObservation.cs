using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Papyrus;

public enum PapyrusKnowledgeObservationKind
{
    ScriptAttachment,
    PropertyBinding,
    FragmentAttachment,
    SourceCall,
    SourceControlFlow,
    SourceDeclaration,
}

public sealed record PapyrusKnowledgeObservationEvidence(
    string ObservationId,
    string SymbolIdentity,
    PapyrusKnowledgeObservationKind Kind,
    string OwnerIdentity,
    string OwnerRecordType,
    bool IsCatalogResolved,
    bool IsIdentityResolved,
    int ArgumentCount = 0,
    bool IsReceiverTypeResolved = false,
    bool HasControlFlowContext = false,
    bool IsAmbiguous = false);

public enum PapyrusKnowledgeCoverageGapReason
{
    None,
    NoRelevantObservation,
    UnobservableWithoutPsc,
    UnobservableWithoutPex,
    UnobservableFromStaticEvidence,
    UnsupportedByCurrentScanner,
    UnresolvedIdentity,
    UnresolvedCatalogSymbol,
    Conflict,
}

public sealed record PapyrusKnowledgeFieldDelta(
    string Field,
    PapyrusKnowledgeEvidenceState BaseEvidence,
    PapyrusKnowledgeEvidenceState EffectiveEvidence,
    double BaseConfidence,
    double EffectiveConfidence,
    int ObservationCount,
    int DistinctOwnerCount,
    int DistinctRecordTypeCount,
    PapyrusKnowledgeCoverageGapReason GapReason,
    string Reason);

public sealed class PapyrusKnowledgeEntryObservationOverlay
{
    public PapyrusKnowledgeEntryObservationOverlay(
        string knowledgeIdentity,
        IEnumerable<string> observationIds,
        IEnumerable<PapyrusKnowledgeFieldDelta> fields,
        int sourceCallCount = 0,
        int sourceDeclarationCount = 0,
        int ambiguousObservationCount = 0,
        int unresolvedObservationCount = 0)
    {
        KnowledgeIdentity = knowledgeIdentity;
        ObservationIds = Array.AsReadOnly(observationIds
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
        Fields = Array.AsReadOnly(fields
            .OrderBy(value => value.Field, StringComparer.Ordinal).ToArray());
        SourceCallCount = sourceCallCount;
        SourceDeclarationCount = sourceDeclarationCount;
        AmbiguousObservationCount = ambiguousObservationCount;
        UnresolvedObservationCount = unresolvedObservationCount;
    }

    public string KnowledgeIdentity { get; }
    public IReadOnlyList<string> ObservationIds { get; }
    public IReadOnlyList<PapyrusKnowledgeFieldDelta> Fields { get; }
    public int SourceCallCount { get; }
    public int SourceDeclarationCount { get; }
    public int AmbiguousObservationCount { get; }
    public int UnresolvedObservationCount { get; }
}

public sealed class PapyrusKnowledgeObservationOverlay
{
    public PapyrusKnowledgeObservationOverlay(
        int formatVersion,
        IEnumerable<PapyrusKnowledgeEntryObservationOverlay> entries)
    {
        FormatVersion = formatVersion;
        Entries = Array.AsReadOnly(entries
            .OrderBy(value => value.KnowledgeIdentity, StringComparer.Ordinal).ToArray());
    }

    public int FormatVersion { get; }
    public IReadOnlyList<PapyrusKnowledgeEntryObservationOverlay> Entries { get; }
}

public sealed class PapyrusKnowledgeObservationOverlayBuilder
{
    private static readonly HashSet<string> StructuralFields = new(
        ["observedStructuralUse", "ownerTypeResolution", "provenance"],
        StringComparer.Ordinal);

    private static readonly HashSet<string> SourceCallFields = new(
        ["observedSourceCallUse", "examples"], StringComparer.Ordinal);

    private const string SourceDeclarationField = "observedSourceDeclaration";

    public PapyrusKnowledgeObservationOverlay Build(
        PapyrusKnowledgeLibrary library,
        IEnumerable<PapyrusKnowledgeObservationEvidence> observations)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(observations);
        var bySymbol = observations
            .GroupBy(value => value.SymbolIdentity, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(value => value.Key, value => value.ToArray(),
                StringComparer.OrdinalIgnoreCase);
        var baseCoverage = PapyrusKnowledgeCoverage.Create(library).Symbols
            .ToDictionary(value => value.Identity, value => value.Fields,
                StringComparer.OrdinalIgnoreCase);
        return new PapyrusKnowledgeObservationOverlay(1, library.Entries.Select(entry =>
        {
            var evidence = bySymbol.GetValueOrDefault(entry.Identity) ?? [];
            var baseFields = baseCoverage[entry.Identity];
            var facts = entry.AllFacts().GroupBy(value => value.Field, StringComparer.Ordinal)
                .ToDictionary(value => value.Key, value => value.First(), StringComparer.Ordinal);
            var fields = PapyrusKnowledgeCoverage.FieldNames.Select(field =>
            {
                var fact = facts.GetValueOrDefault(field);
                var baseEvidence = baseFields.GetValueOrDefault(field,
                    PapyrusKnowledgeEvidenceState.Unknown);
                var baseConfidence = fact?.Confidence
                    ?? (baseEvidence == PapyrusKnowledgeEvidenceState.Unknown ? 0 : 1);
                var sourceCalls = evidence.Where(value =>
                    value.Kind == PapyrusKnowledgeObservationKind.SourceCall
                    && value.IsCatalogResolved).ToArray();
                var sourceDeclarations = evidence.Where(value =>
                    value.Kind == PapyrusKnowledgeObservationKind.SourceDeclaration
                    && value.IsCatalogResolved).ToArray();
                var structural = evidence.Where(value => value.Kind is
                    PapyrusKnowledgeObservationKind.ScriptAttachment or
                    PapyrusKnowledgeObservationKind.PropertyBinding or
                    PapyrusKnowledgeObservationKind.FragmentAttachment).ToArray();
                if (StructuralFields.Contains(field) && structural.Length > 0)
                {
                    var effective = baseEvidence == PapyrusKnowledgeEvidenceState.Unknown
                        ? PapyrusKnowledgeEvidenceState.Observed
                        : baseEvidence;
                    return new PapyrusKnowledgeFieldDelta(field, baseEvidence,
                        effective, baseConfidence,
                        Math.Max(baseConfidence, 1), structural.Length,
                        structural.Select(value => value.OwnerIdentity).Distinct(StringComparer.Ordinal).Count(),
                        structural.Select(value => value.OwnerRecordType).Distinct(StringComparer.Ordinal).Count(),
                        PapyrusKnowledgeCoverageGapReason.None,
                        "Direct structural use was observed in the fingerprint-matched plugin.");
                }

                if (SourceCallFields.Contains(field) && sourceCalls.Length > 0)
                    return Observed(field, baseEvidence, baseConfidence, sourceCalls,
                        "Loose PSC contains direct calls to this symbol; lexical occurrence does not prove runtime execution.");
                if (field == SourceDeclarationField && sourceDeclarations.Length > 0)
                    return Observed(field, baseEvidence, baseConfidence,
                        sourceDeclarations,
                        "Loose PSC directly declares this callable; declaration does not prove invocation or runtime delivery.");
                if (field == "observedArgumentShapes"
                    && sourceCalls.Any(value => value.ArgumentCount > 0))
                    return Observed(field, baseEvidence, baseConfidence,
                        sourceCalls.Where(value => value.ArgumentCount > 0).ToArray(),
                        "Loose PSC directly exposes ordered argument expressions and catalog parameter matches.");
                if (field == "valueDomains"
                    && sourceCalls.Any(value => value.ArgumentCount > 0))
                    return Observed(field, baseEvidence, baseConfidence,
                        sourceCalls.Where(value => value.ArgumentCount > 0).ToArray(),
                        "Observed argument values provide examples only; they do not define the complete valid domain.");
                if (field == "observedReceiverTypes"
                    && sourceCalls.Any(value => value.IsReceiverTypeResolved))
                    return Observed(field, baseEvidence, baseConfidence,
                        sourceCalls.Where(value => value.IsReceiverTypeResolved).ToArray(),
                        "Receiver types were resolved from source declarations or the catalog.");
                if (field == "observedControlFlowContext"
                    && sourceCalls.Any(value => value.HasControlFlowContext))
                    return Observed(field, baseEvidence, baseConfidence,
                        sourceCalls.Where(value => value.HasControlFlowContext).ToArray(),
                        "Calls were lexically nested in source control-flow constructs; branch execution is not inferred.");

                if (baseEvidence is not (PapyrusKnowledgeEvidenceState.Unknown
                    or PapyrusKnowledgeEvidenceState.Conflict))
                {
                    return new PapyrusKnowledgeFieldDelta(field, baseEvidence,
                        baseEvidence, baseConfidence, baseConfidence, evidence.Length,
                        evidence.Select(value => value.OwnerIdentity).Distinct(StringComparer.Ordinal).Count(),
                        evidence.Select(value => value.OwnerRecordType).Distinct(StringComparer.Ordinal).Count(),
                        PapyrusKnowledgeCoverageGapReason.None,
                        "Existing knowledge evidence is retained; NWMap does not alter this field.");
                }

                var gap = Gap(field, evidence);
                return new PapyrusKnowledgeFieldDelta(field, baseEvidence, baseEvidence,
                    baseConfidence, baseConfidence, evidence.Length,
                    evidence.Select(value => value.OwnerIdentity).Distinct(StringComparer.Ordinal).Count(),
                    evidence.Select(value => value.OwnerRecordType).Distinct(StringComparer.Ordinal).Count(),
                    gap, GapText(gap));
            });
            return new PapyrusKnowledgeEntryObservationOverlay(entry.Identity,
                evidence.Select(value => value.ObservationId), fields,
                evidence.Count(value => value.Kind == PapyrusKnowledgeObservationKind.SourceCall
                    && value.IsCatalogResolved),
                evidence.Count(value => value.Kind == PapyrusKnowledgeObservationKind.SourceDeclaration
                    && value.IsCatalogResolved),
                evidence.Count(value => value.IsAmbiguous),
                evidence.Count(value => !value.IsCatalogResolved));
        }));

        static PapyrusKnowledgeFieldDelta Observed(string field,
            PapyrusKnowledgeEvidenceState baseEvidence, double baseConfidence,
            IReadOnlyCollection<PapyrusKnowledgeObservationEvidence> evidence,
            string reason) => new(field, baseEvidence,
                baseEvidence == PapyrusKnowledgeEvidenceState.Unknown
                    ? PapyrusKnowledgeEvidenceState.Observed : baseEvidence,
                baseConfidence, Math.Max(baseConfidence, 1), evidence.Count,
                evidence.Select(value => value.OwnerIdentity)
                    .Distinct(StringComparer.Ordinal).Count(),
                evidence.Select(value => value.OwnerRecordType)
                    .Distinct(StringComparer.Ordinal).Count(),
                PapyrusKnowledgeCoverageGapReason.None, reason);
    }

    private static PapyrusKnowledgeCoverageGapReason Gap(
        string field, IReadOnlyCollection<PapyrusKnowledgeObservationEvidence> evidence)
    {
        if (evidence.Any(value => !value.IsCatalogResolved))
            return PapyrusKnowledgeCoverageGapReason.UnresolvedCatalogSymbol;
        if (evidence.Any(value => !value.IsIdentityResolved))
            return PapyrusKnowledgeCoverageGapReason.UnresolvedIdentity;
        return field switch
        {
            "examples" or "parameterMeaning" => PapyrusKnowledgeCoverageGapReason.UnobservableWithoutPsc,
            "executionSemantics" or "relationships" => PapyrusKnowledgeCoverageGapReason.UnobservableWithoutPex,
            "sideEffects" or "persistenceStateImpact" or "narrativeRelevance"
                => PapyrusKnowledgeCoverageGapReason.UnobservableFromStaticEvidence,
            _ => PapyrusKnowledgeCoverageGapReason.NoRelevantObservation,
        };
    }

    private static string GapText(PapyrusKnowledgeCoverageGapReason value) => value switch
    {
        PapyrusKnowledgeCoverageGapReason.UnobservableWithoutPsc =>
            "VMAD does not contain loose-source syntax or source-level call evidence.",
        PapyrusKnowledgeCoverageGapReason.UnobservableWithoutPex =>
            "VMAD does not expose compiled function bodies or call instructions.",
        PapyrusKnowledgeCoverageGapReason.UnobservableFromStaticEvidence =>
            "Runtime behavior cannot be proven from static structural evidence.",
        PapyrusKnowledgeCoverageGapReason.UnresolvedCatalogSymbol =>
            "An observed symbol did not resolve through the catalog.",
        PapyrusKnowledgeCoverageGapReason.UnresolvedIdentity =>
            "An observed reference did not resolve through NWREF.",
        _ => "No relevant structural observation can improve this field.",
    };
}
