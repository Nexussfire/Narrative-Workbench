using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.Bethesda.Papyrus.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void ParserAssemblyHasNoUiMutagenOrAuthoringDependencies()
    {
        var references = typeof(PapyrusParser).Assembly.GetReferencedAssemblies()
            .Select(value => value.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(references, value => value.Contains("Wpf", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, value => value.Contains("Nodify", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, value => value.Contains("Mutagen", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, value => value.Contains("Authoring", StringComparison.OrdinalIgnoreCase));
    }
}
