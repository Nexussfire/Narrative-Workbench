using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class PapyrusFullKnowledgeBuilderTests
{
    [Fact]
    public async Task BuildsCurrentCompleteCatalogAndRetainsCuratedIdentities()
    {
        var catalog = FindRepositoryFile("src", "Papyrus", "skyrim_functions.json");
        var result = await new PapyrusFullKnowledgeBuilder().BuildAsync(catalog);

        Assert.Equal(3, result.Library.FormatVersion);
        Assert.Equal(70034, result.Library.Entries.Count);
        Assert.Equal(21315, result.Library.Header!.FunctionCount);
        Assert.Equal(5212, result.Library.Header.EventCount);
        Assert.Equal(43507, result.Library.Header.PropertyCount);
        Assert.Equal(70034, result.Library.Header.LocalSymbolCount);
        Assert.Equal(0, result.Library.Header.ExternalDocumentedSymbolCount);
        Assert.Equal(70034, result.Library.Entries.Select(value => value.Identity)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(30, result.Library.Entries.Count(value => value.Provenance.Any(
            provenance => provenance.SourceClass == PapyrusKnowledgeSourceClass.ManualCuration)));
        Assert.Contains(result.Library.Entries, value =>
            value.Identity == "skyrimse:quest.getstage()");
        Assert.Contains(result.Library.Entries, value =>
            value.Identity.EndsWith(":property", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GeneratedDocumentationArtifactPreservesLocalTruthAndLabelsEverySkseEntry()
    {
        var path = FindRepositoryFile("docs", "papyrus-knowledge",
            "skyrimse-papyrus-knowledge-v3.json.gz");
        var library = new PapyrusKnowledgeJsonWriter().ReadLibrary(
            await File.ReadAllBytesAsync(path));

        Assert.Equal(70389, library.Entries.Count);
        Assert.Equal(70034, library.Header!.LocalSymbolCount);
        Assert.Equal(355, library.Header.ExternalDocumentedSymbolCount);
        var getStage = library.Entries.Single(value =>
            value.Identity == "skyrimse:quest.getstage()");
        Assert.Equal(PapyrusKnowledgeEvidenceState.Exact,
            getStage.Declaration.Evidence);
        Assert.Contains(getStage.Provenance, value =>
            value.SourceClass == PapyrusKnowledgeSourceClass.CreationKitWiki);
        var getPriority = library.Entries.Single(value =>
            value.Identity == "skyrimse:quest.getpriority()");
        Assert.Equal(PapyrusKnowledgeOrigin.ExternalLibrary, getPriority.Origin);
        Assert.Equal(PapyrusKnowledgeEvidenceState.Documented,
            getPriority.Declaration.Evidence);
        Assert.Equal(PapyrusRuntimeSourceKind.SkyrimScriptExtender,
            getPriority.RuntimeSource.Kind);
        Assert.All(library.Entries.Where(value => value.RuntimeSource.Kind
                == PapyrusRuntimeSourceKind.SkyrimScriptExtender), value =>
        {
            Assert.Contains("Skyrim Script Extender (SKSE)",
                value.RuntimeSource.DisplayLabel);
            Assert.NotEmpty(value.RuntimeSource.Evidence);
        });
    }

    private static string FindRepositoryFile(params string[] relativeParts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine([directory.FullName, .. relativeParts]);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException("Could not locate repository test data.");
    }
}
