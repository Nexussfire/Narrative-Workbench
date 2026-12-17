using System.Collections.ObjectModel;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum SkyrimPapyrusReferenceState
{
    Local,
    Inherited,
    CatalogResolved,
    Ambiguous,
    Unresolved,
    CatalogUnavailable,
}

public enum SkyrimPapyrusAnalysisCompleteness
{
    Complete,
    SyntaxPartial,
    CatalogUnavailable,
    Partial,
}

public sealed record SkyrimPapyrusDeclarationEvidence(
    string Kind,
    string Name,
    string? Type,
    int Line,
    int Column,
    int SourceOffset,
    int SourceLength,
    string? StateName = null);

public sealed record SkyrimPapyrusCallEvidence(
    int SourceOrder,
    string DisplayExpression,
    string CallableName,
    string? OwningType,
    SkyrimPapyrusReferenceState ResolutionState,
    string? ResolvedSignature,
    int Line,
    int Column,
    int SourceOffset,
    int SourceLength,
    string? Diagnostic,
    string? KnowledgeIdentity = null);

public sealed record SkyrimPapyrusFragmentMatch(
    string RequestedFragmentName,
    bool IsMatched,
    string? DeclarationKind,
    int? Line,
    int? Column,
    int? SourceOffset,
    int? SourceLength,
    string? Diagnostic);

public sealed class SkyrimPapyrusSourceAnalysis
{
    public SkyrimPapyrusSourceAnalysis(
        string scriptName,
        string sourceHash,
        bool isDraftText,
        string? declaredScriptName,
        string? baseScriptName,
        PapyrusCatalogState catalogState,
        string catalogPath,
        IEnumerable<SkyrimPapyrusDeclarationEvidence> declarations,
        IEnumerable<SkyrimPapyrusCallEvidence> calls,
        SkyrimPapyrusFragmentMatch? fragmentMatch,
        IEnumerable<string> diagnostics,
        SkyrimPapyrusAnalysisCompleteness completeness,
        TimeSpan analysisDuration)
    {
        ScriptName = scriptName;
        SourceHash = sourceHash;
        IsDraftText = isDraftText;
        DeclaredScriptName = declaredScriptName;
        BaseScriptName = baseScriptName;
        CatalogState = catalogState;
        CatalogPath = catalogPath;
        Declarations = Array.AsReadOnly(declarations.ToArray());
        Calls = Array.AsReadOnly(calls.OrderBy(value => value.SourceOrder).ToArray());
        FragmentMatch = fragmentMatch;
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        Completeness = completeness;
        AnalysisDuration = analysisDuration;
    }

    public string ScriptName { get; }
    public string SourceHash { get; }
    public bool IsDraftText { get; }
    public string? DeclaredScriptName { get; }
    public string? BaseScriptName { get; }
    public PapyrusCatalogState CatalogState { get; }
    public string CatalogPath { get; }
    public IReadOnlyList<SkyrimPapyrusDeclarationEvidence> Declarations { get; }
    public IReadOnlyList<SkyrimPapyrusCallEvidence> Calls { get; }
    public SkyrimPapyrusFragmentMatch? FragmentMatch { get; }
    public IReadOnlyList<string> Diagnostics { get; }
    public SkyrimPapyrusAnalysisCompleteness Completeness { get; }
    public TimeSpan AnalysisDuration { get; }
    public string SourceKind => IsDraftText ? "PluginBench draft text" : "Resolved loose source";
    public string StatusSummary =>
        $"{Completeness} | Catalog: {CatalogState} | "
        + $"{Declarations.Count} declaration(s) | {Calls.Count} call(s)";
}
