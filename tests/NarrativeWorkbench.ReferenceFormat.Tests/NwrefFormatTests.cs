using System.IO.Compression;
using System.Text;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.ReferenceFormat.Tests;

public sealed class NwrefFormatTests
{
    [Fact]
    public async Task RoundTripUsesGzipAndPreservesDocument()
    {
        using var temporary = new TemporaryDirectory();
        var path = temporary.PathFor("sample.nwref");
        var document = CreateDocument();

        await new NwrefWriter().WriteAsync(path, document);

        var prefix = await File.ReadAllBytesAsync(path);
        Assert.Equal(0x1F, prefix[0]);
        Assert.Equal(0x8B, prefix[1]);
        var reopened = await new NwrefReader().ReadAsync(path);
        Assert.Equal(document.Header.SourceSha256, reopened.Header.SourceSha256);
        Assert.Equal(2, reopened.Identities.Count);
        Assert.Equal("000001:Example.esm", reopened.Identities[0].SourceIdentity);
    }

    [Fact]
    public void ValidatorRejectsNonDeterministicOrdering()
    {
        var document = CreateDocument();
        var reversed = new NwrefDocument(
            document.Header,
            document.Identities.Reverse().ToArray());

        var exception = Assert.Throws<NwrefValidationException>(
            () => NwrefValidator.Validate(reversed));

        Assert.Contains("deterministic ordinal order", exception.Message);
    }

    [Fact]
    public void ValidatorRejectsDuplicateIdentity()
    {
        var identity = Identity("000001:Example.esm", "Quest");
        var header = Header(2, new Dictionary<string, int> { ["Quest"] = 2 });
        var document = new NwrefDocument(header, [identity, identity]);

        var exception = Assert.Throws<NwrefValidationException>(
            () => NwrefValidator.Validate(document));

        Assert.Contains("Duplicate source identity", exception.Message);
    }

    [Fact]
    public void ValidatorRejectsIdentityFromDifferentSourcePlugin()
    {
        var document = new NwrefDocument(
            Header(1, new Dictionary<string, int> { ["Quest"] = 1 }),
            [
                new NwrefIdentityRecord(
                    "000001:Other.esm",
                    "Other.esm",
                    "Quest",
                    "OtherQuest",
                    null,
                    NwrefLocalizationState.Absent,
                    false),
            ]);

        var exception = Assert.Throws<NwrefValidationException>(() =>
            NwrefValidator.Validate(document));

        Assert.Contains("not the header source plugin", exception.Message);
    }

