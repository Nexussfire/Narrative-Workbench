using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.Bethesda.Skyrim;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    try
    {
        if (args.Length > 0 && args[0].Equals("build-library", StringComparison.OrdinalIgnoreCase))
            return await BuildLibraryAsync(args);
        if (args.Length > 0 && args[0].Equals("build-map", StringComparison.OrdinalIgnoreCase))
            return await BuildMapAsync(args);
        if (args.Length > 0 && args[0].Equals("build-overlay", StringComparison.OrdinalIgnoreCase))
            return await BuildOverlayAsync(args);
        if (args.Length > 0 && args[0].Equals("harvest-documentation", StringComparison.OrdinalIgnoreCase))
            return await HarvestDocumentationAsync(args);
        if (args.Length > 0 && args[0].Equals("synthesize-definitions", StringComparison.OrdinalIgnoreCase))
            return await SynthesizeDefinitionsAsync(args);
        Usage();
        return 2;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine(exception.Message);
        return 1;
    }
}

static async Task<int> SynthesizeDefinitionsAsync(string[] args)
{
    if (args.Length != 4) { Usage(); return 2; }
    using var cancellation = new CancellationTokenSource();
    ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        cancellation.Cancel();
    };
    Console.CancelKeyPress += cancelHandler;
    try
    {
    var inputLibrary = Path.GetFullPath(args[1]);
    var inputMap = Path.GetFullPath(args[2]);
    var outputLibrary = Path.GetFullPath(args[3]);
    var writer = new PapyrusKnowledgeJsonWriter();
    var library = writer.ReadLibrary(await File.ReadAllBytesAsync(inputLibrary,
        cancellation.Token));
    var map = await new SkyrimNwMapReader().ReadAsync(inputMap, cancellation.Token);
    await using var mapStream = new FileStream(inputMap, FileMode.Open, FileAccess.Read,
        FileShare.Read, 131072, FileOptions.Asynchronous | FileOptions.SequentialScan);
    var mapHash = Convert.ToHexString(await SHA256.HashDataAsync(mapStream,
        cancellation.Token));
    var result = new PapyrusKnowledgeDefinitionSynthesizer().Synthesize(
        library, map, mapHash, cancellation.Token);

    Directory.CreateDirectory(Path.GetDirectoryName(outputLibrary)!);
    var temporaryLibrary = outputLibrary + "." + Guid.NewGuid().ToString("N") + ".tmp.gz";
    try
    {
        await writer.WriteLibraryAtomicAsync(temporaryLibrary, result.Library,
            cancellation.Token);
        var verified = writer.ReadLibrary(await File.ReadAllBytesAsync(temporaryLibrary,
            cancellation.Token));
        VerifySynthesizedLibrary(verified, result.Report);
        File.Move(temporaryLibrary, outputLibrary, overwrite: true);
    }
    finally
    {
        if (File.Exists(temporaryLibrary)) File.Delete(temporaryLibrary);
    }

    var reportBase = DefinitionReportBase(outputLibrary);
    await WriteAtomicAsync(reportBase + ".json",
        JsonSerializer.SerializeToUtf8Bytes(result.Report, JsonOptions()));
    await WriteAtomicAsync(reportBase + ".md",
        Encoding.UTF8.GetBytes(DefinitionReport(result.Report)));
    Console.WriteLine($"Synthesized {result.Report.DefinitionCount:N0} definition(s); "
        + $"excluded {result.Report.FragmentCount:N0} generated fragment member(s).");
    Console.WriteLine($"Library: {outputLibrary}");
    Console.WriteLine($"Reports: {reportBase}.json; {reportBase}.md");
    return 0;
    }
    finally
    {
        Console.CancelKeyPress -= cancelHandler;
    }
}

