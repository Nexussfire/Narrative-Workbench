using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimPapyrusSourceScanResult(
    string CorpusSha256,
    int FileCount,
    IReadOnlyList<SkyrimPapyrusSourceObservation> Observations,
    IReadOnlyList<SkyrimPapyrusRelationship> Relationships,
    IReadOnlyList<SkyrimNwMapCompletenessDimension> Completeness,
    IReadOnlyList<SkyrimNwMapDiagnostic> Diagnostics);

public sealed class SkyrimPapyrusSourceObservationScanner
{
    public async Task<SkyrimPapyrusSourceScanResult> ScanAsync(
        string sourceDirectory,
        string sourcePluginSha256,
        PapyrusCatalog catalog,
        IReadOnlyList<SkyrimPapyrusObservation>? structuralObservations = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePluginSha256);
        ArgumentNullException.ThrowIfNull(catalog);
        var root = Path.GetFullPath(sourceDirectory);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Papyrus source directory '{root}' does not exist.");

        var paths = Directory.EnumerateFiles(root, "*.psc", SearchOption.AllDirectories)
            .Select(path => new SourcePath(path, NormalizeRelative(root, path)))
            .OrderBy(value => value.RelativePath, StringComparer.Ordinal)
            .ToArray();
        if (paths.Length == 0)
            throw new InvalidDataException($"Papyrus source directory '{root}' contains no .psc files.");

