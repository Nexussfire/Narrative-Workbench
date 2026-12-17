using System.Collections.Concurrent;
using System.Diagnostics;
using NarrativeWorkbench.Core;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimActorSourceContextRequest(
    string ActorIdentity,
    string? ActorBaseIdentity,
    string ActorDisplayName,
    string SourcePluginPath,
    string DataDirectory);

public sealed record SkyrimActorSourceContextProgress(
    string Phase,
    int QuestsScanned,
    int TotalQuests,
    int RelevantQuestCount,
    string? CurrentQuest = null);

public sealed record SkyrimActorSourceQuestContext(
    Quest Quest,
    SkyrimQuestDetails Details,
    SkyrimQuestTopology Topology,
    SkyrimNarrativeProjection NarrativeProjection,
    SkyrimScriptMap ScriptMap,
    IReadOnlyList<string> AssociationEvidence);

public sealed record SkyrimActorSourceContextResult(
    SkyrimActorSourceContextRequest Request,
    IReadOnlyList<SkyrimActorSourceQuestContext> Quests,
    IReadOnlyList<QuestReadDiagnostic> Diagnostics,
    int QuestsScanned,
    TimeSpan Elapsed,
    bool WasCacheHit = false);

public interface ISkyrimActorSourceContextLoader
{
    Task<SkyrimActorSourceContextResult> LoadAsync(
        SkyrimActorSourceContextRequest request,
        IProgress<SkyrimActorSourceContextProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public sealed class MutagenSkyrimActorSourceContextLoader(
    Func<ISkyrimQuestReader> readerFactory) : ISkyrimActorSourceContextLoader
{
    private readonly ConcurrentDictionary<string, SkyrimActorSourceContextResult>
        _cache = new(StringComparer.OrdinalIgnoreCase);

    public MutagenSkyrimActorSourceContextLoader(
        ISkyrimQuestReader reader)
        : this(() => reader)
    {
    }

    public async Task<SkyrimActorSourceContextResult> LoadAsync(
        SkyrimActorSourceContextRequest request,
        IProgress<SkyrimActorSourceContextProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        Validate(request);
        cancellationToken.ThrowIfCancellationRequested();

        var pluginPath = Path.GetFullPath(request.SourcePluginPath);
        var sourceInfo = new FileInfo(pluginPath);
        if (!sourceInfo.Exists)
        {
            return Failure(
                request,
                $"The source plugin '{pluginPath}' is unavailable. NWREF can identify the actor, but the actual plugin is required to inspect quest and dialogue relationships.",
                pluginPath);
        }
        if (!Directory.Exists(request.DataDirectory))
        {
            return Failure(
                request,
                "The selected Data directory does not exist.",
                request.DataDirectory);
        }

        var cacheKey = string.Join(
            '|',
            pluginPath,
            sourceInfo.Length,
            sourceInfo.LastWriteTimeUtc.Ticks,
            request.ActorIdentity,
            request.ActorBaseIdentity ?? string.Empty);
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            progress?.Report(new SkyrimActorSourceContextProgress(
                "Loaded from the current session cache",
                cached.QuestsScanned,
                cached.QuestsScanned,
                cached.Quests.Count));
            return cached with { WasCacheHit = true };
        }

        var stopwatch = Stopwatch.StartNew();
        progress?.Report(new SkyrimActorSourceContextProgress(
            "Reading source plugin header and quest catalog",
            0,
            0,
            0));
        using var readResult = await readerFactory().ReadQuestsAsync(
            new SkyrimPluginReadRequest(pluginPath, request.DataDirectory),
            cancellationToken);
        var diagnostics = readResult.Diagnostics.ToList();
        if (diagnostics.Any(value =>
                value.Severity == QuestReadDiagnosticSeverity.Error))
        {
            return new SkyrimActorSourceContextResult(
                request,
                [],
                diagnostics.AsReadOnly(),
                0,
                stopwatch.Elapsed);
        }

        var matches = new List<SkyrimActorSourceQuestContext>();
        var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            request.ActorIdentity,
        };
        if (!string.IsNullOrWhiteSpace(request.ActorBaseIdentity))
        {
            identities.Add(request.ActorBaseIdentity);
        }
        foreach (var placedReference in readResult.SelectedPluginActorRecords
                     .Where(value => value.Kind
                         == NarrativeWorkbench.ReferenceFormat
                             .NwrefActorRecordKind.PlacedReference)
                     .Where(value => value.ActorBaseIdentity is not null
                         && identities.Contains(value.ActorBaseIdentity)))
        {
            identities.Add(placedReference.SourceIdentity);
        }

        var scanned = 0;
        foreach (var quest in readResult.Quests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new SkyrimActorSourceContextProgress(
                "Inspecting quest relationships",
                scanned,
                readResult.Quests.Count,
                matches.Count,
                quest.EditorId ?? quest.SourceIdentifier));
            try
            {
                if (!await readResult.LoadQuestInspectionAsync(
                        quest,
                        cancellationToken))
                {
                    diagnostics.Add(new QuestReadDiagnostic(
                        QuestReadDiagnosticSeverity.Warning,
                        "Quest inspection data was unavailable while searching for actor relationships.",
                        quest.SourceIdentifier));
                    scanned++;
                    continue;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                diagnostics.Add(new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Warning,
                    $"Quest inspection was skipped while searching for actor relationships: {exception.GetType().Name}: {exception.Message}",
                    quest.SourceIdentifier));
                scanned++;
                continue;
            }

            scanned++;
            var associations = SkyrimNpcQuestAssociationEvaluator.Evaluate(
                [quest],
                readResult.QuestTopologies,
                readResult.SelectedPluginActorIdentities);
            var actorAssociations = associations
                .Where(value => identities.Contains(value.SourceIdentity))
                .ToArray();
            if (actorAssociations.Length == 0
                || !readResult.TryGetQuestDetails(quest, out var details)
                || !readResult.TryGetQuestTopology(quest, out var topology)
                || !readResult.TryGetNarrativeProjection(
                    quest,
                    out var projection)
                || !readResult.TryGetScriptMap(quest, out var scriptMap))
            {
                continue;
            }

            var evidence = actorAssociations
                .SelectMany(value => value.Quests)
                .Where(value => value.QuestSourceIdentifier
                    == quest.SourceIdentifier)
                .SelectMany(value => value.Evidence)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();
            matches.Add(new SkyrimActorSourceQuestContext(
                quest,
                details,
                topology,
                projection,
                scriptMap,
                Array.AsReadOnly(evidence)));
        }