static void VerifySynthesizedLibrary(PapyrusKnowledgeLibrary library,
    PapyrusKnowledgeDefinitionSynthesisReport report)
{
    if (library.FormatVersion != 3 || library.Entries.Count != report.TotalSymbols)
        throw new InvalidDataException(
            "The staged synthesized library failed version or symbol-count verification.");
    foreach (var entry in library.Entries)
    {
        var completeness = entry.Documentation.Where(value =>
            value.Field == "definitionCompleteness").ToArray();
        if (completeness.Length != 1 || completeness[0].Values.Count != 1
            || !Enum.TryParse<PapyrusKnowledgeDefinitionCompleteness>(
                completeness[0].Values[0], out var state))
            throw new InvalidDataException(
                $"Synthesized entry '{entry.Identity}' has no unique valid completeness state.");
        var summaries = entry.Documentation.Where(value =>
            value.Field == "definitionSummary").ToArray();
        if (state == PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment)
        {
            if (summaries.Length != 0)
                throw new InvalidDataException(
                    $"Excluded fragment '{entry.Identity}' contains synthesized prose.");
        }
        else if (summaries.Length != 1 || summaries[0].Values.Count != 1
                 || string.IsNullOrWhiteSpace(summaries[0].Values[0]))
            throw new InvalidDataException(
                $"Synthesized entry '{entry.Identity}' has no unique nonempty definition.");
    }
}

static string DefinitionReportBase(string outputLibrary)
{
    var path = outputLibrary.EndsWith(".json.gz", StringComparison.OrdinalIgnoreCase)
        ? outputLibrary[..^8]
        : Path.Combine(Path.GetDirectoryName(outputLibrary)!,
            Path.GetFileNameWithoutExtension(outputLibrary));
    return path + "-definition-coverage";
}

static string DefinitionReport(PapyrusKnowledgeDefinitionSynthesisReport report)
{
    var text = new StringBuilder("# Papyrus Knowledge Definition Coverage\n\n");
    text.AppendLine("Definitions are deterministic summaries of declaration, documentation, loose-PSC, and NWMap evidence. They do not prove runtime execution or narrative outcomes.\n");
    text.AppendLine($"- Policy version: {report.PolicyVersion}");
    text.AppendLine($"- Symbols: {report.TotalSymbols:N0}");
    text.AppendLine($"- Defined: {report.DefinitionCount:N0}");
    text.AppendLine($"- Excluded generated fragments: {report.FragmentCount:N0}");
    text.AppendLine($"- Conflicts: {report.ConflictCount:N0}\n");
    text.AppendLine("## Completeness\n");
    text.AppendLine("| State | Count |");
    text.AppendLine("|---|---:|");
    foreach (var value in report.CompletenessCounts)
        text.AppendLine($"| {value.Key} | {value.Value:N0} |");
    text.AppendLine("\n## By member kind\n");
    AppendDefinitionTable(text, report.CountsByKind);
    text.AppendLine("\n## By runtime source\n");
    AppendDefinitionTable(text, report.CountsByRuntimeSource);
    text.AppendLine("\n## Reproducibility inputs\n");
    text.AppendLine($"- Source plugin SHA-256: `{report.SourcePluginSha256}`");
    text.AppendLine($"- PSC corpus SHA-256: `{report.PapyrusSourceCorpusSha256}`");
    text.AppendLine($"- NWMap SHA-256: `{report.NwMapSha256}`");
    return text.ToString();
}

static void AppendDefinitionTable(StringBuilder text,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> values)
{
    var states = Enum.GetNames<PapyrusKnowledgeDefinitionCompleteness>();
    text.AppendLine("| Category | " + string.Join(" | ", states) + " |");
    text.AppendLine("|---|" + string.Join(string.Empty, states.Select(_ => "---:|")));
    foreach (var value in values)
        text.AppendLine($"| {value.Key} | " + string.Join(" | ", states.Select(state =>
            value.Value.GetValueOrDefault(state).ToString("N0"))) + " |");
}

