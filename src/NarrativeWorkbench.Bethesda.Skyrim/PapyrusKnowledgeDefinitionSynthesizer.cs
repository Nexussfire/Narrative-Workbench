using System.Collections.ObjectModel;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record PapyrusKnowledgeDefinitionSynthesisReport(
    int PolicyVersion,
    int TotalSymbols,
    IReadOnlyDictionary<string, int> CompletenessCounts,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> CountsByKind,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> CountsByRuntimeSource,
    int DefinitionCount,
    int FragmentCount,
    int ConflictCount,
    string SourcePluginSha256,
    string PapyrusSourceCorpusSha256,
    string NwMapSha256);

public sealed record PapyrusKnowledgeDefinitionSynthesisResult(
    PapyrusKnowledgeLibrary Library,
    PapyrusKnowledgeDefinitionSynthesisReport Report);

public sealed class PapyrusKnowledgeDefinitionSynthesizer
{
    public const int PolicyVersion = 1;

    private static readonly HashSet<string> DefinitionFields = new(
        ["definitionSummary", "definitionCompleteness", "definitionBasis",
         "sourceBehaviorSummary", "observedUsageSummary"],
        StringComparer.Ordinal);

    public PapyrusKnowledgeDefinitionSynthesisResult Synthesize(
        PapyrusKnowledgeLibrary library,
        SkyrimNwMapDocument map,
        string nwMapSha256,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentException.ThrowIfNullOrWhiteSpace(nwMapSha256);
        ValidateInputs(library, map);

        var sourceBySymbol = map.SourceObservations
            .Where(value => value.Symbol is not null)
            .GroupBy(value => value.Symbol!.NormalizedIdentity,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(value => value.Key, value => value.ToArray(),
                StringComparer.OrdinalIgnoreCase);
        var structuralBySymbol = map.Observations
            .Where(value => value.Symbol is not null)
            .GroupBy(value => value.Symbol!.NormalizedIdentity,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(value => value.Key, value => value.ToArray(),
                StringComparer.OrdinalIgnoreCase);
        var sourceById = map.SourceObservations.ToDictionary(
            value => value.Id, StringComparer.Ordinal);
        var targetsBySource = map.Relationships
            .Where(value => value.TargetObservationId is not null)
            .GroupBy(value => value.SourceObservationId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key,
                group => group.Select(value => value.TargetObservationId!)
                    .Distinct(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);
        var fragmentCallableIds = map.Relationships
            .Where(value => value.Kind ==
                SkyrimPapyrusRelationshipKind.StructuralFragmentMatchesSourceCallable
                && value.TargetObservationId is not null)
            .Select(value => value.TargetObservationId!)
            .ToHashSet(StringComparer.Ordinal);

        var provenanceId = $"synthesis:v{PolicyVersion}:"
            + $"{map.Header.SourcePluginSha256}:{map.Header.PapyrusSourceCorpusSha256}"
            + $":{nwMapSha256}";
        var provenance = new PapyrusKnowledgeProvenance(
            provenanceId,
            PapyrusKnowledgeSourceClass.DerivedSemanticClassification,
            $"NWMap scanner semantics {map.Header.ScannerSemanticsVersion}",
            "Deterministic definition synthesis from exact declarations, existing documentation, loose-PSC structure, and observational evidence.",
            ContentSha256: nwMapSha256);

        var synthesized = library.Entries.Select(entry =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = sourceBySymbol.GetValueOrDefault(entry.Identity) ?? [];
            var structural = structuralBySymbol.GetValueOrDefault(entry.Identity) ?? [];
            var declarations = source.Where(value => value.Kind is
                SkyrimPapyrusSourceObservationKind.Function or
                SkyrimPapyrusSourceObservationKind.Event).ToArray();
            var declarationIds = declarations.Select(value => value.Id)
                .ToHashSet(StringComparer.Ordinal);
            var isFragment = PapyrusGeneratedFragmentClassifier.IsGeneratedOwner(entry.Owner)
                || declarations.Any(value => fragmentCallableIds.Contains(value.Id));
            var body = Descendants(declarationIds, targetsBySource, sourceById);
            return SynthesizeEntry(entry, source, structural, body, isFragment,
                provenanceId, provenance);
        }).ToArray();

        var output = new PapyrusKnowledgeLibrary(
            library.FormatVersion, library.GameProfile, synthesized, library.Header);
        var statuses = output.Entries.Select(entry => new
        {
            Entry = entry,
            Status = DefinitionCompleteness(entry),
        }).ToArray();
        var report = new PapyrusKnowledgeDefinitionSynthesisReport(
            PolicyVersion,
            output.Entries.Count,
            Count(statuses, value => value.Status.ToString()),
            NestedCount(statuses, value => value.Entry.SymbolKind.ToString(),
                value => value.Status.ToString()),
            NestedCount(statuses, value => value.Entry.RuntimeSource.Kind.ToString(),
                value => value.Status.ToString()),
            statuses.Count(value => value.Status !=
                PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment),
            statuses.Count(value => value.Status ==
                PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment),
            statuses.Count(value => value.Status ==
                PapyrusKnowledgeDefinitionCompleteness.Conflict),
            map.Header.SourcePluginSha256,
            map.Header.PapyrusSourceCorpusSha256!,
            nwMapSha256);
        return new(output, report);
    }

    private static PapyrusKnowledgeEntry SynthesizeEntry(
        PapyrusKnowledgeEntry entry,
        IReadOnlyList<SkyrimPapyrusSourceObservation> source,
        IReadOnlyList<SkyrimPapyrusObservation> structural,
        IReadOnlyList<SkyrimPapyrusSourceObservation> body,
        bool isFragment,
        string provenanceId,
        PapyrusKnowledgeProvenance provenance)
    {
        var existing = entry.Documentation
            .Where(value => !DefinitionFields.Contains(value.Field)).ToList();
        var completeness = isFragment
            ? PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment
            : CalculateCompleteness(entry, source, structural, body);
        existing.Add(Fact("definitionCompleteness", completeness.ToString(),
            PapyrusKnowledgeEvidenceState.Derived, provenanceId));
        existing.Add(Fact("definitionBasis", Basis(entry, source, structural, body,
            isFragment), PapyrusKnowledgeEvidenceState.Derived, provenanceId));

        if (!isFragment)
        {
            var description = BestDescription(entry);
            existing.Add(description is null
                ? Fact("definitionSummary", StructuralSummary(entry),
                    PapyrusKnowledgeEvidenceState.Derived, provenanceId)
                : DocumentedSummary(entry, description));
            var behavior = SourceBehavior(body);
            if (behavior is not null)
                existing.Add(Fact("sourceBehaviorSummary", behavior,
                    PapyrusKnowledgeEvidenceState.Derived, provenanceId));
            var usage = ObservedUsage(source, structural);
            if (usage is not null)
                existing.Add(Fact("observedUsageSummary", usage,
                    PapyrusKnowledgeEvidenceState.Observed, provenanceId));
        }

        return new PapyrusKnowledgeEntry(
            entry.Identity, entry.GameProfile, entry.SymbolKind,
            entry.CanonicalName, entry.Owner, entry.SourceSpellings,
            entry.Origin, entry.Declaration, entry.Execution, entry.Semantics,
            entry.ParameterSemantics, entry.ReturnSemantics,
            entry.Relationships, existing,
            entry.Provenance.Where(value => !value.Id.StartsWith(
                    "synthesis:v", StringComparison.Ordinal))
                .Append(provenance).ToArray(),
            entry.UnresolvedFields, entry.RuntimeSource);
    }

    private static PapyrusKnowledgeFact DocumentedSummary(
        PapyrusKnowledgeEntry entry, PapyrusKnowledgeFact description)
    {
        var values = description.Values;
        if (entry.RuntimeSource.Kind is PapyrusRuntimeSourceKind.SkyrimScriptExtender
            or PapyrusRuntimeSourceKind.OtherScriptExtender)
        {
            var text = string.Join(" ", description.Values);
            if (!text.Contains(entry.RuntimeSource.DisplayLabel,
                    StringComparison.OrdinalIgnoreCase))
                values = [$"{entry.RuntimeSource.DisplayLabel}. {text}"];
        }
        return new PapyrusKnowledgeFact("definitionSummary", values,
            description.Evidence, description.ProvenanceIds,
            description.Confidence);
    }

    private static PapyrusKnowledgeDefinitionCompleteness CalculateCompleteness(
        PapyrusKnowledgeEntry entry,
        IReadOnlyCollection<SkyrimPapyrusSourceObservation> source,
        IReadOnlyCollection<SkyrimPapyrusObservation> structural,
        IReadOnlyCollection<SkyrimPapyrusSourceObservation> body)
    {
        if (entry.AllFacts().Any(value =>
                value.Evidence == PapyrusKnowledgeEvidenceState.Conflict))
            return PapyrusKnowledgeDefinitionCompleteness.Conflict;
        var description = BestDescription(entry);
        var parametersComplete = entry.ParameterSemantics.All(value =>
            IsSemantic(value.Meaning));
        var returnsValue = !string.IsNullOrWhiteSpace(entry.Declaration.ReturnType)
            && !entry.Declaration.ReturnType.Equals("None",
                StringComparison.OrdinalIgnoreCase)
            && entry.SymbolKind != PapyrusKnowledgeSymbolKind.Event;
        var returnComplete = !returnsValue || entry.ReturnSemantics.Any(value =>
            value.Field == "returnMeaning" && IsSemantic(value));
        if (description is not null && parametersComplete && returnComplete)
            return PapyrusKnowledgeDefinitionCompleteness.Full;
        if (description is not null || body.Count > 0 || source.Count > 0
            || structural.Count > 0 || entry.AllFacts().Any(value =>
                !DefinitionFields.Contains(value.Field) && IsSemantic(value)))
            return PapyrusKnowledgeDefinitionCompleteness.Partial;
        return PapyrusKnowledgeDefinitionCompleteness.StructuralOnly;
    }

    private static PapyrusKnowledgeFact? BestDescription(PapyrusKnowledgeEntry entry) =>
        entry.Documentation.Where(value => value.Field == "description"
                && IsSemantic(value))
            .OrderByDescending(value => EvidenceStrength(value.Evidence))
            .FirstOrDefault();

    private static bool IsSemantic(PapyrusKnowledgeFact value) =>
        value.Values.Count > 0 && value.Evidence is not
            (PapyrusKnowledgeEvidenceState.Unknown or
             PapyrusKnowledgeEvidenceState.Conflict);

    private static string StructuralSummary(PapyrusKnowledgeEntry entry)
    {
        var runtime = entry.RuntimeSource.Kind is
            PapyrusRuntimeSourceKind.SkyrimScriptExtender or
            PapyrusRuntimeSourceKind.OtherScriptExtender
                ? entry.RuntimeSource.DisplayLabel + ". "
                : string.Empty;
        return entry.SymbolKind switch
        {
            PapyrusKnowledgeSymbolKind.Function => runtime
                + $"{entry.Owner}.{entry.CanonicalName} is a "
                + $"{(entry.Declaration.IsNative ? "native" : "PSC-defined")} "
                + $"Papyrus function declared by {entry.Owner}. It accepts "
                + $"{entry.Declaration.Parameters.Count} parameter(s) and "
                + ReturnPhrase(entry.Declaration.ReturnType) + ".",
            PapyrusKnowledgeSymbolKind.Event => runtime
                + $"{entry.Owner}.{entry.CanonicalName} is a Papyrus event handler "
                + $"declaration on {entry.Owner} with "
                + $"{entry.Declaration.Parameters.Count} parameter(s). Its declaration "
                + "does not by itself establish when the engine delivers the event.",
            _ => runtime + $"{entry.Owner}.{entry.CanonicalName} is a "
                + $"{entry.Declaration.ReturnType ?? "Papyrus"} property declared by "
                + $"{entry.Owner}. Its declaration does not establish the property's purpose.",
        };
    }

    private static string ReturnPhrase(string? returnType) =>
        string.IsNullOrWhiteSpace(returnType)
        || returnType.Equals("None", StringComparison.OrdinalIgnoreCase)
            ? "does not declare a return value"
            : $"declares {returnType} as its return type";

    private static string? SourceBehavior(
        IReadOnlyCollection<SkyrimPapyrusSourceObservation> body)
    {
        if (body.Count == 0) return null;
        var calls = body.Where(value =>
                value.Kind == SkyrimPapyrusSourceObservationKind.Call
                && value.Symbol?.CatalogResolution == SkyrimNwMapResolutionState.Resolved)
            .Select(value => value.Symbol!.NormalizedIdentity)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var branches = body.Count(value => value.Kind ==
            SkyrimPapyrusSourceObservationKind.ControlFlow
            && value.StatementKind?.Contains("If", StringComparison.OrdinalIgnoreCase) == true);
        var loops = body.Count(value => value.Kind ==
            SkyrimPapyrusSourceObservationKind.ControlFlow
            && value.StatementKind?.Contains("While", StringComparison.OrdinalIgnoreCase) == true);
        var returns = body.Count(value => value.Kind ==
            SkyrimPapyrusSourceObservationKind.Statement
            && value.StatementKind?.Contains("Return", StringComparison.OrdinalIgnoreCase) == true);
        var parts = new List<string>();
        if (calls.Length > 0)
            parts.Add($"contains {calls.Length} distinct catalog-resolved call(s)"
                + (calls.Length <= 5 ? $": {string.Join(", ", calls)}" : string.Empty));
        if (branches > 0) parts.Add($"contains {branches} lexical conditional construct(s)");
        if (loops > 0) parts.Add($"contains {loops} lexical loop construct(s)");
        if (returns > 0) parts.Add($"contains {returns} return statement(s)");
        return parts.Count == 0
            ? "Loose PSC preserves the callable body, but the current structural evidence does not summarize its runtime behavior."
            : "Loose PSC " + string.Join("; ", parts)
                + ". Lexical structure does not prove runtime execution or outcomes.";
    }

    private static string? ObservedUsage(
        IReadOnlyCollection<SkyrimPapyrusSourceObservation> source,
        IReadOnlyCollection<SkyrimPapyrusObservation> structural)
    {
        var calls = source.Where(value =>
            value.Kind == SkyrimPapyrusSourceObservationKind.Call).ToArray();
        var declarations = source.Count(value => value.Kind is
            SkyrimPapyrusSourceObservationKind.Function or
            SkyrimPapyrusSourceObservationKind.Event);
        if (calls.Length == 0 && declarations == 0 && structural.Count == 0)
            return null;
        var scripts = calls.Select(value => value.ScriptIdentity)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return $"Observed {calls.Length} PSC call site(s) across {scripts} script(s), "
            + $"{declarations} matching source declaration(s), and "
            + $"{structural.Count} structural VMAD occurrence(s). Observation frequency "
            + "does not establish behavior or importance.";
    }

    private static string Basis(PapyrusKnowledgeEntry entry,
        IReadOnlyCollection<SkyrimPapyrusSourceObservation> source,
        IReadOnlyCollection<SkyrimPapyrusObservation> structural,
        IReadOnlyCollection<SkyrimPapyrusSourceObservation> body,
        bool fragment)
    {
        if (fragment) return "Generated fragment classification; definition synthesis intentionally excluded.";
        var values = new List<string> { "Exact declaration" };
        if (BestDescription(entry) is not null) values.Add("Existing semantic documentation");
        if (body.Count > 0) values.Add("Loose PSC lexical structure");
        if (source.Any(value => value.Kind == SkyrimPapyrusSourceObservationKind.Call))
            values.Add("Observed PSC call sites");
        if (structural.Count > 0) values.Add("Observed VMAD structure");
        return string.Join("; ", values);
    }

    private static IReadOnlyList<SkyrimPapyrusSourceObservation> Descendants(
        IReadOnlySet<string> roots,
        IReadOnlyDictionary<string, string[]> targetsBySource,
        IReadOnlyDictionary<string, SkyrimPapyrusSourceObservation> byId)
    {
        var result = new List<SkyrimPapyrusSourceObservation>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>(roots);
        while (queue.TryDequeue(out var id))
        {
            if (!targetsBySource.TryGetValue(id, out var targets)) continue;
            foreach (var target in targets)
            {
                if (!visited.Add(target)) continue;
                if (byId.TryGetValue(target, out var observation))
                    result.Add(observation);
                queue.Enqueue(target);
            }
        }
        return result;
    }

    private static PapyrusKnowledgeFact Fact(string field, string value,
        PapyrusKnowledgeEvidenceState evidence, string provenance) =>
        new(field, [value], evidence, [provenance]);

    private static PapyrusKnowledgeDefinitionCompleteness DefinitionCompleteness(
        PapyrusKnowledgeEntry entry)
    {
        var value = entry.Documentation.Single(fact =>
            fact.Field == "definitionCompleteness").Values.Single();
        return Enum.Parse<PapyrusKnowledgeDefinitionCompleteness>(value);
    }

    private static int EvidenceStrength(PapyrusKnowledgeEvidenceState value) => value switch
    {
        PapyrusKnowledgeEvidenceState.Conflict => 6,
        PapyrusKnowledgeEvidenceState.Exact => 5,
        PapyrusKnowledgeEvidenceState.Curated => 4,
        PapyrusKnowledgeEvidenceState.Documented => 3,
        PapyrusKnowledgeEvidenceState.Observed => 2,
        PapyrusKnowledgeEvidenceState.Derived => 1,
        _ => 0,
    };

    private static IReadOnlyDictionary<string, int> Count<T>(
        IEnumerable<T> values, Func<T, string> key) =>
        new ReadOnlyDictionary<string, int>(values.GroupBy(key,
                StringComparer.Ordinal).OrderBy(value => value.Key, StringComparer.Ordinal)
            .ToDictionary(value => value.Key, value => value.Count(),
                StringComparer.Ordinal));

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>
        NestedCount<T>(IEnumerable<T> values, Func<T, string> outer,
            Func<T, string> inner) =>
        new ReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>(
            values.GroupBy(outer, StringComparer.Ordinal)
                .OrderBy(value => value.Key, StringComparer.Ordinal)
                .ToDictionary(value => value.Key,
                    value => Count(value, inner), StringComparer.Ordinal));

    private static void ValidateInputs(PapyrusKnowledgeLibrary library,
        SkyrimNwMapDocument map)
    {
        SkyrimNwMapValidator.Validate(map);
        if (library.FormatVersion != 3)
            throw new InvalidDataException(
                "Definition synthesis requires Papyrus Knowledge Library v3.");
        if (!library.GameProfile.Equals(map.Header.GameProfile,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(
                "The Knowledge Library and NWMap game profiles do not match.");
        if (library.Header is null || !library.Header.SourceCatalogSha256.Equals(
                map.Header.PapyrusCatalogSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(
                "The Knowledge Library catalog fingerprint does not match NWMap.");
        if (map.Header.FormatVersion < 2
            || map.Header.ScannerSemanticsVersion < 3
            || string.IsNullOrWhiteSpace(map.Header.PapyrusSourceCorpusSha256))
            throw new InvalidDataException(
                "Definition synthesis requires NWMap v2 with scanner semantics 3 or newer and a PSC corpus fingerprint.");
    }
}
