using System.Collections.Concurrent;
using System.Diagnostics;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimPapyrusSourceAnalysisService
{
    private readonly PapyrusParser _parser;
    private readonly PapyrusCatalogLoader _catalogLoader;
    private readonly PapyrusCatalogPathResolver _pathResolver;
    private readonly string? _configuredCatalogPath;
    private readonly ConcurrentDictionary<
        AnalysisKey,
        Lazy<Task<SkyrimPapyrusSourceAnalysis>>> _cache = new();

    public SkyrimPapyrusSourceAnalysisService(
        string? catalogPath = null,
        PapyrusParser? parser = null,
        PapyrusCatalogLoader? catalogLoader = null,
        PapyrusCatalogPathResolver? pathResolver = null)
    {
        _configuredCatalogPath = catalogPath;
        _parser = parser ?? new PapyrusParser();
        _catalogLoader = catalogLoader ?? new PapyrusCatalogLoader();
        _pathResolver = pathResolver ?? new PapyrusCatalogPathResolver();
    }

    public Task<SkyrimPapyrusSourceAnalysis> AnalyzeAsync(
        string scriptName,
        string sourceText,
        string sourceHash,
        string? fragmentName = null,
        bool isDraftText = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptName);
        ArgumentNullException.ThrowIfNull(sourceText);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceHash);
        cancellationToken.ThrowIfCancellationRequested();
        var catalogPath = _pathResolver.Resolve(_configuredCatalogPath);
        var catalogFingerprint = File.Exists(catalogPath)
            ? $"{new FileInfo(catalogPath).Length}:{File.GetLastWriteTimeUtc(catalogPath).Ticks}"
            : "missing";
        var key = new AnalysisKey(
            scriptName.Trim(),
            sourceHash,
            fragmentName?.Trim(),
            isDraftText,
            PapyrusDialect.SkyrimSpecialEdition,
            catalogPath,
            catalogFingerprint);
        var task = _cache.GetOrAdd(
            key,
            value => new Lazy<Task<SkyrimPapyrusSourceAnalysis>>(
                () => AnalyzeCoreAsync(value, sourceText),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        return task.WaitAsync(cancellationToken);
    }

    private async Task<SkyrimPapyrusSourceAnalysis> AnalyzeCoreAsync(
        AnalysisKey key,
        string sourceText)
    {
        var timer = Stopwatch.StartNew();
        var parsed = _parser.Parse(sourceText, key.Dialect);
        var catalogResult = await _catalogLoader.LoadAsync(key.CatalogPath);
        var nodes = parsed.Tree.Root.DescendantsAndSelf().ToArray();
        var header = nodes.FirstOrDefault(value =>
            value.Kind == PapyrusSyntaxKind.ScriptHeader);
        var declarations = MapDeclarations(parsed.Tree.Root);
        var localCallables = nodes.Where(value =>
                value.Kind is PapyrusSyntaxKind.Function or PapyrusSyntaxKind.Event)
            .Select(value => value.Name)
            .Where(value => value is not null)
            .Cast<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var symbolTypes = nodes.Where(value => value.Kind is
                PapyrusSyntaxKind.Property or
                PapyrusSyntaxKind.Parameter or
                PapyrusSyntaxKind.VariableDeclaration)
            .Where(value => value.Name is not null && value.Value is not null)
            .GroupBy(value => value.Name!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Last().Value!,
                StringComparer.OrdinalIgnoreCase);
        var calls = nodes.Where(value => value.Kind == PapyrusSyntaxKind.CallExpression)
            .OrderBy(value => value.Span.Start.Offset)
            .Select((value, index) => ResolveCall(
                value,
                index,
                localCallables,
                symbolTypes,
                header?.Value,
                catalogResult))
            .ToArray();
        var fragment = MatchFragment(key.FragmentName, nodes);
        var diagnostics = parsed.Diagnostics.Select(value =>
                $"{value.Severity} {value.Code} at "
                + $"{value.Span.Start.Line}:{value.Span.Start.Column}: {value.Message}")
            .Concat(catalogResult.Diagnostic is { } catalogDiagnostic
                ? [catalogDiagnostic]
                : [])
            .Concat(calls.Where(value => value.Diagnostic is not null)
                .Select(value => value.Diagnostic!))
            .Concat(fragment?.Diagnostic is { } fragmentDiagnostic
                ? [fragmentDiagnostic]
                : [])
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var completeness = parsed.HasErrors && !catalogResult.IsAvailable
            ? SkyrimPapyrusAnalysisCompleteness.Partial
            : parsed.HasErrors
                ? SkyrimPapyrusAnalysisCompleteness.SyntaxPartial
                : !catalogResult.IsAvailable
                    ? SkyrimPapyrusAnalysisCompleteness.CatalogUnavailable
                    : calls.Any(value => value.ResolutionState is
                        SkyrimPapyrusReferenceState.Ambiguous or
                        SkyrimPapyrusReferenceState.Unresolved)
                        ? SkyrimPapyrusAnalysisCompleteness.Partial
                        : SkyrimPapyrusAnalysisCompleteness.Complete;
        timer.Stop();
        return new SkyrimPapyrusSourceAnalysis(
            key.ScriptName,
            key.SourceHash,
            key.IsDraftText,
            header?.Name,
            header?.Value,
            catalogResult.State,
            key.CatalogPath,
            declarations,
            calls,
            fragment,
            diagnostics.Append(
                "Calls are ordered source evidence only; source order does not prove runtime execution or narrative outcome."),
            completeness,
            timer.Elapsed);
    }

    private static IReadOnlyList<SkyrimPapyrusDeclarationEvidence> MapDeclarations(
        PapyrusSyntaxNode root)
    {
        var result = new List<SkyrimPapyrusDeclarationEvidence>();
        Visit(root, null);
        return result.OrderBy(value => value.SourceOffset).ToArray();

        void Visit(PapyrusSyntaxNode node, string? containingState)
        {
            var state = node.Kind == PapyrusSyntaxKind.State
                ? node.Name
                : containingState;
            if (node.Kind is PapyrusSyntaxKind.ScriptHeader
                or PapyrusSyntaxKind.Import
                or PapyrusSyntaxKind.Property
                or PapyrusSyntaxKind.Function
                or PapyrusSyntaxKind.Event
                or PapyrusSyntaxKind.State
                or PapyrusSyntaxKind.Parameter
                or PapyrusSyntaxKind.VariableDeclaration)
            {
                result.Add(new SkyrimPapyrusDeclarationEvidence(
                    node.Kind.ToString(),
                    node.Name ?? node.Value ?? node.Kind.ToString(),
                    node.Value,
                    node.Span.Start.Line,
                    node.Span.Start.Column,
                    node.Span.Start.Offset,
                    node.Span.Length,
                    node.Kind is PapyrusSyntaxKind.Function or PapyrusSyntaxKind.Event
                        ? containingState
                        : null));
            }
            foreach (var child in node.Children) Visit(child, state);
        }
    }

    private static SkyrimPapyrusCallEvidence ResolveCall(
        PapyrusSyntaxNode call,
        int sourceOrder,
        IReadOnlySet<string> localCallables,
        IReadOnlyDictionary<string, string> symbolTypes,
        string? baseScript,
        PapyrusCatalogLoadResult catalogResult)
    {
        var name = call.Name ?? "[unknown call]";
        var receiver = ReceiverName(call.Children.FirstOrDefault());
        var display = receiver is null ? $"{name}(...)" : $"{receiver}.{name}(...)";
        if (receiver is null && localCallables.Contains(name))
        {
            return Evidence(SkyrimPapyrusReferenceState.Local, null, null, null);
        }
        if (!catalogResult.IsAvailable)
        {
            return Evidence(
                SkyrimPapyrusReferenceState.CatalogUnavailable,
                receiver,
                null,
                $"Call '{display}' cannot be resolved because the Papyrus catalog is unavailable.");
        }

        var catalog = catalogResult.Catalog!;
        string? targetType = null;
        if (receiver is not null)
        {
            if (symbolTypes.TryGetValue(receiver, out var symbolType))
            {
                targetType = symbolType;
            }
            else if (catalog.TryGetScript(receiver, out _))
            {
                targetType = receiver;
            }
        }
        else
        {
            targetType = baseScript;
        }

        var matches = targetType is null
            ? catalog.Scripts.Values.Where(script =>
                    script.FindFunctions(name).Any(function =>
                        function.IsGlobal && HasCompatibleArguments(function, call,
                            symbolTypes)))
                .SelectMany(script => script.FindFunctions(name)
                    .Where(function => function.IsGlobal
                        && HasCompatibleArguments(function, call, symbolTypes))
                    .Select(function => (Script: script, Function: function)))
                .Take(2)
                .ToArray()
            : FindInHierarchy(catalog, targetType, name, call, symbolTypes)
                .Take(2).ToArray();
        if (matches.Length == 1)
        {
            var state = receiver is null
                ? SkyrimPapyrusReferenceState.Inherited
                : SkyrimPapyrusReferenceState.CatalogResolved;
            return Evidence(state, matches[0].Script.Name,
                matches[0].Function.Signature, null,
                PapyrusKnowledgeIdentity.Callable("SkyrimSE",
                    matches[0].Script.Name, matches[0].Function.Name,
                    matches[0].Function.Parameters));
        }
        if (matches.Length > 1)
        {
            return Evidence(
                SkyrimPapyrusReferenceState.Ambiguous,
                targetType,
                null,
                $"Call '{display}' matches multiple catalog declarations.");
        }
        return Evidence(
            SkyrimPapyrusReferenceState.Unresolved,
            targetType,
            null,
            $"Call '{display}' is not defined locally or by the available catalog context.");

        SkyrimPapyrusCallEvidence Evidence(
            SkyrimPapyrusReferenceState state,
            string? owner,
            string? signature,
            string? diagnostic,
            string? knowledgeIdentity = null) => new(
                sourceOrder,
                display,
                name,
                owner,
                state,
                signature,
                call.Span.Start.Line,
                call.Span.Start.Column,
                call.Span.Start.Offset,
                call.Span.Length,
                diagnostic,
                knowledgeIdentity);
    }

    private static IEnumerable<(PapyrusCatalogScript Script, PapyrusCatalogCallable Function)>
        FindInHierarchy(PapyrusCatalog catalog, string type, string function,
            PapyrusSyntaxNode call,
            IReadOnlyDictionary<string, string> symbolTypes)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var current = type;
        while (visited.Add(current)
               && catalog.TryGetScript(current, out var script)
               && script is not null)
        {
            var matches = script.FindFunctions(function)
                .Where(value => HasCompatibleArguments(value, call, symbolTypes))
                .ToArray();
            if (matches.Length > 0)
            {
                foreach (var callable in matches)
                    yield return (script, callable);
                yield break;
            }
            current = script.BaseScript ?? string.Empty;
        }
    }

    private static bool HasCompatibleArguments(PapyrusCatalogCallable callable,
        PapyrusSyntaxNode call,
        IReadOnlyDictionary<string, string> symbolTypes)
    {
        var arguments = call.Children.Skip(1).ToArray();
        var required = callable.Parameters.Count(value => value.DefaultValue is null);
        if (arguments.Length < required || arguments.Length > callable.Parameters.Count)
            return false;
        if (!arguments.Where(value => value.Kind == PapyrusSyntaxKind.NamedArgument)
            .Select(value => value.Name).Where(value => value is not null)
            .Cast<string>().All(name => callable.Parameters.Any(value =>
                value.Name.Equals(name, StringComparison.OrdinalIgnoreCase))))
            return false;
        for (var index = 0; index < arguments.Length; index++)
        {
            var argument = arguments[index];
            var parameter = argument.Kind == PapyrusSyntaxKind.NamedArgument
                ? callable.Parameters.First(value => value.Name.Equals(argument.Name,
                    StringComparison.OrdinalIgnoreCase))
                : callable.Parameters[index];
            var expression = argument.Kind == PapyrusSyntaxKind.NamedArgument
                ? argument.Children.SingleOrDefault() ?? argument
                : argument;
            var inferred = InferArgumentType(expression, symbolTypes);
            if (inferred is not null && !parameter.Type.Equals(inferred,
                    StringComparison.OrdinalIgnoreCase)
                && !(parameter.Type.Equals("Float", StringComparison.OrdinalIgnoreCase)
                     && inferred.Equals("Int", StringComparison.OrdinalIgnoreCase)))
                return false;
        }
        return true;
    }

    private static string? InferArgumentType(PapyrusSyntaxNode node,
        IReadOnlyDictionary<string, string> symbolTypes)
    {
        if (node.Kind == PapyrusSyntaxKind.LiteralExpression)
        {
            var value = node.Value ?? string.Empty;
            if (value.StartsWith('"')) return "String";
            if (value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value.Equals("false", StringComparison.OrdinalIgnoreCase)) return "Bool";
            if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) return null;
            return value.Contains('.') ? "Float" : "Int";
        }
        if (node.Kind == PapyrusSyntaxKind.IdentifierExpression
            && node.Name is { } name && symbolTypes.TryGetValue(name, out var type))
            return type;
        if (node.Kind == PapyrusSyntaxKind.CastExpression) return node.Value;
        return null;
    }

    private static string? ReceiverName(PapyrusSyntaxNode? callee) => callee switch
    {
        { Kind: PapyrusSyntaxKind.MemberAccessExpression, Children.Count: > 0 }
            => callee.Children[0].Name,
        _ => null,
    };

    private static SkyrimPapyrusFragmentMatch? MatchFragment(
        string? fragmentName,
        IEnumerable<PapyrusSyntaxNode> nodes)
    {
        if (string.IsNullOrWhiteSpace(fragmentName)) return null;
        var matches = nodes.Where(value =>
                value.Kind is PapyrusSyntaxKind.Function or PapyrusSyntaxKind.Event
                && string.Equals(value.Name, fragmentName, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return matches.Length == 1
            ? new SkyrimPapyrusFragmentMatch(
                fragmentName,
                true,
                matches[0].Kind.ToString(),
                matches[0].Span.Start.Line,
                matches[0].Span.Start.Column,
                matches[0].Span.Start.Offset,
                matches[0].Span.Length,
                null)
            : new SkyrimPapyrusFragmentMatch(
                fragmentName,
                false,
                null,
                null,
                null,
                null,
                null,
                matches.Length == 0
                    ? $"Fragment declaration '{fragmentName}' was not found in the available source."
                    : $"Fragment declaration '{fragmentName}' is ambiguous in the available source.");
    }

    private sealed record AnalysisKey(
        string ScriptName,
        string SourceHash,
        string? FragmentName,
        bool IsDraftText,
        PapyrusDialect Dialect,
        string CatalogPath,
        string CatalogFingerprint);
}