static async Task<int> BuildLibraryAsync(string[] args)
{
    if (args.Length != 3) { Usage(); return 2; }
    var result = await new PapyrusFullKnowledgeBuilder().BuildAsync(
        Path.GetFullPath(args[1]));
    var output = Path.GetFullPath(args[2]);
    await new PapyrusKnowledgeJsonWriter().WriteFullAsync(result, output);
    Console.WriteLine($"Generated {result.Library.Entries.Count} Skyrim Papyrus entries in '{output}'.");
    return 0;
}

static async Task<int> HarvestDocumentationAsync(string[] args)
{
    if (args.Length < 3) { Usage(); return 2; }
    string? cache = null;
    string? userAgent = null;
    var refresh = false;
    for (var index = 3; index < args.Length; index++)
    {
        if (args[index].Equals("--refresh", StringComparison.OrdinalIgnoreCase))
        {
            refresh = true;
            continue;
        }
        if (args[index].Equals("--cache", StringComparison.OrdinalIgnoreCase)
            && ++index < args.Length)
        {
            cache = Path.GetFullPath(args[index]);
            continue;
        }
        if (args[index].Equals("--user-agent", StringComparison.OrdinalIgnoreCase)
            && ++index < args.Length)
        {
            userAgent = args[index];
            continue;
        }
        throw new ArgumentException($"Unknown or incomplete option '{args[index]}'.");
    }
    var progress = new Progress<string>(value => Console.WriteLine(value));
    var result = await new PapyrusDocumentationHarvester().HarvestAsync(new(
        Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), cache, refresh,
        userAgent ?? "NarrativeWorkbench-PapyrusHarvester/1.0 (documentation acquisition)"),
        progress);
    Console.WriteLine($"Enriched {result.Report.MatchedSymbols} symbol(s); "
        + $"added {result.Report.ExternalDocumentedSymbols} external documented symbol(s).");
    Console.WriteLine($"Skyrim Script Extender (SKSE): "
        + $"{result.Report.SkyrimScriptExtenderSymbols} explicitly labeled symbol(s).");
    return 0;
}

static async Task<int> BuildMapAsync(string[] args)
{
    if (args.Length != 6) { Usage(); return 2; }
    var result = await new SkyrimNwMapBuilder().BuildAsync(new(
        Path.GetFullPath(args[1]), Path.GetFullPath(args[2]),
        Path.GetFullPath(args[3]), Path.GetFullPath(args[4])));
    var output = Path.GetFullPath(args[5]);
    await new SkyrimNwMapWriter().WriteAsync(output, result.Document);
    var aggregatePath = Path.ChangeExtension(output, ".aggregate.json");
    await File.WriteAllBytesAsync(aggregatePath, Aggregate(result));
    Console.WriteLine($"Mapped {result.Document.Observations.Count} structural and "
        + $"{result.Document.SourceObservations.Count} source observation(s), with "
        + $"{result.Document.Relationships.Count} relationship(s) in {result.Duration.TotalSeconds:0.0}s.");
    Console.WriteLine($"Local map: {output}");
    Console.WriteLine($"Sanitized aggregate: {aggregatePath}");
    return 0;
}

