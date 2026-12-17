using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.ReferenceFormat.Tests;

public sealed class ReferenceLibraryTests
{
    [Fact]
    public void DefaultPathUsesApplicationDirectoryNotCurrentDirectory()
    {
        using var temporary = new TemporaryDirectory();
        var applicationDirectory = temporary.PathFor("app");
        var resolver = new ReferenceLibraryPathResolver(
            applicationDirectoryProvider: () => applicationDirectory);

        var path = resolver.ResolvePath();

        Assert.Equal(
            Path.Combine(applicationDirectory, "reflib"),
            path);
    }

    [Fact]
    public async Task MissingLibraryIsCreatedAndLoadsEmpty()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("missing");
        var library = Library(libraryPath);

        var result = await library.RefreshAsync();

        Assert.True(Directory.Exists(libraryPath));
        Assert.Empty(result.Entries);
        Assert.Equal(0, result.TotalIdentityCount);
    }

    [Fact]
    public async Task DiscoveryIndexesPluginAndIdentity()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        Directory.CreateDirectory(libraryPath);
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Skyrim.esm.nwref"),
            "Skyrim.esm",
            [Identity("000001:Skyrim.esm", "NPC_Brynjolf", "Brynjolf")]);
        var library = Library(libraryPath);

        var result = await library.RefreshAsync();
        var resolver = library.CreateResolver(["skyrim.ESM"]);

        Assert.Single(result.Entries);
        Assert.Equal(
            ReferenceLibraryCacheStatus.SourceUnavailable,
            result.Entries[0].Status);
        Assert.True(resolver.HasPlugin("SKYRIM.esm"));
        Assert.True(
            resolver.TryResolve(
                "000001:skyrim.esm",
                out var resolved));
        Assert.Equal("Brynjolf", resolved.HumanReadableLabel);
        Assert.Contains("Npc / NPC_Brynjolf", resolved.TechnicalLabel);
        Assert.Equal(
            "[Unresolved 00FFFF:Skyrim.esm]",
            resolver.ResolveDisplayLabel("00FFFF:Skyrim.esm"));
    }

    [Fact]
    public async Task DuplicateSourcePluginCachesAreExcluded()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        Directory.CreateDirectory(libraryPath);
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Skyrim.esm.nwref"),
            "Skyrim.esm",
            [Identity("000001:Skyrim.esm")]);
        await WriteCacheAsync(
            Path.Combine(libraryPath, "copy.nwref"),
            "Skyrim.esm",
            [Identity("000002:Skyrim.esm")]);
        var library = Library(libraryPath);

        var result = await library.RefreshAsync();

        Assert.All(
            result.Entries,
            entry => Assert.Equal(
                ReferenceLibraryCacheStatus.Duplicate,
                entry.Status));
        Assert.False(library.CreateResolver().HasPlugin("Skyrim.esm"));
    }

    [Fact]
    public async Task CorruptAndUnsupportedCachesProduceDiagnostics()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        Directory.CreateDirectory(libraryPath);
        await File.WriteAllTextAsync(
            Path.Combine(libraryPath, "Broken.esm.nwref"),
            "not gzip");
        await WriteFutureCacheAsync(
            Path.Combine(libraryPath, "Future.esm.nwref"));
        var library = Library(libraryPath);

        var result = await library.RefreshAsync();

        Assert.Contains(
            result.Entries,
            entry => entry.Status
                == ReferenceLibraryCacheStatus.Corrupt);
        Assert.Contains(
            result.Entries,
            entry => entry.Status
                == ReferenceLibraryCacheStatus.UnsupportedVersion);
        Assert.All(
            result.Entries,
            entry => Assert.NotEmpty(entry.Diagnostics));
    }

    [Fact]
    public async Task SourceSizeMismatchMarksCacheChanged()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        var dataPath = temporary.PathFor("Data");
        Directory.CreateDirectory(libraryPath);
        Directory.CreateDirectory(dataPath);
        await File.WriteAllTextAsync(
            Path.Combine(dataPath, "Skyrim.esm"),
            "actual source bytes");
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Skyrim.esm.nwref"),
            "Skyrim.esm",
            [Identity("000001:Skyrim.esm")],
            sourceFileSize: 1);
        var library = Library(libraryPath);

        var result = await library.RefreshAsync(dataPath);

        Assert.Equal(
            ReferenceLibraryCacheStatus.SourceChanged,
            Assert.Single(result.Entries).Status);
        Assert.False(library.CreateResolver().HasPlugin("Skyrim.esm"));
    }

    [Fact]
    public async Task ValidCacheRemainsUsableWhenAnotherCacheFails()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        Directory.CreateDirectory(libraryPath);
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Update.esm.nwref"),
            "Update.esm",
            [Identity("000010:Update.esm")]);
        await File.WriteAllTextAsync(
            Path.Combine(libraryPath, "Broken.esm.nwref"),
            "broken");
        var library = Library(libraryPath);

        var result = await library.RefreshAsync();

        Assert.Equal(2, result.Entries.Count);
        Assert.True(library.CreateResolver().HasPlugin("Update.esm"));
        Assert.True(
            library.CreateResolver().TryResolve(
                "000010:Update.esm",
                out _));
    }

    [Fact]
    public async Task ScopedRefreshDoesNotReadUnrelatedCaches()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        Directory.CreateDirectory(libraryPath);
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Skyrim.esm.nwref"),
            "Skyrim.esm",
            [Identity("000001:Skyrim.esm")]);
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Unrelated.esm.nwref"),
            "Unrelated.esm",
            [Identity("000001:Unrelated.esm")]);
        var library = Library(libraryPath);

        var result = await library.RefreshSelectedAsync(["Skyrim.esm"]);

        Assert.Equal(
            "Skyrim.esm",
            Assert.Single(result.Entries).SourcePluginName);
        Assert.False(library.CreateResolver().HasPlugin("Unrelated.esm"));
    }

    [Fact]
    public async Task OlderConcurrentRefreshCannotReplaceNewerCurrentResult()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        Directory.CreateDirectory(libraryPath);
        var slowPath = Path.Combine(libraryPath, "A-Slow.esm.nwref");
        var fastPath = Path.Combine(libraryPath, "Fast.esm.nwref");
        await File.WriteAllBytesAsync(slowPath, [0]);
        await File.WriteAllBytesAsync(fastPath, [0]);
        var reader = new DelayedReader(
            new Dictionary<string, NwrefDocument>(StringComparer.OrdinalIgnoreCase)
            {
                [slowPath] = Document("A-Slow.esm"),
                [fastPath] = Document("Fast.esm"),
            },
            slowPath);
        var library = new ReferenceLibrary(
            new ReferenceLibraryPathResolver(libraryPath),
            reader);

        var older = library.RefreshAsync();
        await reader.SlowReadStarted.Task;
        var newer = library.RefreshSelectedAsync(["Fast.esm"]);
        await newer;
        reader.ReleaseSlowRead();
        await older;

        Assert.Equal(
            "Fast.esm",
            Assert.Single(library.Current!.Entries).SourcePluginName);
    }

    [Fact]
    public async Task DetailedResolutionDistinguishesAllCoreOutcomes()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        Directory.CreateDirectory(libraryPath);
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Skyrim.esm.nwref"),
            "Skyrim.esm",
            [Identity("000001:Skyrim.esm")]);
        var library = Library(libraryPath);
        await library.RefreshSelectedAsync(["Skyrim.esm"]);
        var resolver = Assert.IsAssignableFrom<IDetailedIdentityResolver>(
            library.CreateResolver());

        Assert.Equal(
            IdentityResolutionState.Absent,
            resolver.Resolve("Null").State);
        Assert.Equal(
            IdentityResolutionState.InvalidIdentity,
            resolver.Resolve("not-an-identity").State);
        Assert.Equal(
            IdentityResolutionState.Resolved,
            resolver.Resolve("000001:Skyrim.esm").State);
        Assert.Equal(
            IdentityResolutionState.UnresolvedIdentity,
            resolver.Resolve("000002:Skyrim.esm").State);
        Assert.Equal(
            IdentityResolutionState.MissingReferenceContext,
            resolver.Resolve("000001:Missing.esm").State);
    }

    [Fact]
    public async Task PlacedActorResolutionUsesProvenActorBaseName()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        Directory.CreateDirectory(libraryPath);
        var actorBase = Identity(
            "000100:Skyrim.esm",
            "NamedActor",
            "Named Actor");
        var placedActor = new NwrefIdentityRecord(
            "000200:Skyrim.esm",
            "Skyrim.esm",
            "PlacedNpc",
            null,
            null,
            NwrefLocalizationState.Absent,
            false);
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Skyrim.esm.nwref"),
            "Skyrim.esm",
            [actorBase, placedActor],
            actorRecords:
            [
                new NwrefActorRecord(
                    actorBase.SourceIdentity,
                    "Skyrim.esm",
                    NwrefActorRecordKind.ActorBase,
                    actorBase.EditorId,
                    actorBase.DisplayName),
                new NwrefActorRecord(
                    placedActor.SourceIdentity,
                    "Skyrim.esm",
                    NwrefActorRecordKind.PlacedReference,
                    actorBaseIdentity: actorBase.SourceIdentity),
            ]);
        var library = Library(libraryPath);
        await library.RefreshSelectedAsync(["Skyrim.esm"]);

        var resolved = Assert.IsAssignableFrom<IDetailedIdentityResolver>(
                library.CreateResolver())
            .Resolve(placedActor.SourceIdentity);

        Assert.Equal(IdentityResolutionState.Resolved, resolved.State);
        Assert.Equal("Named Actor", resolved.Identity!.HumanReadableLabel);
        Assert.Equal(placedActor.SourceIdentity, resolved.Identity.RawIdentity);
        Assert.Equal(actorBase, resolved.Identity.ActorBaseIdentity);
        Assert.Contains("actor base", resolved.Identity.TechnicalLabel);
    }

    [Fact]
    public async Task ReferenceContextReportsMissingRequiredCachePrecisely()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        var dataPath = temporary.PathFor("Data");
        Directory.CreateDirectory(dataPath);
        var library = Library(libraryPath);
        var profile = new GameReferenceProfile(
            "bethesda.skyrim.se",
            "Skyrim Special Edition",
            dataPath,
            libraryPath,
            ["Skyrim.esm"]);

        var context = await new ReferenceContextService(library)
            .EvaluateAsync(
                profile,
                "Example.esp",
                ["Skyrim.esm"],
                includeSelectedPlugin: false);

        Assert.Equal(
            ReferenceContextState.MissingRequiredCache,
            context.State);
        var requirement = Assert.Single(context.Requirements);
        Assert.Equal(ReferenceRequirementStatus.Missing, requirement.Status);
        Assert.Contains("Skyrim.esm.nwref is missing", requirement.Diagnostic);
    }

    [Fact]
    public async Task ReferenceContextIsReadyForMatchingRequiredCache()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        var dataPath = temporary.PathFor("Data");
        Directory.CreateDirectory(libraryPath);
        Directory.CreateDirectory(dataPath);
        var sourcePath = Path.Combine(dataPath, "Skyrim.esm");
        await File.WriteAllTextAsync(sourcePath, "master bytes");
        var fingerprint = await NwrefSourceFingerprinter.CalculateAsync(
            sourcePath);
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Skyrim.esm.nwref"),
            "Skyrim.esm",
            [Identity("000001:Skyrim.esm")],
            fingerprint.FileSize,
            fingerprint.LastModifiedUtc,
            fingerprint.Sha256);
        var profile = new GameReferenceProfile(
            "bethesda.skyrimse",
            "Skyrim Special Edition",
            dataPath,
            libraryPath,
            ["Skyrim.esm"]);

        var context = await new ReferenceContextService(Library(libraryPath))
            .EvaluateAsync(
                profile,
                null,
                ["Skyrim.esm"],
                includeSelectedPlugin: false);

        Assert.Equal(ReferenceContextState.Ready, context.State);
        Assert.Equal(
            ReferenceRequirementStatus.Valid,
            Assert.Single(context.Requirements).Status);
    }

    [Fact]
    public async Task StaleRequiredCacheIsNotUsedSilently()
    {
        using var temporary = new TemporaryDirectory();
        var libraryPath = temporary.PathFor("reflib");
        var dataPath = temporary.PathFor("Data");
        Directory.CreateDirectory(libraryPath);
        Directory.CreateDirectory(dataPath);
        await File.WriteAllTextAsync(
            Path.Combine(dataPath, "Skyrim.esm"),
            "different source bytes");
        await WriteCacheAsync(
            Path.Combine(libraryPath, "Skyrim.esm.nwref"),
            "Skyrim.esm",
            [Identity("000001:Skyrim.esm")],
            sourceFileSize: 1);
        var profile = new GameReferenceProfile(
            "bethesda.skyrimse",
            "Skyrim Special Edition",
            dataPath,
            libraryPath,
            ["Skyrim.esm"]);

        var context = await new ReferenceContextService(Library(libraryPath))
            .EvaluateAsync(
                profile,
                null,
                ["Skyrim.esm"],
                includeSelectedPlugin: false);

        Assert.Equal(ReferenceContextState.StaleCache, context.State);
        Assert.Equal(
            ReferenceRequirementStatus.Stale,
            Assert.Single(context.Requirements).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Null")]
    [InlineData(" null ")]
    public void SerializedNullIdentitiesAreAbsent(string? value)
    {
        Assert.True(SerializedSourceIdentity.IsAbsent(value));
        Assert.False(SerializedSourceIdentity.TryGetSourcePlugin(
            value,
            out _));
    }

    [Theory]
    [InlineData("000014:Skyrim.esm", true)]
    [InlineData("XYZ:Skyrim.esm", false)]
    [InlineData("000014:Skyrim.txt", false)]
    [InlineData("Skyrim.esm", false)]
    public void SerializedIdentityValidationIsDeterministic(
        string value,
        bool expected)
    {
        Assert.Equal(
            expected,
            SerializedSourceIdentity.TryGetSourcePlugin(value, out _));
    }

    private static ReferenceLibrary Library(string path) =>
        new(new ReferenceLibraryPathResolver(path));

    private static async Task WriteCacheAsync(
        string path,
        string plugin,
        IReadOnlyList<NwrefIdentityRecord> identities,
        long sourceFileSize = 100,
        DateTimeOffset? sourceLastModifiedUtc = null,
        string? sourceSha256 = null,
        IReadOnlyList<NwrefActorRecord>? actorRecords = null)
    {
        var counts = identities
            .GroupBy(identity => identity.RecordType)
            .ToDictionary(group => group.Key, group => group.Count());
        var actors = actorRecords ?? [];
        var actorCounts = actors
            .GroupBy(actor => actor.Kind.ToString())
            .ToDictionary(group => group.Key, group => group.Count());
        var document = new NwrefDocument(
            new NwrefHeader(
                NwrefFormatVersion.Current,
                "bethesda.skyrimse",
                plugin,
                plugin,
                sourceFileSize,
                sourceLastModifiedUtc
                    ?? DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
                sourceSha256 ?? new string('A', 64),
                DateTimeOffset.Parse("2026-01-02T00:00:00Z"),
                identities.Count,
                counts,
                actors.Count,
                actorCounts),
            identities.OrderBy(identity => identity.SourceIdentity).ToArray(),
            actors.OrderBy(actor => actor.SourceIdentity).ToArray());
        await new NwrefWriter().WriteAsync(path, document);
    }

    private static NwrefIdentityRecord Identity(
        string sourceIdentity,
        string? editorId = "Editor",
        string? displayName = null) =>
        new(
            sourceIdentity,
            sourceIdentity.Split(':')[1],
            "Npc",
            editorId,
            displayName,
            displayName is null
                ? NwrefLocalizationState.Absent
                : NwrefLocalizationState.Resolved,
            false);

    private static NwrefDocument Document(string plugin) =>
        new(
            new NwrefHeader(
                NwrefFormatVersion.Current,
                "bethesda.skyrimse",
                plugin,
                plugin,
                1,
                DateTimeOffset.UnixEpoch,
                new string('A', 64),
                DateTimeOffset.UnixEpoch,
                1,
                new Dictionary<string, int> { ["Npc"] = 1 }),
            [Identity($"000001:{plugin}")]);

    private sealed class DelayedReader(
        IReadOnlyDictionary<string, NwrefDocument> documents,
        string slowPath) : INwrefReader
    {
        private readonly TaskCompletionSource _release = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource SlowReadStarted { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<NwrefDocument> ReadAsync(
            string path,
            CancellationToken cancellationToken = default)
        {
            if (string.Equals(path, slowPath, StringComparison.OrdinalIgnoreCase))
            {
                SlowReadStarted.TrySetResult();
                await _release.Task.WaitAsync(cancellationToken);
            }

            return documents[path];
        }

        public void ReleaseSlowRead() => _release.TrySetResult();
    }

    private static async Task WriteFutureCacheAsync(string path)
    {
        var document = new NwrefDocument(
            new NwrefHeader(
                99,
                "bethesda.skyrimse",
                "Future.esm",
                "Future.esm",
                1,
                DateTimeOffset.UtcNow,
                new string('B', 64),
                DateTimeOffset.UtcNow,
                0,
                new Dictionary<string, int>()),
            []);
        await using var file = File.Create(path);
        await using var gzip = new GZipStream(
            file,
            CompressionLevel.SmallestSize);
        await JsonSerializer.SerializeAsync(
            gzip,
            document,
            new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                Converters = { new JsonStringEnumConverter() },
            });
    }
}
