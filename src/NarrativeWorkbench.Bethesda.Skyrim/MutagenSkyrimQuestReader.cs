using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.Core;
using NarrativeWorkbench.ReferenceFormat;
using Noggog;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class MutagenSkyrimQuestReader : ISkyrimQuestReader
{
    private readonly IIdentityResolver _identityResolver;

    public MutagenSkyrimQuestReader(IIdentityResolver? identityResolver = null)
    {
        _identityResolver = SkyrimCanonicalIdentityResolver.Wrap(
            identityResolver);
    }

    public Task<SkyrimQuestReadResult> ReadQuestsAsync(
        SkyrimPluginReadRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.Run(
            () => ReadQuests(request, cancellationToken),
            cancellationToken);
    }

    private SkyrimQuestReadResult ReadQuests(
        SkyrimPluginReadRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var pluginPath = NormalizePath(request.PluginPath);
        var dataDirectory = NormalizePath(request.DataDirectory);

        if (!File.Exists(pluginPath))
        {
            return ErrorResult("The selected Skyrim plugin does not exist.", pluginPath);
        }

        if (!Directory.Exists(dataDirectory))
        {
            return ErrorResult("The selected Data directory does not exist.", dataDirectory);
        }

        var fileName = Path.GetFileName(pluginPath);
        if (!ModKey.TryFromNameAndExtension(fileName, out var modKey))
        {
            return ErrorResult(
                "The selected file must have a valid .esp, .esm, or .esl plugin name.",
                pluginPath);
        }

        var modPath = new ModPath(modKey, pluginPath);

        try
        {
            var masters = MasterReferenceCollection.FromPath(
                modPath,
                GameRelease.SkyrimSE);
            var masterFilenames = masters.Masters
                .Select(master => master.Master.FileName.String)
                .ToArray();
            var missingMasters = masters.Masters
                .Select(master => master.Master)
                .Where(master => !File.Exists(
                    Path.Combine(dataDirectory, master.FileName.String)))
                .ToArray();

            if (missingMasters.Length > 0)
            {
                var diagnostics = missingMasters.Select(master =>
                    new QuestReadDiagnostic(
                        QuestReadDiagnosticSeverity.Error,
                        $"Required master '{master.FileName}' was not found in the selected Data directory.",
                        dataDirectory));
                return new SkyrimQuestReadResult(
                    [],
                    new Dictionary<string, SkyrimQuestDetails>(),
                    diagnostics,
                    requiredMasterFilenames: masterFilenames);
            }

            cancellationToken.ThrowIfCancellationRequested();

            using var skyrimMod = SkyrimMod.Create(SkyrimRelease.SkyrimSE)
                .FromPath(modPath)
                .WithDataFolder(new DirectoryPath(dataDirectory))
                .Construct();
            var selectedPluginActors =
                SkyrimSelectedPluginActorCatalogMapper.Map(
                    skyrimMod,
                    cancellationToken);
            var quests = new List<NarrativeWorkbench.Core.Quest>();
            var questDetails = new Dictionary<string, SkyrimQuestDetails>(
                StringComparer.Ordinal);
            foreach (var sourceQuest in skyrimMod.Quests)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var mappedQuest = SkyrimQuestMapper.Map(
                    sourceQuest,
                    fileName);
                quests.Add(mappedQuest.Quest);
                questDetails.Add(
                    mappedQuest.Quest.SourceIdentifier,
                    mappedQuest.Details);
            }

            var loadDiagnostics = new List<QuestReadDiagnostic>
            {
                new(
                    QuestReadDiagnosticSeverity.Information,
                    $"Loaded {quests.Count} quest record(s) from '{fileName}'. "
                    + "Quest topology and narrative projections load on "
                    + "selection.",
                    pluginPath),
            };

            return new SkyrimQuestReadResult(
                quests,
                questDetails,
                new Dictionary<string, SkyrimQuestTopology>(),
                new Dictionary<string, SkyrimNarrativeProjection>(),
                loadDiagnostics,
                masterFilenames,
                npcQuestAssociations: null,
                scriptMaps: new Dictionary<string, SkyrimScriptMap>(),
                selectedPluginActorRecords: selectedPluginActors.ActorRecords,
                selectedPluginActorIdentities: selectedPluginActors.Identities,
                dialogueAudit: SkyrimPluginDialogueAudit.Empty(fileName),
                inspectionLoader: new MutagenSkyrimQuestInspectionLoader(
                    request,
                    _identityResolver));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new SkyrimQuestReadException(
                $"Failed to read Skyrim plugin '{pluginPath}': {exception.Message}",
                exception);
        }
    }

    private static IReadOnlyList<QuestReadDiagnostic> AuditDialogueCoverage(
        ISkyrimModGetter sourceMod,
        IEnumerable<SkyrimQuestTopology> topologies)
    {
        var mapped = topologies
            .SelectMany(topology => topology.Elements)
            .Where(element => element.Kind
                == SkyrimTopologyElementKind.DialogueInfo
                && element.SourceIdentity.Scope
                    == SkyrimTopologySourceScope.PresentInSelectedPlugin)
            .Select(element => element.SourceIdentifier)
            .ToHashSet(StringComparer.Ordinal);
        var selectedInfos = sourceMod.DialogTopics
            .SelectMany(topic => topic.Responses.Select(info =>
                new { Topic = topic, Info = info }))
            .ToArray();
        var omitted = selectedInfos
            .Where(pair => !mapped.Contains(pair.Info.FormKey.ToString()))
            .GroupBy(pair => ClassifyOmittedInfo(pair.Topic))
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToArray();
        var diagnostics = new List<QuestReadDiagnostic>
        {
            new(
                QuestReadDiagnosticSeverity.Information,
                $"Dialogue coverage: {mapped.Count} selected-plugin INFO "
                    + $"record(s) mapped; {selectedInfos.Length - mapped.Count} "
                    + "selected-plugin INFO record(s) omitted from quest topology.",
                "DIALOGUE_COVERAGE"),
        };
        diagnostics.AddRange(omitted.Select(group =>
            new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"Omitted {group.Count()} INFO record(s) classified as "
                    + $"{group.Key}; they remain visible in this import audit "
                    + "rather than being assigned to a quest without evidence.",
                $"OMITTED_INFO_{group.Key.ToUpperInvariant()}")));
        return diagnostics;
    }

    private static string ClassifyOmittedInfo(IDialogTopicGetter topic) =>
        SkyrimOmittedInfoClassifier.Classify(
            topic.Subtype == DialogTopic.SubtypeEnum.SharedInfo,
            topic.Category == DialogTopic.CategoryEnum.Scene,
            topic.Quest.FormKeyNullable is { IsNull: false }
                || topic.Branch.FormKeyNullable is { IsNull: false })
        .ToString();

    private static SkyrimQuestReadResult ErrorResult(
        string message,
        string? sourceContext)
    {
        return new SkyrimQuestReadResult(
            [],
            new Dictionary<string, SkyrimQuestDetails>(),
            [new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Error,
                message,
                sourceContext)]);
    }

    private static string NormalizePath(string? path)
    {
        return string.IsNullOrWhiteSpace(path)
            ? string.Empty
            : Path.GetFullPath(path.Trim());
    }
}