static async Task<int> BuildOverlayAsync(string[] args)
{
    if (args.Length != 4) { Usage(); return 2; }
    var map = await new SkyrimNwMapReader().ReadAsync(Path.GetFullPath(args[1]));
    var writer = new PapyrusKnowledgeJsonWriter();
    var library = writer.ReadLibrary(await File.ReadAllBytesAsync(Path.GetFullPath(args[2])));
    PapyrusKnowledgeLibraryValidator.ValidateCatalogFingerprint(
        library, map.Header.PapyrusCatalogSha256);
    var structuralEvidence = map.Observations.Where(value => value.Symbol is not null).Select(value =>
        new PapyrusKnowledgeObservationEvidence(value.Id,
            value.Symbol!.NormalizedIdentity,
            value.Kind switch
            {
                SkyrimPapyrusObservationKind.FragmentAttachment
                    => PapyrusKnowledgeObservationKind.FragmentAttachment,
                SkyrimPapyrusObservationKind.ScriptAttachment
                    => PapyrusKnowledgeObservationKind.ScriptAttachment,
                _ => PapyrusKnowledgeObservationKind.PropertyBinding,
            },
            value.OwnerIdentity, value.OwnerRecordType,
            value.Symbol.CatalogResolution == SkyrimNwMapResolutionState.Resolved,
            value.IdentityResolution is SkyrimNwMapResolutionState.Resolved
                or SkyrimNwMapResolutionState.NotApplicable
                or SkyrimNwMapResolutionState.Absent));
    var sourceEvidence = map.SourceObservations.Where(value =>
            value.Kind == SkyrimPapyrusSourceObservationKind.Call
            && value.Symbol is not null)
        .Select(value => new PapyrusKnowledgeObservationEvidence(
            value.Id, value.Symbol!.NormalizedIdentity,
            PapyrusKnowledgeObservationKind.SourceCall,
            value.ScriptIdentity, "PapyrusSource",
            value.Symbol.CatalogResolution == SkyrimNwMapResolutionState.Resolved,
            true, value.Arguments.Count,
            value.ReceiverExpression is null
                || value.ReceiverResolution == SkyrimNwMapResolutionState.Resolved,
            value.ControlFlow.Count > 0,
            value.Symbol.CatalogMatchCount > 1));
    var declarationEvidence = map.SourceObservations.Where(value =>
            value.Kind is SkyrimPapyrusSourceObservationKind.Function
                or SkyrimPapyrusSourceObservationKind.Event
            && value.Symbol is not null)
        .Select(value => new PapyrusKnowledgeObservationEvidence(
            value.Id, value.Symbol!.NormalizedIdentity,
            PapyrusKnowledgeObservationKind.SourceDeclaration,
            value.ScriptIdentity, "PapyrusSource",
            value.Symbol.CatalogResolution == SkyrimNwMapResolutionState.Resolved,
            true, IsAmbiguous: value.Symbol.CatalogMatchCount > 1));
    var evidence = structuralEvidence.Concat(sourceEvidence).Concat(declarationEvidence);
    var overlay = new PapyrusKnowledgeObservationOverlayBuilder().Build(library, evidence);
    var output = Path.GetFullPath(args[3]);
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    await WriteAtomicAsync(output, writer.WriteObservationOverlay(overlay));
    await WriteAtomicAsync(Path.ChangeExtension(output, ".md"),
        Encoding.UTF8.GetBytes(OverlayReport(overlay, library)));
    await WriteAtomicAsync(Path.ChangeExtension(output, ".summary.json"),
        OverlaySummary(overlay, library));
    Console.WriteLine($"Generated observation overlay for {overlay.Entries.Count} Knowledge Entries.");
    return 0;
}

static byte[] Aggregate(SkyrimNwMapBuildResult result)
{
    var document = result.Document;
    var aggregate = new
    {
        formatVersion = document.Header.FormatVersion,
        sourcePluginFilename = document.Header.SourcePluginFilename,
        sourcePluginSha256 = document.Header.SourcePluginSha256,
        scannerSemanticsVersion = document.Header.ScannerSemanticsVersion,
        papyrusSourceCorpusSha256 = document.Header.PapyrusSourceCorpusSha256,
        sourceFileCount = document.Header.SourceFileCount,
        recordsExamined = result.RecordsExamined,
        vmadOwnersExamined = result.VmadOwnersExamined,
        observationCount = document.Observations.Count,
        relationshipCount = document.Relationships.Count,
        sourceObservationCount = document.SourceObservations.Count,
        sourceObservationsByKind = document.SourceObservations
            .GroupBy(value => value.Kind.ToString())
            .ToSortedDictionary(value => value.Key, value => value.Count()),
        sourceEvidenceByClass = document.SourceObservations
            .GroupBy(value => value.EvidenceClass.ToString())
            .ToSortedDictionary(value => value.Key, value => value.Count()),
        sourceParseStatus = document.SourceObservations
            .Where(value => value.Kind == SkyrimPapyrusSourceObservationKind.Script)
            .GroupBy(value => value.ParseStatus?.ToString() ?? "Unknown")
            .ToSortedDictionary(value => value.Key, value => value.Count()),
        observationsByKind = document.Observations.GroupBy(value => value.Kind.ToString())
            .ToSortedDictionary(value => value.Key, value => value.Count()),
        relationshipsByKind = document.Relationships.GroupBy(value => value.Kind.ToString())
            .ToSortedDictionary(value => value.Key, value => value.Count()),
        catalogResolution = document.Observations.Where(value => value.Symbol is not null)
            .GroupBy(value => value.Symbol!.CatalogResolution.ToString())
            .ToSortedDictionary(value => value.Key, value => value.Count()),
        completeness = document.Completeness.Dimensions,
        diagnosticCounts = document.Diagnostics.GroupBy(value => value.Code)
            .ToSortedDictionary(value => value.Key, value => value.Count()),
    };
    return JsonSerializer.SerializeToUtf8Bytes(aggregate, JsonOptions());
}

