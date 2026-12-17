using NarrativeWorkbench.ReferenceBuilder;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.ReferenceBuilder.Tests;

public sealed class ReferenceBuildServiceTests
{
    [Fact]
    public async Task BuildSortsWritesReopensAndCommitsCache()
    {
        using var temporary = new TemporaryDirectory();
        var source = temporary.PathFor("Example.esp");
        var output = temporary.PathFor("Example.esp.nwref");
        await File.WriteAllTextAsync(source, "test plugin bytes");
        var scanner = new FakeScanner(
            [
                Identity("000002:Example.esp"),
                Identity("000001:Example.esp"),
            ]);
        var service = new ReferenceBuildService(
            scanner,
            new NwrefWriter(),
            new NwrefReader());

        var result = await service.BuildAsync(
            new ReferenceBuildRequest(source, output));

        Assert.True(File.Exists(output));
        Assert.Equal(2, result.IdentityCount);
        var reopened = await new NwrefReader().ReadAsync(output);
        Assert.Equal(
            ["000001:Example.esp", "000002:Example.esp"],
            reopened.Identities.Select(record => record.SourceIdentity));
        Assert.Empty(Directory.GetFiles(
            temporary.DirectoryPath,
            "*.tmp",
            SearchOption.TopDirectoryOnly));
    }

    [Fact]
    public async Task CancellationLeavesExistingOutputUntouched()
    {
        using var temporary = new TemporaryDirectory();
        var source = temporary.PathFor("Example.esm");
        var output = temporary.PathFor("Example.nwref");
        await File.WriteAllTextAsync(source, "source");
        await File.WriteAllTextAsync(output, "existing");
        var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var service = new ReferenceBuildService(
            new FakeScanner([]),
            new NwrefWriter(),
            new NwrefReader());

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => service.BuildAsync(
                new ReferenceBuildRequest(source, output),
                cancellationToken: cancellation.Token));

        Assert.Equal("existing", await File.ReadAllTextAsync(output));
        Assert.Empty(Directory.GetFiles(
            temporary.DirectoryPath,
            "*.tmp",
            SearchOption.TopDirectoryOnly));
    }

    [Theory]
    [InlineData(true, "Name", NwrefLocalizationState.Resolved)]
    [InlineData(true, null, NwrefLocalizationState.Unresolved)]
    [InlineData(false, null, NwrefLocalizationState.Absent)]
    public void IdentityMapperPreservesLocalizationState(
        bool hasNameField,
        string? name,
        NwrefLocalizationState expected)
    {
        var mapped = SkyrimIdentityMapper.Map(new SkyrimIdentitySource(
            "000001:Example.esl",
            "Example.esl",
            "Quest",
            "Editor",
            hasNameField,
            name,
            false));

        Assert.Equal(expected, mapped.LocalizationState);
        Assert.Equal(name, mapped.DisplayName);
    }

    [Fact]
    public void ActorMapperPreservesExplicitMetadataWithoutInferringPlacement()
    {
        var mapped = SkyrimActorMetadataMapper.Map(
            new SkyrimActorMetadataSource(
                "000007:Skyrim.esm",
                "Skyrim.esm",
                NwrefActorRecordKind.ActorBase,
                "Player",
                "Player",
                NwrefLocalizationState.Resolved,
                IsPlayer: true,
                IsUnique: true,
                Sex: NwrefActorSex.Female,
                IsEssential: true,
                RaceIdentity: "000019:Skyrim.esm",
                VoiceTypeIdentity: "00002A:Skyrim.esm"));

        Assert.True(mapped.IsPlayer);
        Assert.Equal(
            NwrefActorUniquenessState.UniqueConfirmed,
            mapped.UniquenessState);
        Assert.Null(mapped.ActorBaseIdentity);
        Assert.Null(mapped.IsPersistent);
        Assert.Equal("000019:Skyrim.esm", mapped.RaceIdentity);
    }

    [Fact]
    public void ActorMapperPreservesExplicitPlacedReferenceLink()
    {
        var mapped = SkyrimActorMetadataMapper.Map(
            new SkyrimActorMetadataSource(
                "000014:Skyrim.esm",
                "Skyrim.esm",
                NwrefActorRecordKind.PlacedReference,
                ActorBaseIdentity: "000007:Skyrim.esm",
                IsPersistent: true));

        Assert.Equal(
            "000007:Skyrim.esm",
            mapped.ActorBaseIdentity);
        Assert.True(mapped.IsPersistent);
        Assert.Equal(
            NwrefActorUniquenessState.Unknown,
            mapped.UniquenessState);
    }

    [Fact]
    public async Task InvalidSourceExtensionFailsBeforeScanner()
    {
        using var temporary = new TemporaryDirectory();
        var source = temporary.PathFor("Example.txt");
        await File.WriteAllTextAsync(source, "not a plugin");
        var service = new ReferenceBuildService(
            new FakeScanner([]),
            new NwrefWriter(),
            new NwrefReader());

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.BuildAsync(new ReferenceBuildRequest(
                source,
                temporary.PathFor("Example.nwref"))));

        Assert.Contains(".esm, .esp, or .esl", exception.Message);
    }

    private static NwrefIdentityRecord Identity(string sourceIdentity)
    {
        return new NwrefIdentityRecord(
            sourceIdentity,
            "Example.esp",
            "Quest",
            "Editor",
            null,
            NwrefLocalizationState.Absent,
            false);
    }

    private sealed class FakeScanner(
        IReadOnlyList<NwrefIdentityRecord> identities)
        : IReferenceIdentityScanner
    {
        public Task<ReferenceIdentityScanResult> ScanAsync(
            string sourcePluginPath,
            IProgress<ReferenceBuildProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new ReferenceIdentityScanResult(
                Path.GetFileName(sourcePluginPath),
                identities,
                [],
                [],
                []));
        }
    }
}

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        DirectoryPath = Path.Combine(
            Path.GetTempPath(),
            "NarrativeWorkbench.Builder.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);
    }

    public string DirectoryPath { get; }

    public string PathFor(string filename) =>
        Path.Combine(DirectoryPath, filename);

    public void Dispose()
    {
        if (Directory.Exists(DirectoryPath))
        {
            Directory.Delete(DirectoryPath, recursive: true);
        }
    }
}