    [Fact]
    public async Task ReaderRejectsUnsupportedFutureVersion()
    {
        using var temporary = new TemporaryDirectory();
        var path = temporary.PathFor("future.nwref");
        var document = CreateDocument();
        var future = new NwrefDocument(
            new NwrefHeader(
                99,
                document.Header.AdapterIdentifier,
                document.Header.SourcePluginFilename,
                document.Header.SourcePluginModKey,
                document.Header.SourceFileSize,
                document.Header.SourceLastModifiedUtc,
                document.Header.SourceSha256,
                document.Header.CacheCreatedUtc,
                document.Header.TotalIdentityRecordCount,
                document.Header.RecordCountsByType),
            document.Identities);
        await WriteUncheckedAsync(path, future);

        var exception =
            await Assert.ThrowsAsync<NwrefUnsupportedVersionException>(
            () => new NwrefReader().ReadAsync(path));

        Assert.Contains("Unsupported NWREF format version 99", exception.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReaderReportsCorruptOrTruncatedPayload(bool truncatedGzip)
    {
        using var temporary = new TemporaryDirectory();
        var path = temporary.PathFor("broken.nwref");
        await File.WriteAllBytesAsync(
            path,
            truncatedGzip
                ? [0x1F, 0x8B, 0x08, 0x00]
                : Encoding.UTF8.GetBytes("not a gzip stream"));

        var exception = await Assert.ThrowsAsync<NwrefReadException>(
            () => new NwrefReader().ReadAsync(path));

        Assert.Contains(Path.GetFullPath(path), exception.Message);
    }

    [Fact]
    public async Task FingerprintUsesFileMetadataAndSha256()
    {
        using var temporary = new TemporaryDirectory();
        var path = temporary.PathFor("source.esp");
        await File.WriteAllTextAsync(path, "abc", Encoding.ASCII);

        var fingerprint =
            await NwrefSourceFingerprinter.CalculateAsync(path);

        Assert.Equal(3, fingerprint.FileSize);
        Assert.Equal(
            "BA7816BF8F01CFEA414140DE5DAE2223"
            + "B00361A396177A9CB410FF61F20015AD",
            fingerprint.Sha256);
        Assert.Equal(TimeSpan.Zero, fingerprint.LastModifiedUtc.Offset);
    }

    [Fact]
    public async Task ActorIndexRoundTripPreservesDeterministicLinks()
    {
        using var temporary = new TemporaryDirectory();
        var path = temporary.PathFor("actors.nwref");
        var identities = new[]
        {
            Identity("000001:Example.esm", "Npc"),
            Identity("000002:Example.esm", "PlacedNpc"),
        };
        var actors = new[]
        {
            Actor("000001:Example.esm", NwrefActorRecordKind.ActorBase),
            Actor(
                "000002:Example.esm",
                NwrefActorRecordKind.PlacedReference,
                "000001:Example.esm"),
        };
        var document = new NwrefDocument(
            new NwrefHeader(
                NwrefFormatVersion.ActorIndex,
                "bethesda.skyrimse",
                "Example.esm",
                "Example.esm",
                123,
                DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
                new string('A', 64),
                DateTimeOffset.Parse("2026-01-02T00:00:00Z"),
                2,
                new Dictionary<string, int>
                {
                    ["Npc"] = 1,
                    ["PlacedNpc"] = 1,
                },
                2,
                new Dictionary<string, int>
                {
                    [nameof(NwrefActorRecordKind.ActorBase)] = 1,
                    [nameof(NwrefActorRecordKind.PlacedReference)] = 1,
                },
                ["Skyrim.esm"]),
            identities,
            actors);

        await new NwrefWriter().WriteAsync(path, document);
        var reopened = await new NwrefReader().ReadAsync(path);

        Assert.Equal(2, reopened.ActorRecords.Count);
        Assert.Equal(
            "000001:Example.esm",
            reopened.ActorRecords[1].ActorBaseIdentity);
        Assert.Equal(["Skyrim.esm"], reopened.Header.DeclaredMasters);
    }

    [Fact]
    public void ValidatorRejectsDuplicateActorIdentity()
    {
        var actor = Actor(
            "000001:Example.esm",
            NwrefActorRecordKind.ActorBase);
        var document = ActorDocument([actor, actor]);

        var exception = Assert.Throws<NwrefValidationException>(
            () => NwrefValidator.Validate(document));

        Assert.Contains("Duplicate actor metadata", exception.Message);
    }

    [Fact]
    public async Task VersionOneRemainsReadableButCannotBeWritten()
    {
        using var temporary = new TemporaryDirectory();
        var path = temporary.PathFor("legacy.nwref");
        var current = CreateDocument();
        var legacy = new NwrefDocument(
            new NwrefHeader(
                NwrefFormatVersion.IdentityOnly,
                current.Header.AdapterIdentifier,
                current.Header.SourcePluginFilename,
                current.Header.SourcePluginModKey,
                current.Header.SourceFileSize,
                current.Header.SourceLastModifiedUtc,
                current.Header.SourceSha256,
                current.Header.CacheCreatedUtc,
                current.Header.TotalIdentityRecordCount,
                current.Header.RecordCountsByType),
            current.Identities);
        await WriteUncheckedAsync(path, legacy);

        var reopened = await new NwrefReader().ReadAsync(path);
        Assert.Equal(NwrefFormatVersion.IdentityOnly, reopened.Header.FormatVersion);
        await Assert.ThrowsAsync<NwrefUnsupportedVersionException>(
            () => new NwrefWriter().WriteAsync(
                temporary.PathFor("rewrite.nwref"),
                legacy));
    }

    private static NwrefDocument CreateDocument()
    {
        return new NwrefDocument(
            Header(
                2,
                new Dictionary<string, int>
                {
                    ["Quest"] = 1,
                    ["Weapon"] = 1,
                }),
            [
                Identity("000001:Example.esm", "Quest"),
                Identity("000002:Example.esm", "Weapon"),
            ]);
    }

    private static NwrefHeader Header(
        int count,
        IReadOnlyDictionary<string, int> counts)
    {
        return new NwrefHeader(
            NwrefFormatVersion.Current,
            "bethesda.skyrimse",
            "Example.esm",
            "Example.esm",
            123,
            DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
            new string('A', 64),
            DateTimeOffset.Parse("2026-01-02T00:00:00Z"),
            count,
            counts);
    }

    private static NwrefIdentityRecord Identity(
        string sourceIdentity,
        string type)
    {
        return new NwrefIdentityRecord(
            sourceIdentity,
            "Example.esm",
            type,
            "EditorId",
            "Display Name",
            NwrefLocalizationState.Resolved,
            false);
    }

    private static NwrefActorRecord Actor(
        string sourceIdentity,
        NwrefActorRecordKind kind,
        string? actorBaseIdentity = null) => new(
            sourceIdentity,
            "Example.esm",
            kind,
            "ActorEditorId",
            "Actor Name",
            NwrefLocalizationState.Resolved,
            actorBaseIdentity: actorBaseIdentity);

    private static NwrefDocument ActorDocument(
        IReadOnlyList<NwrefActorRecord> actors)
    {
        var identity = Identity("000001:Example.esm", "Npc");
        return new NwrefDocument(
            new NwrefHeader(
                NwrefFormatVersion.ActorIndex,
                "bethesda.skyrimse",
                "Example.esm",
                "Example.esm",
                123,
                DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
                new string('A', 64),
                DateTimeOffset.Parse("2026-01-02T00:00:00Z"),
                1,
                new Dictionary<string, int> { ["Npc"] = 1 },
                actors.Count,
                actors.GroupBy(value => value.Kind.ToString()).ToDictionary(
                    group => group.Key,
                    group => group.Count())),
            [identity],
            actors);
    }

    private static async Task WriteUncheckedAsync(
        string path,
        NwrefDocument document)
    {
        await using var file = File.Create(path);
        await using var gzip = new GZipStream(
            file,
            CompressionLevel.SmallestSize);
        await System.Text.Json.JsonSerializer.SerializeAsync(
            gzip,
            document,
            new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy =
                    System.Text.Json.JsonNamingPolicy.CamelCase,
                Converters =
                {
                    new System.Text.Json.Serialization.JsonStringEnumConverter(),
                },
            });
    }
}

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        DirectoryPath = Path.Combine(
            Path.GetTempPath(),
            "NarrativeWorkbench.Tests",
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