static string OverlayReport(PapyrusKnowledgeObservationOverlay overlay,
    PapyrusKnowledgeLibrary library)
{
    var fields = overlay.Entries.SelectMany(value => value.Fields).GroupBy(value => value.Field)
        .OrderBy(value => value.Key, StringComparer.Ordinal);
    var text = new StringBuilder("# Papyrus Knowledge Observation Coverage Delta\n\n");
    text.AppendLine("NWMap observations are structural evidence and do not prove runtime semantics.\n");
    text.AppendLine("## Per-symbol source evidence\n");
    text.AppendLine("| Knowledge symbol | Calls | Declarations | Arguments | Receivers | Control flow | Ambiguous | Unresolved |");
    text.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
    foreach (var entry in overlay.Entries)
    {
        int Count(string field) => entry.Fields.Single(value =>
            value.Field == field).ObservationCount;
        text.AppendLine($"| `{entry.KnowledgeIdentity}` | {entry.SourceCallCount} | "
            + $"{entry.SourceDeclarationCount} | {Count("observedArgumentShapes")} | "
            + $"{Count("observedReceiverTypes")} | {Count("observedControlFlowContext")} | "
            + $"{entry.AmbiguousObservationCount} | {entry.UnresolvedObservationCount} |");
    }
    text.AppendLine();
    text.AppendLine("## Base API surface\n");
    text.AppendLine("| Category | Count |");
    text.AppendLine("|---|---:|");
    text.AppendLine($"| Owners | {library.Entries.Select(value => value.Owner).Distinct(StringComparer.OrdinalIgnoreCase).Count()} |");
    text.AppendLine($"| Native functions | {library.Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function && value.Declaration.IsNative)} |");
    text.AppendLine($"| PSC wrapper functions | {library.Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function && !value.Declaration.IsNative)} |");
    text.AppendLine($"| Events | {library.Entries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Event)} |");
    text.AppendLine($"| Symbols with calls | {overlay.Entries.Count(value => value.SourceCallCount > 0)} |");
    text.AppendLine($"| Symbols without observed calls | {overlay.Entries.Count(value => value.SourceCallCount == 0)} |");
    text.AppendLine($"| Symbols with declarations | {overlay.Entries.Count(value => value.SourceDeclarationCount > 0)} |");
    text.AppendLine($"| Symbols with no source observation | {overlay.Entries.Count(value => value.SourceCallCount + value.SourceDeclarationCount == 0)} |");
    text.AppendLine();
    var overlayByIdentity = overlay.Entries.ToDictionary(value =>
        value.KnowledgeIdentity, StringComparer.OrdinalIgnoreCase);
    text.AppendLine("## Coverage by owner\n");
    text.AppendLine("| Owner | Native functions | Wrappers | Events | Call observations | Declaration observations |");
    text.AppendLine("|---|---:|---:|---:|---:|---:|");
    foreach (var owner in library.Entries.GroupBy(value => value.Owner,
                 StringComparer.OrdinalIgnoreCase).OrderBy(value => value.Key,
                 StringComparer.OrdinalIgnoreCase))
    {
        var evidence = owner.Select(value => overlayByIdentity[value.Identity]).ToArray();
        text.AppendLine($"| {owner.Key} | "
            + $"{owner.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function && value.Declaration.IsNative)} | "
            + $"{owner.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function && !value.Declaration.IsNative)} | "
            + $"{owner.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Event)} | "
            + $"{evidence.Sum(value => value.SourceCallCount)} | "
            + $"{evidence.Sum(value => value.SourceDeclarationCount)} |");
    }
    text.AppendLine();
    text.AppendLine("## Effective evidence states\n");
    text.AppendLine("| Evidence | Field count |");
    text.AppendLine("|---|---:|");
    foreach (var state in overlay.Entries.SelectMany(value => value.Fields)
                 .GroupBy(value => value.EffectiveEvidence)
                 .OrderBy(value => value.Key))
        text.AppendLine($"| {state.Key} | {state.Count()} |");
    text.AppendLine();
    text.AppendLine("## Remaining gap reasons\n");
    text.AppendLine("| Gap reason | Field count |");
    text.AppendLine("|---|---:|");
    foreach (var gap in overlay.Entries.SelectMany(value => value.Fields)
                 .Where(value => value.GapReason != PapyrusKnowledgeCoverageGapReason.None)
                 .GroupBy(value => value.GapReason).OrderBy(value => value.Key))
        text.AppendLine($"| {gap.Key} | {gap.Count()} |");
    text.AppendLine();
    text.AppendLine("## Field coverage delta\n");
    text.AppendLine("| Field | Improved | PSC | PEX | Static | Other |");
    text.AppendLine("|---|---:|---:|---:|---:|---:|");
    foreach (var field in fields)
    {
        var values = field.ToArray();
        int Count(PapyrusKnowledgeCoverageGapReason reason) => values.Count(value => value.GapReason == reason);
        var improved = values.Count(value => value.EffectiveEvidence == PapyrusKnowledgeEvidenceState.Observed
            && value.BaseEvidence != PapyrusKnowledgeEvidenceState.Observed);
        var known = Count(PapyrusKnowledgeCoverageGapReason.UnobservableWithoutPsc)
            + Count(PapyrusKnowledgeCoverageGapReason.UnobservableWithoutPex)
            + Count(PapyrusKnowledgeCoverageGapReason.UnobservableFromStaticEvidence);
        text.AppendLine($"| {field.Key} | {improved} | {Count(PapyrusKnowledgeCoverageGapReason.UnobservableWithoutPsc)} | "
            + $"{Count(PapyrusKnowledgeCoverageGapReason.UnobservableWithoutPex)} | "
            + $"{Count(PapyrusKnowledgeCoverageGapReason.UnobservableFromStaticEvidence)} | {values.Length - improved - known} |");
    }
    return text.ToString();
}

