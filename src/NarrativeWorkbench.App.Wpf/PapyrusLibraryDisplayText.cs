using System.Globalization;
using System.Text;
using System.Windows.Data;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.App.Wpf;

public static class PapyrusLibraryDisplayText
{
    public static string Label(object? value) => value switch
    {
        null => string.Empty,
        PapyrusKnowledgeSymbolKind.Function => "Function",
        PapyrusKnowledgeSymbolKind.Event => "Event",
        PapyrusKnowledgeSymbolKind.Property => "Property",
        PapyrusKnowledgeImplementationFilter.All => "All implementations",
        PapyrusKnowledgeImplementationFilter.Native => "Native",
        PapyrusKnowledgeImplementationFilter.PscDefined => "PSC-defined",
        PapyrusRuntimeSourceKind.VanillaSkyrim => "Vanilla Skyrim",
        PapyrusRuntimeSourceKind.SkyrimScriptExtender =>
            "Skyrim Script Extender (SKSE)",
        PapyrusRuntimeSourceKind.OtherScriptExtender => "Other script extender",
        PapyrusRuntimeSourceKind.BethesdaShippedScript =>
            "Bethesda-shipped script",
        PapyrusRuntimeSourceKind.UnknownOrUnverified =>
            "Runtime source unverified",
        PapyrusKnowledgeOrigin.BaseApi => "Base API",
        PapyrusKnowledgeOrigin.BethesdaShippedScript =>
            "Bethesda-shipped script",
        PapyrusKnowledgeOrigin.ExternalLibrary => "External library",
        PapyrusKnowledgeOrigin.ProjectScript => "Project script",
        PapyrusKnowledgeEvidenceState.Exact => "Exact",
        PapyrusKnowledgeEvidenceState.Documented => "Documented",
        PapyrusKnowledgeEvidenceState.Derived => "Derived",
        PapyrusKnowledgeEvidenceState.Curated => "Curated",
        PapyrusKnowledgeEvidenceState.Observed => "Observed",
        PapyrusKnowledgeEvidenceState.Unknown => "Unknown",
        PapyrusKnowledgeEvidenceState.Conflict => "Conflicting",
        PapyrusKnowledgeDefinitionCompleteness.Full => "Full",
        PapyrusKnowledgeDefinitionCompleteness.Partial => "Partial",
        PapyrusKnowledgeDefinitionCompleteness.StructuralOnly => "Structural only",
        PapyrusKnowledgeDefinitionCompleteness.Conflict => "Conflict",
        PapyrusKnowledgeDefinitionCompleteness.ExcludedFragment => "Excluded fragment",
        PapyrusKnowledgeRelationshipKind relationship => Humanize(
            relationship.ToString()),
        PapyrusKnowledgeSourceClass source => Humanize(source.ToString()),
        _ => Humanize(value.ToString() ?? string.Empty),
    };

    public static bool IsGeneratedFragmentOwner(string? owner) =>
        PapyrusGeneratedFragmentClassifier.IsGeneratedOwner(owner);

    private static string Humanize(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var builder = new StringBuilder(value.Length + 8);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (index > 0 && char.IsUpper(character)
                && !char.IsUpper(value[index - 1]))
                builder.Append(' ');
            builder.Append(character);
        }
        return builder.ToString();
    }
}

public sealed class PapyrusLibraryDisplayTextConverter : IValueConverter
{
    public static PapyrusLibraryDisplayTextConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter,
        CultureInfo culture) => PapyrusLibraryDisplayText.Label(value);

    public object ConvertBack(object value, Type targetType, object? parameter,
        CultureInfo culture) => throw new NotSupportedException();
}
