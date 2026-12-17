using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimNwMapTests
{
    [Fact]
    public void ObservationIdentityIsScopedToFingerprintAndScannerSemantics()
    {
        var first = SkyrimNwMapIdentity.CreateObservationId(
            "HASH-A", 1, "000001:Skyrim.esm", "scripts/0", 0,
            "skyrimse:quest");
        Assert.Equal(first, SkyrimNwMapIdentity.CreateObservationId(
            "HASH-A", 1, "000001:Skyrim.esm", "scripts/0", 0,
            "skyrimse:quest"));
        Assert.NotEqual(first, SkyrimNwMapIdentity.CreateObservationId(
            "HASH-B", 1, "000001:Skyrim.esm", "scripts/0", 0,
            "skyrimse:quest"));
        Assert.NotEqual(first, SkyrimNwMapIdentity.CreateObservationId(
            "HASH-A", 2, "000001:Skyrim.esm", "scripts/0", 0,
            "skyrimse:quest"));
    }

    [Fact]
    public async Task RoundTripPreservesOneToOneObservationsAndDimensions()
    {
        var observation = new SkyrimPapyrusObservation("obs:1",
            SkyrimPapyrusObservationKind.ScriptAttachment,
            "000001:Skyrim.esm", "Quest", "scripts/0", 0,
            new("MyScript", "skyrimse:myscript", SkyrimNwMapResolutionState.Resolved),
            null, null, null, SkyrimNwMapResolutionState.NotApplicable);
        var duplicateUse = observation with { Id = "obs:2", SourceOrdinal = 1 };
        var relationship = new SkyrimPapyrusRelationship("rel:1",
            SkyrimPapyrusRelationshipKind.RecordAttachesScript,
            observation.Id, duplicateUse.Id, null);
        var dimensions = new SkyrimNwMapCompleteness([
            new("AdapterCoverage", 2, 2, 0, 0, 0,
                SkyrimNwMapDimensionStatus.Complete, []),
            new("CatalogResolutionCoverage", 2, 1, 1, 0, 0,
                SkyrimNwMapDimensionStatus.Partial, ["CATALOG_UNRESOLVED"]),
        ]);
        var source = new SkyrimPapyrusSourceObservation("src:1",
            SkyrimPapyrusEvidenceClass.ObservedSourceCall,
            SkyrimPapyrusSourceObservationKind.Call, "skyrimse:test",
            "Test.psc", "PSC", 0, 1, 1, 0, 4,
            displayExpression: "Stop()", parseStatus: null);
        var document = new SkyrimNwMapDocument(new(2, 2, "SkyrimSE",
            "Skyrim.esm", 10, "HASH", 2, "REF", "CAT", 2, 1,
            "CORPUS", 0, 1),
            [duplicateUse, observation], [relationship], dimensions, [], [source]);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".nwmap");
        try
        {
            await new SkyrimNwMapWriter().WriteAsync(path, document);
            var actual = await new SkyrimNwMapReader().ReadAsync(path);
            Assert.Equal(2, actual.Observations.Count);
            Assert.Equal(["obs:1", "obs:2"], actual.Observations.Select(value => value.Id));
            Assert.Single(actual.SourceObservations);
            Assert.Equal(SkyrimNwMapDimensionStatus.Partial,
                actual.Completeness.Dimensions.Single(value =>
                    value.Name == "CatalogResolutionCoverage").Status);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task SerializationIsDeterministicAndContainsNoKnowledgeBinding()
    {
        var observation = new SkyrimPapyrusObservation("obs:1",
            SkyrimPapyrusObservationKind.ScriptAttachment, "owner", "Quest",
            "scripts/0", 0, null, null, null, null,
            SkyrimNwMapResolutionState.NotApplicable);
        var document = new SkyrimNwMapDocument(new(2, 2, "SkyrimSE",
            "Skyrim.esm", 1, "SOURCE", 2, "REF", "CAT", 1, 0,
            "CORPUS"),
            [observation], [], new([]), []);
        var first = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".nwmap");
        var second = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".nwmap");
        try
        {
            var writer = new SkyrimNwMapWriter();
            await writer.WriteAsync(first, document);
            await writer.WriteAsync(second, document);
            Assert.Equal(await File.ReadAllBytesAsync(first),
                await File.ReadAllBytesAsync(second));
            using var stream = new System.IO.Compression.GZipStream(
                File.OpenRead(first), System.IO.Compression.CompressionMode.Decompress);
            using var reader = new StreamReader(stream);
            var json = await reader.ReadToEndAsync();
            Assert.DoesNotContain("knowledgeLibrary", json,
                StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("knowledgeIdentity", json,
                StringComparison.OrdinalIgnoreCase);
        }
        finally { File.Delete(first); File.Delete(second); }
    }

    [Fact]
    public void ValidatorRejectsDuplicateAndBrokenEndpoints()
    {
        var observation = new SkyrimPapyrusObservation("obs:1",
            SkyrimPapyrusObservationKind.ScriptAttachment, "owner", "Quest",
            "scripts/0", 0, null, null, null, null,
            SkyrimNwMapResolutionState.NotApplicable);
        var document = new SkyrimNwMapDocument(new(1, 1, "SkyrimSE",
            "Skyrim.esm", 1, "HASH", 2, "REF", "CAT", 1, 1),
            [observation], [new("rel:1",
                SkyrimPapyrusRelationshipKind.RecordAttachesScript,
                "missing", null, "owner")], new([]), []);
        Assert.Throws<InvalidDataException>(() => SkyrimNwMapValidator.Validate(document));
    }

    [Fact]
    public void FingerprintValidationNamesTheMismatchedInput()
    {
        var document = new SkyrimNwMapDocument(new(2, 2, "SkyrimSE",
            "Skyrim.esm", 1, "PLUGIN", 2, "REF", "CAT", 0, 0,
            "PSC"), [], [], new([]), []);

        var exception = Assert.Throws<InvalidDataException>(() =>
            SkyrimNwMapValidator.ValidateFingerprints(document,
                "PLUGIN", "REF", "WRONG", "PSC"));

        Assert.Contains("Papyrus catalog", exception.Message);
    }
}