static byte[] OverlaySummary(PapyrusKnowledgeObservationOverlay overlay,
    PapyrusKnowledgeLibrary library)
{
    var byIdentity = overlay.Entries.ToDictionary(value =>
        value.KnowledgeIdentity, StringComparer.OrdinalIgnoreCase);
    var summary = new
    {
        formatVersion = 1,
        libraryId = library.Header?.LibraryId,
        selectionPolicyVersion = library.Header?.SelectionPolicyVersion,
        symbolCount = library.Entries.Count,
        owners = library.Entries.Select(value => value.Owner)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count(),
        nativeFunctions = library.Entries.Count(value =>
            value.SymbolKind == PapyrusKnowledgeSymbolKind.Function
            && value.Declaration.IsNative),
        wrapperFunctions = library.Entries.Count(value =>
            value.SymbolKind == PapyrusKnowledgeSymbolKind.Function
            && !value.Declaration.IsNative),
        events = library.Entries.Count(value =>
            value.SymbolKind == PapyrusKnowledgeSymbolKind.Event),
        symbolsWithCalls = overlay.Entries.Count(value => value.SourceCallCount > 0),
        symbolsWithoutObservedCalls = overlay.Entries.Count(value => value.SourceCallCount == 0),
        symbolsWithDeclarations = overlay.Entries.Count(value => value.SourceDeclarationCount > 0),
        callObservations = overlay.Entries.Sum(value => value.SourceCallCount),
        declarationObservations = overlay.Entries.Sum(value => value.SourceDeclarationCount),
        ambiguousObservations = overlay.Entries.Sum(value => value.AmbiguousObservationCount),
        unresolvedObservations = overlay.Entries.Sum(value => value.UnresolvedObservationCount),
        byOwner = library.Entries.GroupBy(value => value.Owner,
                StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value.Key, StringComparer.OrdinalIgnoreCase)
            .ToSortedDictionary(group => group.Key, group => new
            {
                nativeFunctions = group.Count(value =>
                    value.SymbolKind == PapyrusKnowledgeSymbolKind.Function
                    && value.Declaration.IsNative),
                wrapperFunctions = group.Count(value =>
                    value.SymbolKind == PapyrusKnowledgeSymbolKind.Function
                    && !value.Declaration.IsNative),
                events = group.Count(value =>
                    value.SymbolKind == PapyrusKnowledgeSymbolKind.Event),
                calls = group.Sum(value => byIdentity[value.Identity].SourceCallCount),
                declarations = group.Sum(value =>
                    byIdentity[value.Identity].SourceDeclarationCount),
            }),
        effectiveEvidence = overlay.Entries.SelectMany(value => value.Fields)
            .GroupBy(value => value.EffectiveEvidence.ToString())
            .OrderBy(value => value.Key, StringComparer.Ordinal)
            .ToSortedDictionary(value => value.Key, value => value.Count()),
        gapReasons = overlay.Entries.SelectMany(value => value.Fields)
            .Where(value => value.GapReason != PapyrusKnowledgeCoverageGapReason.None)
            .GroupBy(value => value.GapReason.ToString())
            .OrderBy(value => value.Key, StringComparer.Ordinal)
            .ToSortedDictionary(value => value.Key, value => value.Count()),
    };
    return JsonSerializer.SerializeToUtf8Bytes(summary, JsonOptions());
}

