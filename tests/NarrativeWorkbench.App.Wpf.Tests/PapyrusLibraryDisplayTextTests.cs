using NarrativeWorkbench.App.Wpf;
using NarrativeWorkbench.Bethesda.Papyrus;

namespace NarrativeWorkbench.App.Wpf.Tests;

public sealed class PapyrusLibraryDisplayTextTests
{
    [Fact]
    public void EveryBrowserEnumHasReadablePresentationText()
    {
        var values = Enum.GetValues<PapyrusKnowledgeSymbolKind>().Cast<object>()
            .Concat(Enum.GetValues<PapyrusKnowledgeImplementationFilter>().Cast<object>())
            .Concat(Enum.GetValues<PapyrusRuntimeSourceKind>().Cast<object>())
            .Concat(Enum.GetValues<PapyrusKnowledgeOrigin>().Cast<object>())
            .Concat(Enum.GetValues<PapyrusKnowledgeEvidenceState>().Cast<object>())
            .Concat(Enum.GetValues<PapyrusKnowledgeDefinitionCompleteness>().Cast<object>())
            .Concat(Enum.GetValues<PapyrusKnowledgeRelationshipKind>().Cast<object>())
            .Concat(Enum.GetValues<PapyrusKnowledgeSourceClass>().Cast<object>());

        foreach (var value in values)
        {
            var label = PapyrusLibraryDisplayText.Label(value);
            Assert.False(string.IsNullOrWhiteSpace(label));
            Assert.DoesNotContain("{", label, StringComparison.Ordinal);
            Assert.DoesNotContain(" = ", label, StringComparison.Ordinal);
        }

        Assert.Equal("Runtime source unverified",
            PapyrusLibraryDisplayText.Label(
                PapyrusRuntimeSourceKind.UnknownOrUnverified));
        Assert.Equal("Conflicting",
            PapyrusLibraryDisplayText.Label(
                PapyrusKnowledgeEvidenceState.Conflict));
    }

    [Theory]
    [InlineData("QF_MQ101_0003372B")]
    [InlineData("TIF__00012345_0")]
    [InlineData("SF_MyScene_00012345")]
    [InlineData("PF_MyPackage_00012345")]
    [InlineData("PRKF_MyPerk_00012345")]
    [InlineData("qf_lowercase")]
    public void RecognizesGeneratedFragmentOwners(string owner) =>
        Assert.True(PapyrusLibraryDisplayText.IsGeneratedFragmentOwner(owner));

    [Theory]
    [InlineData("Quest")]
    [InlineData("TopicInfo")]
    [InlineData("MyGameplayScript")]
    [InlineData("")]
    [InlineData(null)]
    public void DoesNotClassifyOrdinaryOwnersAsFragments(string? owner) =>
        Assert.False(PapyrusLibraryDisplayText.IsGeneratedFragmentOwner(owner));
}