        diagnostics.Add(new QuestReadDiagnostic(
            QuestReadDiagnosticSeverity.Information,
            $"Inspected {scanned} quest(s) in '{Path.GetFileName(pluginPath)}' and found {matches.Count} quest(s) with proven relationships to '{request.ActorDisplayName}'.",
            "ACTOR_SOURCE_CONTEXT"));
        diagnostics.Add(new QuestReadDiagnostic(
            QuestReadDiagnosticSeverity.Information,
            "Actor participation is recognized from mapped dialogue-speaker, GetIsID condition, and fixed-alias evidence. Arbitrary Papyrus behavior and unresolved alias fills are not inferred.",
            "ACTOR_SOURCE_CONTEXT_SCOPE"));

        var result = new SkyrimActorSourceContextResult(
            request,
            Array.AsReadOnly(matches
                .OrderBy(value => value.Quest.EditorId,
                    StringComparer.OrdinalIgnoreCase)
                .ThenBy(value => value.Quest.SourceIdentifier,
                    StringComparer.Ordinal)
                .ToArray()),
            diagnostics.AsReadOnly(),
            scanned,
            stopwatch.Elapsed);
        _cache.TryAdd(cacheKey, result);
        progress?.Report(new SkyrimActorSourceContextProgress(
            "Source context ready",
            scanned,
            readResult.Quests.Count,
            matches.Count));
        return result;
    }

    private static void Validate(SkyrimActorSourceContextRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ActorIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ActorDisplayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SourcePluginPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.DataDirectory);
    }

    private static SkyrimActorSourceContextResult Failure(
        SkyrimActorSourceContextRequest request,
        string message,
        string sourceContext) => new(
            request,
            [],
            [new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Error,
                message,
                sourceContext)],
            0,
            TimeSpan.Zero);
}
