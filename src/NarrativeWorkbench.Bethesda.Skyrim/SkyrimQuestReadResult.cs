using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using NarrativeWorkbench.Core;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimQuestReadResult : IDisposable
{
    private readonly Dictionary<string, SkyrimQuestDetails> _questDetails;
    private readonly Dictionary<string, SkyrimQuestTopology> _questTopologies;
    private readonly Dictionary<string, SkyrimQuestProgress> _questProgress;
    private readonly Dictionary<string, SkyrimNarrativeProjection>
        _narrativeProjections;
    private readonly Dictionary<string, SkyrimScriptMap> _scriptMaps;
    private readonly ISkyrimQuestInspectionLoader? _inspectionLoader;
    private readonly SemaphoreSlim _inspectionGate = new(1, 1);
    private bool _disposed;

    public SkyrimQuestReadResult(
        IEnumerable<Quest> quests,
        IReadOnlyDictionary<string, SkyrimQuestDetails> questDetails,
        IReadOnlyDictionary<string, SkyrimQuestTopology> questTopologies,
        IReadOnlyDictionary<string, SkyrimNarrativeProjection> narrativeProjections,
        IEnumerable<QuestReadDiagnostic> diagnostics,
        IEnumerable<string>? requiredMasterFilenames = null,
        IEnumerable<SkyrimNpcQuestAssociation>? npcQuestAssociations = null,
        IReadOnlyDictionary<string, SkyrimScriptMap>? scriptMaps = null,
        IEnumerable<NwrefActorRecord>? selectedPluginActorRecords = null,
        IEnumerable<NwrefIdentityRecord>? selectedPluginActorIdentities = null,
        SkyrimPluginDialogueAudit? dialogueAudit = null,
        ISkyrimQuestInspectionLoader? inspectionLoader = null,
        IReadOnlyDictionary<string, SkyrimQuestProgress>? questProgress = null)
    {
        ArgumentNullException.ThrowIfNull(quests);
        ArgumentNullException.ThrowIfNull(questDetails);
        ArgumentNullException.ThrowIfNull(questTopologies);
        ArgumentNullException.ThrowIfNull(narrativeProjections);
        ArgumentNullException.ThrowIfNull(diagnostics);

        Quests = Array.AsReadOnly(quests.ToArray());
        _questDetails = new Dictionary<string, SkyrimQuestDetails>(
            questDetails,
            StringComparer.Ordinal);
        QuestDetails = new ReadOnlyDictionary<string, SkyrimQuestDetails>(
            _questDetails);
        _questTopologies = new Dictionary<string, SkyrimQuestTopology>(
            questTopologies,
            StringComparer.Ordinal);
        QuestTopologies = new ReadOnlyDictionary<string, SkyrimQuestTopology>(
            _questTopologies);
        _questProgress = new Dictionary<string, SkyrimQuestProgress>(
            questProgress ?? new Dictionary<string, SkyrimQuestProgress>(),
            StringComparer.Ordinal);
        QuestProgress = new ReadOnlyDictionary<string, SkyrimQuestProgress>(
            _questProgress);
        _narrativeProjections =
            new Dictionary<string, SkyrimNarrativeProjection>(
                narrativeProjections,
                StringComparer.Ordinal);
        NarrativeProjections =
            new ReadOnlyDictionary<string, SkyrimNarrativeProjection>(
                _narrativeProjections);
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        RequiredMasterFilenames = Array.AsReadOnly(
            (requiredMasterFilenames ?? [])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray());
        NpcQuestAssociations = Array.AsReadOnly(
            (npcQuestAssociations ?? []).ToArray());
        AreNpcQuestAssociationsLoaded = npcQuestAssociations is not null;
        _scriptMaps = new Dictionary<string, SkyrimScriptMap>(
            scriptMaps ?? new Dictionary<string, SkyrimScriptMap>(),
            StringComparer.Ordinal);
        ScriptMaps = new ReadOnlyDictionary<string, SkyrimScriptMap>(
            _scriptMaps);
        SelectedPluginActorRecords = Array.AsReadOnly(
            (selectedPluginActorRecords ?? [])
                .OrderBy(actor => actor.SourceIdentity, StringComparer.Ordinal)
                .ToArray());
        SelectedPluginActorIdentities = Array.AsReadOnly(
            (selectedPluginActorIdentities ?? [])
                .OrderBy(identity => identity.SourceIdentity,
                    StringComparer.Ordinal)
                .ToArray());
        DialogueAudit = dialogueAudit
            ?? SkyrimPluginDialogueAudit.Empty(string.Empty);
        _inspectionLoader = inspectionLoader;
    }

    public SkyrimQuestReadResult(
        IEnumerable<Quest> quests,
        IReadOnlyDictionary<string, SkyrimQuestDetails> questDetails,
        IReadOnlyDictionary<string, SkyrimQuestTopology> questTopologies,
        IEnumerable<QuestReadDiagnostic> diagnostics,
        IEnumerable<string>? requiredMasterFilenames = null)
        : this(
            quests,
            questDetails,
            questTopologies,
            new Dictionary<string, SkyrimNarrativeProjection>(),
            diagnostics,
            requiredMasterFilenames)
    {
    }

    public SkyrimQuestReadResult(
        IEnumerable<Quest> quests,
        IReadOnlyDictionary<string, SkyrimQuestDetails> questDetails,
        IEnumerable<QuestReadDiagnostic> diagnostics,
        IEnumerable<string>? requiredMasterFilenames = null)
        : this(
            quests,
            questDetails,
            new Dictionary<string, SkyrimQuestTopology>(),
            new Dictionary<string, SkyrimNarrativeProjection>(),
            diagnostics,
            requiredMasterFilenames)
    {
    }

    public IReadOnlyList<Quest> Quests { get; }

    public IReadOnlyDictionary<string, SkyrimQuestDetails> QuestDetails { get; }

    public IReadOnlyDictionary<string, SkyrimQuestTopology> QuestTopologies { get; }

    public IReadOnlyDictionary<string, SkyrimQuestProgress> QuestProgress { get; }

    public IReadOnlyDictionary<string, SkyrimNarrativeProjection>
        NarrativeProjections { get; }

    public IReadOnlyList<QuestReadDiagnostic> Diagnostics { get; }

    public IReadOnlyList<string> RequiredMasterFilenames { get; }

    public IReadOnlyList<SkyrimNpcQuestAssociation> NpcQuestAssociations
    {
        get;
        private set;
    }

    public bool AreNpcQuestAssociationsLoaded { get; private set; }

    public IReadOnlyDictionary<string, SkyrimScriptMap> ScriptMaps { get; }

    public IReadOnlyList<NwrefActorRecord> SelectedPluginActorRecords
    {
        get;
    }

    public IReadOnlyList<NwrefIdentityRecord> SelectedPluginActorIdentities
    {
        get;
    }

    public SkyrimPluginDialogueAudit DialogueAudit { get; private set; }

    public async Task<bool> LoadQuestInspectionAsync(
        Quest quest,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (HasInspection(quest.SourceIdentifier))
        {
            return true;
        }
        if (_inspectionLoader is null)
        {
            return false;
        }

        await _inspectionGate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (HasInspection(quest.SourceIdentifier))
            {
                return true;
            }

            var inspection = await _inspectionLoader.LoadAsync(
                quest.SourceIdentifier,
                cancellationToken);
            _questDetails[quest.SourceIdentifier] = inspection.Details;
            _questProgress[quest.SourceIdentifier] = inspection.Progress;
            _questTopologies[quest.SourceIdentifier] = inspection.Topology;
            _narrativeProjections[quest.SourceIdentifier] =
                inspection.NarrativeProjection;
            _scriptMaps[quest.SourceIdentifier] = inspection.ScriptMap;
            DialogueAudit = inspection.DialogueAudit;
            return true;
        }
        finally
        {
            _inspectionGate.Release();
        }
    }

    public async Task<IReadOnlyList<SkyrimNpcQuestAssociation>>
        LoadNpcQuestAssociationsAsync(
            CancellationToken cancellationToken = default,
            IIdentityResolver? referenceResolver = null)
    {
        foreach (var quest in Quests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await LoadQuestInspectionAsync(quest, cancellationToken);
        }

        NpcQuestAssociations = SkyrimNpcQuestAssociationEvaluator.Evaluate(
            Quests,
            QuestTopologies,
            SelectedPluginActorIdentities);
        AreNpcQuestAssociationsLoaded = true;

        // Reproject after the contextual NPC layer is available.  Initial
        // quest inspection is intentionally lazy, so a response may first be
        // projected without the cross-quest NPC Connections evidence.  The
        // reprojection enriches only the in-memory projection; source records
        // and authored documents remain untouched.
        foreach (var topology in QuestTopologies.Values)
        {
            _narrativeProjections[topology.QuestSourceIdentifier] =
                SkyrimNarrativeProjectionMapper.Map(
                    topology,
                    NpcQuestAssociations,
                    referenceResolver,
                    npcConnectionsComplete: true);
        }
        return NpcQuestAssociations;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _inspectionLoader?.Dispose();
    }

    private bool HasInspection(string sourceIdentifier) =>
        _questTopologies.ContainsKey(sourceIdentifier)
        && _narrativeProjections.ContainsKey(sourceIdentifier)
        && _scriptMaps.ContainsKey(sourceIdentifier);

    public bool TryGetQuestDetails(
        Quest quest,
        [NotNullWhen(true)] out SkyrimQuestDetails? details)
    {
        ArgumentNullException.ThrowIfNull(quest);
        return QuestDetails.TryGetValue(quest.SourceIdentifier, out details);
    }

    public bool TryGetQuestTopology(
        Quest quest,
        [NotNullWhen(true)] out SkyrimQuestTopology? topology)
    {
        ArgumentNullException.ThrowIfNull(quest);
        return QuestTopologies.TryGetValue(quest.SourceIdentifier, out topology);
    }

    public bool TryGetQuestProgress(
        Quest quest,
        [NotNullWhen(true)] out SkyrimQuestProgress? progress)
    {
        ArgumentNullException.ThrowIfNull(quest);
        return QuestProgress.TryGetValue(quest.SourceIdentifier, out progress);
    }

    public bool TryGetNarrativeProjection(
        Quest quest,
        [NotNullWhen(true)] out SkyrimNarrativeProjection? projection)
    {
        ArgumentNullException.ThrowIfNull(quest);
        return NarrativeProjections.TryGetValue(
            quest.SourceIdentifier,
            out projection);
    }

    public bool TryGetScriptMap(
        Quest quest,
        [NotNullWhen(true)] out SkyrimScriptMap? scriptMap)
    {
        ArgumentNullException.ThrowIfNull(quest);
        return ScriptMaps.TryGetValue(quest.SourceIdentifier, out scriptMap);
    }
}