        var results = new ConcurrentBag<FileScan>();
        await Parallel.ForEachAsync(paths, new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount),
        }, async (path, token) =>
        {
            results.Add(await ScanFileAsync(path, sourcePluginSha256, catalog, token));
        });

        var files = results.OrderBy(value => value.RelativePath, StringComparer.Ordinal).ToArray();
        var corpusHash = CorpusHash(files);
        var observations = files.SelectMany(value => value.Observations).ToList();
        var relationships = files.SelectMany(value => value.Relationships).ToList();
        var diagnostics = files.SelectMany(value => value.Diagnostics).ToList();
        LinkStructuralEvidence(structuralObservations ?? [], observations,
            relationships, diagnostics);

        var completeFiles = files.Count(value => value.Status == SkyrimPapyrusSourceParseStatus.Complete);
        var failedFiles = files.Count(value => value.Status == SkyrimPapyrusSourceParseStatus.Failed);
        var partialFiles = files.Length - completeFiles - failedFiles;
        var calls = observations.Count(value => value.Kind == SkyrimPapyrusSourceObservationKind.Call);
        var resolvedCalls = observations.Count(value => value.Kind == SkyrimPapyrusSourceObservationKind.Call
            && value.Symbol?.CatalogResolution == SkyrimNwMapResolutionState.Resolved);
        var receivers = observations.Count(value => value.Kind == SkyrimPapyrusSourceObservationKind.Call
            && value.ReceiverExpression is not null);
        var resolvedReceivers = observations.Count(value => value.Kind == SkyrimPapyrusSourceObservationKind.Call
            && value.ReceiverExpression is not null
            && value.ReceiverResolution == SkyrimNwMapResolutionState.Resolved);
        var arguments = observations.Where(value => value.Kind == SkyrimPapyrusSourceObservationKind.Call)
            .SelectMany(value => value.Arguments).ToArray();
        var resolvedArguments = arguments.Count(value =>
            value.CatalogResolution == SkyrimNwMapResolutionState.Resolved);
        var statements = observations.Count(value => value.Kind is
            SkyrimPapyrusSourceObservationKind.Statement or
            SkyrimPapyrusSourceObservationKind.ControlFlow);
        var declarations = observations.Count(value => value.Kind is
            SkyrimPapyrusSourceObservationKind.Function or
            SkyrimPapyrusSourceObservationKind.Event);
        var resolvedDeclarations = observations.Count(value =>
            value.Kind is SkyrimPapyrusSourceObservationKind.Function
                or SkyrimPapyrusSourceObservationKind.Event
            && value.Symbol?.CatalogResolution == SkyrimNwMapResolutionState.Resolved);
        var linked = relationships.Count(value => value.Kind is
            SkyrimPapyrusRelationshipKind.StructuralAttachmentMatchesSourceScript or
            SkyrimPapyrusRelationshipKind.StructuralFragmentMatchesSourceCallable);
        var linkCandidates = (structuralObservations ?? []).Count(value => value.Kind is
            SkyrimPapyrusObservationKind.ScriptAttachment or
            SkyrimPapyrusObservationKind.FragmentAttachment);
        var dimensions = new[]
        {
            Dimension("SourceFileEnumerationCoverage", files.Length, files.Length),
            Dimension("SyntaxParsingCoverage", files.Length, completeFiles,
                partialFiles, malformed: failedFiles,
                codes: partialFiles + failedFiles > 0 ? ["PSC_PARSE_PARTIAL"] : []),
            Dimension("SourceCallableAndStatementCoverage",
                declarations + statements, declarations + statements),
            Dimension("SourceDeclarationCatalogCoverage", declarations,
                resolvedDeclarations, declarations - resolvedDeclarations,
                codes: declarations > resolvedDeclarations
                    ? ["PSC_DECLARATION_CATALOG_UNRESOLVED"] : []),
            Dimension("SourceCallCoverage", calls, calls),
            Dimension("SourceReceiverTypeCoverage", receivers, resolvedReceivers,
                receivers - resolvedReceivers,
                codes: receivers > resolvedReceivers ? ["PSC_RECEIVER_UNRESOLVED"] : []),
            Dimension("SourceArgumentCoverage", arguments.Length, resolvedArguments,
                arguments.Length - resolvedArguments,
                codes: arguments.Length > resolvedArguments ? ["PSC_ARGUMENT_UNRESOLVED"] : []),
            Dimension("SourceControlFlowCoverage", statements, statements),
            Dimension("VmadSourceLinkCoverage", linkCandidates, linked,
                Math.Max(0, linkCandidates - linked),
                codes: linkCandidates > linked ? ["PSC_VMAD_LINK_UNRESOLVED"] : []),
        };
        return new SkyrimPapyrusSourceScanResult(corpusHash, files.Length,
            Array.AsReadOnly(observations.OrderBy(value => value.Id, StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly(relationships.OrderBy(value => value.Id, StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly(dimensions),
            Array.AsReadOnly(diagnostics.OrderBy(value => value.Code, StringComparer.Ordinal)
                .ThenBy(value => value.SourceContext, StringComparer.Ordinal).ToArray()));
    }

    private static async Task<FileScan> ScanFileAsync(SourcePath source,
        string pluginHash, PapyrusCatalog catalog, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await File.ReadAllBytesAsync(source.FullPath, cancellationToken);
            var fileHash = Convert.ToHexString(SHA256.HashData(bytes));
            var text = Decode(bytes);
            var parsed = new PapyrusParser().Parse(text);
            var all = parsed.Tree.Root.DescendantsAndSelf().ToArray();
            var header = all.FirstOrDefault(value => value.Kind == PapyrusSyntaxKind.ScriptHeader);
            var scriptName = header?.Name ?? Path.GetFileNameWithoutExtension(source.RelativePath);
            var scriptIdentity = $"skyrimse:{scriptName.ToLowerInvariant()}";
            var status = parsed.Diagnostics.Any(value => value.Code == "PAPPARSE999")
                ? SkyrimPapyrusSourceParseStatus.Failed
                : parsed.HasErrors
                    ? SkyrimPapyrusSourceParseStatus.Partial
                    : SkyrimPapyrusSourceParseStatus.Complete;
            var mapper = new FileMapper(pluginHash, source.RelativePath, fileHash,
                text, scriptName, scriptIdentity, header?.Value, status,
                parsed.Diagnostics, catalog);
            mapper.Map(parsed.Tree.Root);
            return mapper.Build();
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException or DecoderFallbackException)
        {
            var name = Path.GetFileNameWithoutExtension(source.RelativePath);
            var fileHash = SkyrimNwMapIdentity.Create("unreadable-source", source.RelativePath);
            var id = SkyrimNwMapIdentity.CreateSourceObservationId(pluginHash,
                SkyrimNwMapFormat.ScannerSemanticsVersion, fileHash,
                $"skyrimse:{name.ToLowerInvariant()}", 0, 0, "script");
            var observation = new SkyrimPapyrusSourceObservation(id,
                SkyrimPapyrusEvidenceClass.ObservedSourceControlFlow,
                SkyrimPapyrusSourceObservationKind.Script,
                $"skyrimse:{name.ToLowerInvariant()}", source.RelativePath, fileHash,
                0, 1, 1, 0, 0, parseStatus: SkyrimPapyrusSourceParseStatus.Failed,
                diagnosticCodes: ["PSC_READ_FAILED"]);
            return new FileScan(source.RelativePath, fileHash,
                SkyrimPapyrusSourceParseStatus.Failed, [observation], [],
                [new(SkyrimNwMapDiagnosticSeverity.Error, "PSC_READ_FAILED",
                    exception.Message, source.RelativePath)]);
        }
    }

    private static void LinkStructuralEvidence(
        IReadOnlyList<SkyrimPapyrusObservation> structural,
        IReadOnlyList<SkyrimPapyrusSourceObservation> source,
        ICollection<SkyrimPapyrusRelationship> relationships,
        ICollection<SkyrimNwMapDiagnostic> diagnostics)
    {
        var scripts = source.Where(value => value.Kind == SkyrimPapyrusSourceObservationKind.Script)
            .GroupBy(value => value.ScriptIdentity, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(value => value.Key, value => value.ToArray(), StringComparer.OrdinalIgnoreCase);
        var callables = source.Where(value => value.Kind is SkyrimPapyrusSourceObservationKind.Function
                or SkyrimPapyrusSourceObservationKind.Event)
            .GroupBy(value => $"{value.ScriptIdentity}.{value.CallableName}",
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(value => value.Key, value => value.ToArray(), StringComparer.OrdinalIgnoreCase);
        foreach (var observation in structural)
        {
            if (observation.Kind == SkyrimPapyrusObservationKind.ScriptAttachment
                && observation.Symbol is { } script
                && scripts.TryGetValue(script.NormalizedIdentity, out var scriptMatches)
                && scriptMatches.Length == 1)
            {
                AddRelationship(relationships,
                    SkyrimPapyrusRelationshipKind.StructuralAttachmentMatchesSourceScript,
                    observation.Id, scriptMatches[0].Id, null);
            }
            else if (observation.Kind == SkyrimPapyrusObservationKind.FragmentAttachment
                && observation.Symbol is { } fragment)
            {
                var identity = fragment.NormalizedIdentity.EndsWith("()", StringComparison.Ordinal)
                    ? fragment.NormalizedIdentity[..^2]
                    : fragment.NormalizedIdentity;
                if (callables.TryGetValue(identity, out var callableMatches)
                    && callableMatches.Length == 1)
                {
                    AddRelationship(relationships,
                        SkyrimPapyrusRelationshipKind.StructuralFragmentMatchesSourceCallable,
                        observation.Id, callableMatches[0].Id, null);
                }
            }
        }
        var ambiguous = scripts.Count(value => value.Value.Length > 1)
            + callables.Count(value => value.Value.Length > 1);
        if (ambiguous > 0)
            diagnostics.Add(new SkyrimNwMapDiagnostic(
                SkyrimNwMapDiagnosticSeverity.Warning, "PSC_SOURCE_AMBIGUOUS",
                $"{ambiguous} source identity group(s) were ambiguous and were not linked to VMAD evidence."));
    }

    private static void AddRelationship(ICollection<SkyrimPapyrusRelationship> target,
        SkyrimPapyrusRelationshipKind kind, string source, string? targetObservation,
        string? targetIdentity)
    {
        target.Add(new SkyrimPapyrusRelationship(
            SkyrimNwMapIdentity.Create("rel", source, kind.ToString(),
                targetObservation ?? targetIdentity ?? string.Empty),
            kind, source, targetObservation, targetIdentity));
    }

    private static string NormalizeRelative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');

    private static string CorpusHash(IEnumerable<FileScan> files)
    {
        var canonical = string.Concat(files.Select(value =>
            value.RelativePath.ToLowerInvariant() + "\0" + value.FileHash + "\n"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static string Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes),
            new UTF8Encoding(false, true), true);
        return reader.ReadToEnd();
    }

    private static SkyrimNwMapCompletenessDimension Dimension(string name,
        long examined, long mapped, long unresolved = 0, long unsupported = 0,
        long malformed = 0, IReadOnlyList<string>? codes = null) => new(
            name, examined, mapped, unresolved, unsupported, malformed,
            unresolved + unsupported + malformed > 0
                ? SkyrimNwMapDimensionStatus.Partial
                : SkyrimNwMapDimensionStatus.Complete,
            codes ?? []);

    private sealed record SourcePath(string FullPath, string RelativePath);

    private sealed record FileScan(string RelativePath, string FileHash,
        SkyrimPapyrusSourceParseStatus Status,
        IReadOnlyList<SkyrimPapyrusSourceObservation> Observations,
        IReadOnlyList<SkyrimPapyrusRelationship> Relationships,
        IReadOnlyList<SkyrimNwMapDiagnostic> Diagnostics);

    private sealed class FileMapper
    {
        private static readonly HashSet<PapyrusSyntaxKind> StatementKinds =
        [
            PapyrusSyntaxKind.VariableDeclaration, PapyrusSyntaxKind.Assignment,
            PapyrusSyntaxKind.Return, PapyrusSyntaxKind.ExpressionStatement,
        ];
        private static readonly HashSet<PapyrusSyntaxKind> ControlKinds =
        [PapyrusSyntaxKind.If, PapyrusSyntaxKind.ElseIf, PapyrusSyntaxKind.Else,
            PapyrusSyntaxKind.While];

        private readonly string _pluginHash;
        private readonly string _path;
        private readonly string _fileHash;
        private readonly string _text;
        private readonly string _scriptName;
        private readonly string _scriptIdentity;
        private readonly string? _baseScript;
        private readonly SkyrimPapyrusSourceParseStatus _status;
        private readonly IReadOnlyList<PapyrusDiagnostic> _parseDiagnostics;
        private readonly PapyrusCatalog _catalog;
        private readonly List<SkyrimPapyrusSourceObservation> _observations = [];
        private readonly List<SkyrimPapyrusRelationship> _relationships = [];
        private readonly List<SkyrimNwMapDiagnostic> _diagnostics = [];
        private readonly Dictionary<string, string> _symbolTypes;
        private int _ordinal;
        private string _scriptObservationId = string.Empty;

        public FileMapper(string pluginHash, string path, string fileHash,
            string text, string scriptName, string scriptIdentity, string? baseScript,
            SkyrimPapyrusSourceParseStatus status,
            IReadOnlyList<PapyrusDiagnostic> parseDiagnostics, PapyrusCatalog catalog)
        {
            _pluginHash = pluginHash;
            _path = path;
            _fileHash = fileHash;
            _text = text;
            _scriptName = scriptName;
            _scriptIdentity = scriptIdentity;
            _baseScript = baseScript;
            _status = status;
            _parseDiagnostics = parseDiagnostics;
            _catalog = catalog;
            _symbolTypes = new(StringComparer.OrdinalIgnoreCase);
        }

        public void Map(PapyrusSyntaxNode root)
        {
            foreach (var declaration in root.DescendantsAndSelf().Where(value =>
                         value.Kind is PapyrusSyntaxKind.Property
                             or PapyrusSyntaxKind.Parameter
                             or PapyrusSyntaxKind.VariableDeclaration)
                     .Where(value => value.Name is not null && value.Value is not null))
                _symbolTypes[declaration.Name!] = declaration.Value!;

            _scriptObservationId = Add(root,
                SkyrimPapyrusEvidenceClass.ObservedSourceControlFlow,
                SkyrimPapyrusSourceObservationKind.Script, null, null, null,
                null, null, null, null, SkyrimNwMapResolutionState.NotApplicable, [], [],
                _status, _parseDiagnostics.Select(value => value.Code).ToArray());
            VisitChildren(root.Children, _scriptObservationId, null, null, null, []);
            foreach (var diagnostic in _parseDiagnostics)
                _diagnostics.Add(new SkyrimNwMapDiagnostic(
                    diagnostic.Severity == PapyrusDiagnosticSeverity.Error
                        ? SkyrimNwMapDiagnosticSeverity.Warning
                        : SkyrimNwMapDiagnosticSeverity.Information,
                    diagnostic.Code, diagnostic.Message,
                    $"{_path}:{diagnostic.Span.Start.Line}:{diagnostic.Span.Start.Column}"));
        }

        private void VisitChildren(IEnumerable<PapyrusSyntaxNode> nodes,
            string parentId, string? state, string? callableId,
            string? callableName,
            IReadOnlyList<SkyrimPapyrusControlFlowFrame> frames)
        {
            foreach (var node in nodes.OrderBy(value => value.Span.Start.Offset))
            {
                if (node.Kind == PapyrusSyntaxKind.State)
                {
                    VisitChildren(node.Children, parentId, node.Name, callableId,
                        callableName, frames);
                    continue;
                }
                if (node.Kind is PapyrusSyntaxKind.Function or PapyrusSyntaxKind.Event)
                {
                    var declaration = ResolveDeclaration(node);
                    var id = Add(node,
                        SkyrimPapyrusEvidenceClass.ObservedSourceControlFlow,
                        node.Kind == PapyrusSyntaxKind.Function
                            ? SkyrimPapyrusSourceObservationKind.Function
                            : SkyrimPapyrusSourceObservationKind.Event,
                        parentId, state, node.Name, null, null,
                        declaration.Symbol, null,
                        SkyrimNwMapResolutionState.NotApplicable, [], frames, null, []);
                    Rel(SkyrimPapyrusRelationshipKind.SourceScriptDeclaresCallable,
                        _scriptObservationId, id, null);
                    if (declaration.Symbol.CatalogResolution
                        == SkyrimNwMapResolutionState.Resolved)
                    {
                        Rel(SkyrimPapyrusRelationshipKind.SourceDeclarationResolvesCatalogSymbol,
                            id, null, declaration.Symbol.NormalizedIdentity);
                    }
                    else
                    {
                        _diagnostics.Add(new SkyrimNwMapDiagnostic(
                            SkyrimNwMapDiagnosticSeverity.Information,
                            declaration.DiagnosticCode,
                            declaration.DiagnosticMessage,
                            $"{_path}:{node.Span.Start.Line}:{node.Span.Start.Column}"));
                    }
                    VisitChildren(node.Children.Where(value => value.Kind != PapyrusSyntaxKind.Parameter),
                        id, state, id, node.Name, frames);
                    continue;
                }
                if (ControlKinds.Contains(node.Kind))
                {
                    var condition = node.Kind == PapyrusSyntaxKind.Else
                        ? null : node.Children.FirstOrDefault();
                    var id = Add(node,
                        SkyrimPapyrusEvidenceClass.ObservedSourceControlFlow,
                        SkyrimPapyrusSourceObservationKind.ControlFlow,
                        parentId, state, null, node.Kind.ToString(),
                        condition is null ? null : Slice(condition), null, null,
                        SkyrimNwMapResolutionState.NotApplicable, [], frames, null, []);
                    Rel(frames.Count > 0
                            ? SkyrimPapyrusRelationshipKind.SourceControlFlowContainsStatement
                            : SkyrimPapyrusRelationshipKind.SourceCallableContainsStatement,
                        parentId, id, null);
                    var frame = new SkyrimPapyrusControlFlowFrame(id,
                        node.Kind.ToString(), node.Kind.ToString(), node.Span.Start.Offset,
                        node.Span.Length, condition is null ? null : Slice(condition));
                    var nestedFrames = frames.Append(frame).ToArray();
                    if (condition is not null)
                        VisitExpression(condition, id, state, callableName, nestedFrames);
                    VisitChildren(node.Children.Skip(condition is null ? 0 : 1),
                        id, state, callableId, callableName, nestedFrames);
                    continue;
                }
                if (StatementKinds.Contains(node.Kind))
                {
                    var id = Add(node,
                        SkyrimPapyrusEvidenceClass.ObservedSourceControlFlow,
                        SkyrimPapyrusSourceObservationKind.Statement,
                        parentId, state, callableName, node.Kind.ToString(), Slice(node),
                        null, null, SkyrimNwMapResolutionState.NotApplicable, [], frames,
                        null, []);
                    Rel(frames.Count > 0
                            ? SkyrimPapyrusRelationshipKind.SourceControlFlowContainsStatement
                            : SkyrimPapyrusRelationshipKind.SourceCallableContainsStatement,
                        parentId, id, null);
                    foreach (var child in node.Children)
                        VisitExpression(child, id, state, callableName, frames);
                    continue;
                }
                VisitChildren(node.Children, parentId, state, callableId,
                    callableName, frames);
            }
        }

        private void VisitExpression(PapyrusSyntaxNode node, string statementId,
            string? state, string? callableName,
            IReadOnlyList<SkyrimPapyrusControlFlowFrame> frames)
        {
            if (node.Kind == PapyrusSyntaxKind.CallExpression)
            {
                var resolved = Resolve(node);
                var arguments = node.Children.Skip(1).Select((argument, index) =>
                    MapArgument(argument, index, resolved.Callable)).ToArray();
                var receiver = Receiver(node.Children.FirstOrDefault());
                var receiverType = ReceiverType(receiver);
                var receiverState = receiver is null
                    ? SkyrimNwMapResolutionState.Absent
                    : receiverType is null
                        ? SkyrimNwMapResolutionState.Unresolved
                        : SkyrimNwMapResolutionState.Resolved;
                var id = Add(node, SkyrimPapyrusEvidenceClass.ObservedSourceCall,
                    SkyrimPapyrusSourceObservationKind.Call, statementId, state,
                    callableName, null, Slice(node), resolved.Symbol, receiver,
                    receiverState, arguments, frames, null, [] , receiverType);
                Rel(SkyrimPapyrusRelationshipKind.SourceStatementContainsCall,
                    statementId, id, null);
                if (resolved.Symbol.CatalogResolution == SkyrimNwMapResolutionState.Resolved)
                    Rel(SkyrimPapyrusRelationshipKind.SourceCallResolvesCatalogSymbol,
                        id, null, resolved.Symbol.NormalizedIdentity);
            }
            foreach (var child in node.Children)
                VisitExpression(child, statementId, state, callableName, frames);
        }

        private ResolvedCall Resolve(PapyrusSyntaxNode call)
        {
            var name = call.Name ?? "unknown";
            var receiver = Receiver(call.Children.FirstOrDefault());
            var type = ReceiverType(receiver) ?? (receiver is null ? _scriptName : null);
            var matches = type is null ? [] : Find(type, name)
                .Where(value => HasCompatibleArguments(value.Item2, call)).ToArray();
            if (matches.Length == 0 && receiver is null && _baseScript is not null)
                matches = Find(_baseScript, name)
                    .Where(value => HasCompatibleArguments(value.Item2, call)).ToArray();
            if (matches.Length == 0 && receiver is null)
                matches = _catalog.Scripts.Values.Where(value =>
                        value.Functions.TryGetValue(name, out var callable)
                        && callable.IsGlobal && HasCompatibleArguments(callable, call))
                    .Select(value => (value, value.Functions[name])).Take(2).ToArray();
            var owner = matches.Length == 1 ? matches[0].Item1.Name : type ?? "unknown";
            var parameterTypes = matches.Length == 1
                ? string.Join(',', matches[0].Item2.Parameters.Select(value =>
                    value.Type.ToLowerInvariant()))
                : string.Empty;
            var identity = $"skyrimse:{owner.ToLowerInvariant()}.{name.ToLowerInvariant()}({parameterTypes})";
            return new ResolvedCall(new SkyrimPapyrusSymbolReference(
                string.IsNullOrWhiteSpace(receiver) ? name : $"{receiver}.{name}",
                identity, matches.Length == 1
                    ? SkyrimNwMapResolutionState.Resolved
                    : SkyrimNwMapResolutionState.Unresolved,
                matches.Length),
                matches.Length == 1 ? matches[0].Item2 : null);
        }

        private ResolvedDeclaration ResolveDeclaration(PapyrusSyntaxNode node)
        {
            var name = node.Name ?? "unknown";
            var parsedParameterTypes = node.Children
                .Where(value => value.Kind == PapyrusSyntaxKind.Parameter)
                .Select(value => NormalizeType(value.Value ?? "unknown"))
                .ToArray();
            var unresolvedIdentity = DeclarationIdentity(_scriptName, name,
                parsedParameterTypes);
            if (!_catalog.TryGetScript(_scriptName, out var script) || script is null)
            {
                return Unresolved("PSC_DECLARATION_SCRIPT_UNRESOLVED",
                    $"Declaration '{name}' could not be correlated because script "
                    + $"'{_scriptName}' is absent from the Papyrus catalog.");
            }

            var callables = node.Kind == PapyrusSyntaxKind.Event
                ? script.Events
                : script.Functions;
            if (!callables.TryGetValue(name, out var callable))
            {
                return Unresolved("PSC_DECLARATION_CATALOG_UNRESOLVED",
                    $"{node.Kind} declaration '{_scriptName}.{name}' is not present "
                    + "in the Papyrus catalog.");
            }

            var catalogParameterTypes = callable.Parameters
                .Select(value => NormalizeType(value.Type)).ToArray();
            if (!parsedParameterTypes.SequenceEqual(catalogParameterTypes,
                    StringComparer.OrdinalIgnoreCase))
            {
                return Unresolved("PSC_DECLARATION_SIGNATURE_MISMATCH",
                    $"{node.Kind} declaration "
                    + $"'{_scriptName}.{name}({string.Join(',', parsedParameterTypes)})' "
                    + $"does not match catalog signature '{callable.Signature}'.");
            }

            return new ResolvedDeclaration(new SkyrimPapyrusSymbolReference(
                name, DeclarationIdentity(script.Name, callable.Name,
                    catalogParameterTypes), SkyrimNwMapResolutionState.Resolved, 1),
                string.Empty, string.Empty);

            ResolvedDeclaration Unresolved(string code, string message) => new(
                new SkyrimPapyrusSymbolReference(name, unresolvedIdentity,
                    SkyrimNwMapResolutionState.Unresolved), code, message);
        }

        private static string DeclarationIdentity(string owner, string name,
            IReadOnlyList<string> parameterTypes) =>
            $"skyrimse:{owner.ToLowerInvariant()}.{name.ToLowerInvariant()}"
            + $"({string.Join(',', parameterTypes)})";

        private static string NormalizeType(string value) =>
            value.Trim().ToLowerInvariant();

        private IEnumerable<(PapyrusCatalogScript, PapyrusCatalogCallable)> Find(
            string type, string name)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var current = TrimArray(type);
            while (!string.IsNullOrWhiteSpace(current) && seen.Add(current)
                   && _catalog.TryGetScript(current, out var script) && script is not null)
            {
                if (script.Functions.TryGetValue(name, out var function))
                {
                    yield return (script, function);
                    yield break;
                }
                if (script.Events.TryGetValue(name, out var @event))
                {
                    yield return (script, @event);
                    yield break;
                }
                current = script.BaseScript ?? string.Empty;
            }
        }

        private static bool HasCompatibleArguments(PapyrusCatalogCallable callable,
            PapyrusSyntaxNode call)
        {
            var arguments = call.Children.Skip(1).ToArray();
            var required = callable.Parameters.Count(value => value.DefaultValue is null);
            if (arguments.Length < required || arguments.Length > callable.Parameters.Count)
                return false;
            var named = arguments.Where(value => value.Kind == PapyrusSyntaxKind.NamedArgument)
                .Select(value => value.Name).Where(value => value is not null).Cast<string>();
            return named.All(name => callable.Parameters.Any(value =>
                value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        }

        private SkyrimPapyrusSourceArgument MapArgument(PapyrusSyntaxNode argument,
            int ordinal, PapyrusCatalogCallable? callable)
        {
            var name = argument.Kind == PapyrusSyntaxKind.NamedArgument ? argument.Name : null;
            var expression = argument.Kind == PapyrusSyntaxKind.NamedArgument
                ? argument.Children.SingleOrDefault() ?? argument : argument;
            var parameter = name is null
                ? callable?.Parameters.ElementAtOrDefault(ordinal)
                : callable?.Parameters.FirstOrDefault(value => value.Name.Equals(
                    name, StringComparison.OrdinalIgnoreCase));
            return new SkyrimPapyrusSourceArgument(ordinal, name, Slice(expression),
                expression.Kind.ToString(), Literal(expression), InferType(expression),
                parameter?.Name, parameter?.Type,
                parameter is null ? SkyrimNwMapResolutionState.Unresolved
                    : SkyrimNwMapResolutionState.Resolved);
        }

        private string? ReceiverType(string? receiver)
        {
            if (receiver is null) return null;
            if (_symbolTypes.TryGetValue(receiver, out var type)) return TrimArray(type);
            return _catalog.TryGetScript(receiver, out _) ? receiver : null;
        }

        private string? InferType(PapyrusSyntaxNode node)
        {
            if (node.Kind == PapyrusSyntaxKind.NamedArgument && node.Children.Count == 1)
                return InferType(node.Children[0]);
            if (node.Kind == PapyrusSyntaxKind.LiteralExpression)
            {
                var value = node.Value ?? string.Empty;
                if (value.StartsWith('"')) return "String";
                if (value.Equals("true", StringComparison.OrdinalIgnoreCase)
                    || value.Equals("false", StringComparison.OrdinalIgnoreCase)) return "Bool";
                if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) return "None";
                return value.Contains('.') ? "Float" : "Int";
            }
            if (node.Kind == PapyrusSyntaxKind.IdentifierExpression
                && node.Name is { } name && _symbolTypes.TryGetValue(name, out var type))
                return type;
            if (node.Kind == PapyrusSyntaxKind.CastExpression) return node.Value;
            if (node.Kind == PapyrusSyntaxKind.CallExpression)
                return Resolve(node).Callable?.ReturnType;
            return null;
        }

        private static string? Receiver(PapyrusSyntaxNode? callee)
        {
            if (callee is not { Kind: PapyrusSyntaxKind.MemberAccessExpression,
                    Children.Count: > 0 }) return null;
            var receiver = callee.Children[0];
            return receiver.Kind == PapyrusSyntaxKind.IdentifierExpression
                ? receiver.Name
                : null;
        }

        private static string? Literal(PapyrusSyntaxNode node) =>
            node.Kind == PapyrusSyntaxKind.LiteralExpression ? node.Value : null;

        private string Add(PapyrusSyntaxNode node,
            SkyrimPapyrusEvidenceClass evidenceClass,
            SkyrimPapyrusSourceObservationKind kind, string? parentId,
            string? state, string? callable, string? statementKind,
            string? display, SkyrimPapyrusSymbolReference? symbol,
            string? receiver, SkyrimNwMapResolutionState receiverState,
            IReadOnlyList<SkyrimPapyrusSourceArgument> arguments,
            IReadOnlyList<SkyrimPapyrusControlFlowFrame> frames,
            SkyrimPapyrusSourceParseStatus? parseStatus,
            IReadOnlyList<string> diagnosticCodes,
            string? receiverType = null)
        {
            var ordinal = _ordinal++;
            var normalized = symbol?.NormalizedIdentity
                ?? $"{kind}:{callable ?? statementKind ?? node.Name ?? ordinal.ToString()}".ToLowerInvariant();
            var id = SkyrimNwMapIdentity.CreateSourceObservationId(_pluginHash,
                SkyrimNwMapFormat.ScannerSemanticsVersion, _fileHash,
                _scriptIdentity, ordinal, node.Span.Start.Offset, normalized);
            _observations.Add(new SkyrimPapyrusSourceObservation(id, evidenceClass,
                kind, _scriptIdentity, _path, _fileHash, ordinal,
                node.Span.Start.Line, node.Span.Start.Column, node.Span.Start.Offset,
                node.Span.Length, parentId, state, callable, statementKind, display,
                symbol, receiver, receiverType, receiverState, arguments, frames,
                parseStatus, diagnosticCodes));
            return id;
        }

        private void Rel(SkyrimPapyrusRelationshipKind kind, string source,
            string? target, string? identity) => AddRelationship(
                _relationships, kind, source, target, identity);

        private string Slice(PapyrusSyntaxNode node)
        {
            var start = Math.Clamp(node.Span.Start.Offset, 0, _text.Length);
            var length = Math.Clamp(node.Span.Length, 0, _text.Length - start);
            return _text.Substring(start, length).Trim();
        }

        public FileScan Build() => new(_path, _fileHash, _status,
            _observations, _relationships, _diagnostics);

        private static string TrimArray(string type) => type.EndsWith("[]", StringComparison.Ordinal)
            ? type[..^2] : type;

        private sealed record ResolvedCall(SkyrimPapyrusSymbolReference Symbol,
            PapyrusCatalogCallable? Callable);

        private sealed record ResolvedDeclaration(
            SkyrimPapyrusSymbolReference Symbol,
            string DiagnosticCode,
            string DiagnosticMessage);
    }
}
