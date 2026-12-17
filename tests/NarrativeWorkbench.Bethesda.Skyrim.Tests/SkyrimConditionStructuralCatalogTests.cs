using Mutagen.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimConditionStructuralCatalogTests
{
    [Fact]
    public void CatalogAuditsPinnedMutagenConditionDataSurface()
    {
        var catalog = SkyrimConditionStructuralCatalog.Default;

        Assert.Equal(423, catalog.Descriptors.Count);
        Assert.Equal(
            402,
            catalog.Descriptors.Select(value => value.Function).Distinct()
                .Count());
        Assert.All(catalog.Descriptors, descriptor =>
        {
            Assert.False(string.IsNullOrWhiteSpace(descriptor.FunctionName));
            Assert.False(string.IsNullOrWhiteSpace(descriptor.DataKind));
            Assert.Equal(2, descriptor.Parameters.Count);
        });
        Assert.True(catalog.FindAllByFunction("GetVATSValue").Count > 1);
        Assert.Null(catalog.FindByFunction("NotAConditionFunction"));
        Assert.Null(catalog.FindByData(new UnknownConditionData()));
    }

    [Fact]
    public void EveryAuthoringDefinitionHasTypedMutagenEvidence()
    {
        var catalog = SkyrimConditionStructuralCatalog.Default;

        Assert.All(SkyrimConditionLibrary.Default.Definitions, definition =>
        {
            var evidence = catalog.FindAllByFunction(
                definition.EngineFunctionName);
            Assert.NotEmpty(evidence);
            Assert.True(evidence.Any(descriptor =>
                    descriptor.Parameters.Count(value => !value.IsUnused)
                        == definition.Parameters.Count
                    && descriptor.Parameters.Where(value => !value.IsUnused)
                        .All(value => value.StorageKind
                            != SkyrimConditionParameterStorageKind.Unknown)),
                $"{definition.EngineFunctionName} does not have a verified "
                + "Mutagen parameter shape matching its authoring definition.");
        });
        Assert.DoesNotContain(
            SkyrimConditionLibrary.Default.Definitions,
            definition => definition.EngineFunctionName is
                "GetIsCurrentLocation" or "GetIsCurrentLocationAlias");
        Assert.Contains(
            SkyrimConditionLibrary.Default.Definitions,
            definition => definition.EngineFunctionName
                == Condition.Function.GetIsEditorLocation.ToString());
        Assert.Contains(
            SkyrimConditionLibrary.Default.Definitions,
            definition => definition.EngineFunctionName
                == Condition.Function.GetIsEditorLocAlias.ToString());
    }

    [Fact]
    public void GetInCellEvidenceMatchesVerifiedAuthoringShape()
    {
        var structural = Assert.Single(
            SkyrimConditionStructuralCatalog.Default.FindAllByFunction(
                Condition.Function.GetInCell.ToString()));
        var definition = Assert.Single(
            SkyrimConditionLibrary.Default.Definitions,
            value => value.EngineFunctionName
                == Condition.Function.GetInCell.ToString());

        Assert.Equal("GetInCell", structural.DataKind);
        Assert.Equal(
            SkyrimConditionParameterStorageKind.FormLinkOrIndex,
            structural.Parameters[0].StorageKind);
        Assert.Equal("Cell", structural.Parameters[0].ValueKind);
        Assert.True(structural.Parameters[1].IsUnused);
        var parameter = Assert.Single(definition.Parameters);
        Assert.Equal("cell", parameter.ParameterId);
        Assert.Equal(
            NarrativeWorkbench.Authoring.ConditionParameterKind.LocationIdentity,
            parameter.Kind);
        Assert.Equal(["CELL"], parameter.AllowedIdentityRecordTypes);
        Assert.Equal(
            NarrativeWorkbench.Authoring.ConditionResultType.Boolean,
            definition.ResultType);
        Assert.Equal(
            [
                NarrativeWorkbench.Authoring.AuthoringComparisonOperator.Equal,
                NarrativeWorkbench.Authoring.AuthoringComparisonOperator.NotEqual,
            ],
            definition.SupportedComparisons);
    }

    [Theory]
    [InlineData("GetInCell", "Authoring")]
    [InlineData("GetDead", "Explanation")]
    [InlineData("GetInCellParam", "Structural")]
    [InlineData("NotAConditionFunction", "Unknown")]
    public void VerificationLevelsRemainSeparate(
        string function,
        string expected)
    {
        var assessment = SkyrimConditionVerificationCatalog.Assess(function);

        Assert.Equal(expected, assessment.Level.ToString());
        Assert.Equal(function, assessment.FunctionName);
        Assert.Equal(
            expected == "Unknown",
            assessment.StructuralVariants.Count == 0);
    }
}