static JsonSerializerOptions JsonOptions() => new()
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    WriteIndented = false,
    Converters = { new JsonStringEnumConverter() },
};

static async Task WriteAtomicAsync(string path, byte[] content)
{
    var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        await File.WriteAllBytesAsync(temporary, content);
        File.Move(temporary, path, overwrite: true);
    }
    finally
    {
        if (File.Exists(temporary)) File.Delete(temporary);
    }
}

static void Usage() => Console.Error.WriteLine(
    "Usage:\n"
    + "  KnowledgeBuilder build-library <skyrim_functions.json> <output-directory>\n"
    + "  KnowledgeBuilder harvest-documentation <input-library.json[.gz]> <output-library.json.gz> [--cache <directory>] [--refresh] [--user-agent <value>]\n"
    + "  KnowledgeBuilder synthesize-definitions <input-library.json.gz> <input.nwmap> <output-library.json.gz>\n"
    + "  KnowledgeBuilder build-map <Skyrim.esm> <Skyrim.esm.nwref> <skyrim_functions.json> <psc-directory> <output.nwmap>\n"
    + "  KnowledgeBuilder build-overlay <input.nwmap> <knowledge-library.json> <overlay.json>");

static class GroupingExtensions
{
    public static SortedDictionary<TKey, TValue> ToSortedDictionary<TSource, TKey, TValue>(
        this IEnumerable<TSource> source, Func<TSource, TKey> keySelector,
        Func<TSource, TValue> valueSelector) where TKey : notnull =>
        new(source.ToDictionary(keySelector, valueSelector));
}
