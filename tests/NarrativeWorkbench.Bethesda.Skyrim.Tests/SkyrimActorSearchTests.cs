using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimActorSearchTests
{
    [Fact]
    public async Task LoadsOnlySelectedPluginAndDeclaredMasters()
    {
        using var temporary = new ActorCacheDirectory();
        await temporary.WriteAsync("Selected.esp", [
            Base("000001:Selected.esp", "Cayne", unique: true),
        ]);
        await temporary.WriteAsync("Master.esm", [
            Base("000002:Master.esm", "Brynjolf"),
        ]);
        await temporary.WriteAsync("Unrelated.esm", [
            Base("000003:Unrelated.esm", "Ignored"),
        ]);

        var result = await new SkyrimNwrefActorSearchService().LoadAsync(
            temporary.DirectoryPath,
            "Selected.esp",
            ["Master.esm"]);

        Assert.Contains(result.Index.Records, value => value.DisplayName == "Cayne");
        Assert.Contains(result.Index.Records, value => value.DisplayName == "Brynjolf");
        Assert.DoesNotContain(result.Index.Records, value => value.DisplayName == "Ignored");
        Assert.Contains(result.Index.Records, value => value.IsPlayer);
    }

    [Fact]
    public async Task UsesLiveSelectedPluginActorsWithoutASelectedPluginCache()
    {
        using var temporary = new ActorCacheDirectory();
        await temporary.WriteAsync("Master.esm", [
            Base("000002:Master.esm", "Master Actor"),
        ]);
        var selectedActor = Base(
            "000001:Selected.esp",
            "Current Plugin Actor",
            unique: true);
        var selectedIdentity = new NwrefIdentityRecord(
            selectedActor.SourceIdentity,
            selectedActor.SourcePluginName,
            "Npc",
            selectedActor.EditorId,
            selectedActor.DisplayName,
            selectedActor.LocalizationState,
            selectedActor.IsDeleted);

        var result = await new SkyrimNwrefActorSearchService().LoadAsync(
            temporary.DirectoryPath,
            "Selected.esp",
            ["Master.esm"],
            selectedPluginActorRecords: [selectedActor],
            selectedPluginActorIdentities: [selectedIdentity]);

        var current = Assert.Single(result.Index.Records, value =>
            value.DisplayName == "Current Plugin Actor");
        Assert.Equal(
            SkyrimActorSourceScope.SelectedPlugin,
            current.SourceScope);
        Assert.Contains("Selected.esp", result.LoadedPlugins);
        Assert.DoesNotContain(result.Diagnostics, value =>
            value.Message.Contains(
                "No NWREF actor cache was found for selected plugin",
                StringComparison.Ordinal));
        Assert.Contains(result.Index.Records, value =>
            value.DisplayName == "Master Actor");
    }

    [Fact]
    public async Task SearchFiltersAndRanksActorMetadataDeterministically()
    {
        using var temporary = new ActorCacheDirectory();
        await temporary.WriteAsync("Selected.esp", [
            Base("000001:Selected.esp", "Cayne", unique: true,
                race: "000010:Selected.esp", voice: "000020:Selected.esp"),
            Base("000002:Selected.esp", "Cayne Support"),
        ]);
        var result = await new SkyrimNwrefActorSearchService().LoadAsync(
            temporary.DirectoryPath,
            "Selected.esp",
            []);

        var matches = result.Index.Search(new SkyrimActorSearchQuery(
            "Cayne",
            UniqueOnly: true,
            Race: "000010",
            VoiceType: "000020"));

        var match = Assert.Single(matches);
        Assert.Equal("Cayne", match.DisplayName);
        Assert.Equal(SkyrimActorSelectionKind.ActorBaseIdentity,
            match.ToSelection().Kind);
    }

    [Theory]
    [InlineData("Cayne")]
    [InlineData("CayneEditorId")]
    [InlineData("000001:Selected.esp")]
    [InlineData("Selected.esp")]
    public async Task FreeTextSearchCoversIdentityFields(string search)
    {
        using var temporary = new ActorCacheDirectory();
        await temporary.WriteAsync("Selected.esp", [
            Base("000001:Selected.esp", "Cayne", unique: true),
        ]);
        var result = await new SkyrimNwrefActorSearchService().LoadAsync(
            temporary.DirectoryPath,
            "Selected.esp",
            []);

        Assert.Contains(result.Index.Search(
            new SkyrimActorSearchQuery(search)), value =>
                value.SourceIdentity == "000001:Selected.esp");
    }

    [Fact]
    public async Task ExplicitReferencesAreLinkedWithoutSelectingAPrimary()
    {
        using var temporary = new ActorCacheDirectory();
        await temporary.WriteAsync("Selected.esp", [
            Base("000001:Selected.esp", "Actor"),
            Reference("000010:Selected.esp", "000001:Selected.esp"),
            Reference("000011:Selected.esp", "000001:Selected.esp"),
            Reference("000012:Selected.esp", null),
        ]);
        var result = await new SkyrimNwrefActorSearchService().LoadAsync(
            temporary.DirectoryPath,
            "Selected.esp",
            []);

        var actor = result.Index.Records.Single(value =>
            value.SourceIdentity == "000001:Selected.esp");
        var unresolved = result.Index.Records.Single(value =>
            value.SourceIdentity == "000012:Selected.esp");
        Assert.Equal(2, actor.PlacedReferenceCount);
        Assert.True(actor.RequiresReferenceChoice);
        Assert.False(actor.IsUniqueConfirmed);
        Assert.Equal(SkyrimActorRepresentation.Unresolved, unresolved.Representation);
        Assert.Equal(SkyrimActorSelectionKind.UnresolvedIdentity,
            unresolved.ToSelection().Kind);
        var placed = result.Index.Records.Single(value =>
            value.SourceIdentity == "000010:Selected.esp");
        var selection = placed.ToSelection();
        Assert.Equal(
            SkyrimActorSelectionKind.PlacedReferenceIdentity,
            selection.Kind);
        Assert.Equal("000001:Selected.esp", selection.ActorBaseIdentity);
    }

    [Fact]
    public void LargeInMemoryIndexRemainsDeterministicAndQueryable()
    {
        var records = Enumerable.Range(0, 10_000)
            .Select(index =>
            {
                var identity = $"{index:X6}:Large.esm";
                var actor = Base(identity, $"Actor {index:D5}");
                return new SkyrimActorSearchRecord(
                    actor,
                    SkyrimActorSourceScope.DeclaredMaster,
                    SkyrimActorRepresentation.ExternalIdentity,
                    actor.DisplayName!,
                    null,
                    null,
                    []);
            });
        var index = new SkyrimActorSearchIndex(records);

        var match = Assert.Single(index.Search(
            new SkyrimActorSearchQuery("Actor 09999")));
        Assert.Equal("00270F:Large.esm", match.SourceIdentity);
        Assert.Equal(10_000, index.Search().Count);
    }

    [Fact]
    public async Task ReportsMissingMasterAndHonorsCancellation()
    {
        using var temporary = new ActorCacheDirectory();
        await temporary.WriteAsync("Selected.esp", []);
        var service = new SkyrimNwrefActorSearchService();
        var result = await service.LoadAsync(
            temporary.DirectoryPath,
            "Selected.esp",
            ["Missing.esm"]);
        Assert.Contains(result.Diagnostics, value =>
            value.Message.Contains("Missing.esm", StringComparison.Ordinal));

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.LoadAsync(
                temporary.DirectoryPath,
                "Selected.esp",
                [],
                cancellation.Token));
    }

    private static NwrefActorRecord Base(
        string identity,
        string name,
        bool unique = false,
        string? race = null,
        string? voice = null) => new(
            identity,
            identity.Split(':')[1],
            NwrefActorRecordKind.ActorBase,
            name + "EditorId",
            name,
            NwrefLocalizationState.Resolved,
            uniquenessState: unique
                ? NwrefActorUniquenessState.UniqueConfirmed
                : NwrefActorUniquenessState.NotUnique,
            raceIdentity: race,
            voiceTypeIdentity: voice);

    private static NwrefActorRecord Reference(
        string identity,
        string? actorBase) => new(
            identity,
            identity.Split(':')[1],
            NwrefActorRecordKind.PlacedReference,
            actorBaseIdentity: actorBase);

    private sealed class ActorCacheDirectory : IDisposable
    {
        public ActorCacheDirectory()
        {
            DirectoryPath = Path.Combine(
                Path.GetTempPath(),
                "NarrativeWorkbench.ActorSearch.Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(DirectoryPath);
        }

        public string DirectoryPath { get; }

        public async Task WriteAsync(
            string plugin,
            IReadOnlyList<NwrefActorRecord> actors)
        {
            var identities = actors.Select(actor => new NwrefIdentityRecord(
                actor.SourceIdentity,
                actor.SourcePluginName,
                actor.Kind == NwrefActorRecordKind.ActorBase ? "Npc" : "PlacedNpc",
                actor.EditorId,
                actor.DisplayName,
                actor.LocalizationState,
                actor.IsDeleted)).OrderBy(value => value.SourceIdentity, StringComparer.Ordinal).ToArray();
            var orderedActors = actors.OrderBy(
                value => value.SourceIdentity,
                StringComparer.Ordinal).ToArray();
            var document = new NwrefDocument(
                new NwrefHeader(
                    NwrefFormatVersion.ActorIndex,
                    "bethesda.skyrimse",
                    plugin,
                    plugin,
                    1,
                    DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
                    new string('A', 64),
                    DateTimeOffset.Parse("2026-01-02T00:00:00Z"),
                    identities.Length,
                    identities.GroupBy(value => value.RecordType).ToDictionary(
                        group => group.Key,
                        group => group.Count()),
                    orderedActors.Length,
                    orderedActors.GroupBy(value => value.Kind.ToString()).ToDictionary(
                        group => group.Key,
                        group => group.Count())),
                identities,
                orderedActors);
            await new NwrefWriter().WriteAsync(
                Path.Combine(DirectoryPath, plugin + ".nwref"),
                document);
        }

        public void Dispose() => Directory.Delete(DirectoryPath, true);
    }
}
