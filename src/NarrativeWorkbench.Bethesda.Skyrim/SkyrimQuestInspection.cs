using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;
using Noggog;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimQuestInspection(
    SkyrimQuestDetails Details,
    SkyrimQuestProgress Progress,
    SkyrimQuestTopology Topology,
    SkyrimNarrativeProjection NarrativeProjection,
    SkyrimScriptMap ScriptMap,
    SkyrimPluginDialogueAudit DialogueAudit)
{
    public SkyrimQuestInspection(
        SkyrimQuestDetails details,
        SkyrimQuestTopology topology,
        SkyrimNarrativeProjection narrativeProjection,
        SkyrimScriptMap scriptMap,
        SkyrimPluginDialogueAudit dialogueAudit)
        : this(
            details,
            new SkyrimQuestProgress(
                details.SourceFormKey,
                [],
                [],
                []),
            topology,
            narrativeProjection,
            scriptMap,
            dialogueAudit)
    {
    }
}

public interface ISkyrimQuestInspectionLoader : IDisposable
{
    Task<SkyrimQuestInspection> LoadAsync(
        string questSourceIdentifier,
        CancellationToken cancellationToken = default);
}

internal sealed class MutagenSkyrimQuestInspectionLoader(
    SkyrimPluginReadRequest request,
    IIdentityResolver identityResolver) : ISkyrimQuestInspectionLoader
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ISkyrimModGetter? _mod;
    private IDisposable? _modLifetime;
    private SkyrimSelectedPluginIdentityResolver? _selectedResolver;
    private SkyrimPluginDialogueAudit? _dialogueAudit;
    private IReadOnlyDictionary<FormKey, SkyrimQuestRelationshipCounts>?
        _relationshipCounts;
    private bool _disposed;

    public async Task<SkyrimQuestInspection> LoadAsync(
        string questSourceIdentifier,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questSourceIdentifier);
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return await Task.Run(
                () => LoadCore(questSourceIdentifier, cancellationToken),
                cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private SkyrimQuestInspection LoadCore(
        string questSourceIdentifier,
        CancellationToken cancellationToken)
    {
        EnsureLoaded(cancellationToken);
        var sourceQuest = _mod!.Quests.FirstOrDefault(quest =>
            string.Equals(
                quest.FormKey.ToString(),
                questSourceIdentifier,
                StringComparison.Ordinal))
            ?? throw new KeyNotFoundException(
                $"Quest '{questSourceIdentifier}' is not present in "
                + Path.GetFileName(request.PluginPath));
        _relationshipCounts!.TryGetValue(
            sourceQuest.FormKey,
            out var relationships);
        var sourcePlugin = Path.GetFileName(request.PluginPath);
        var mapped = SkyrimQuestMapper.Map(
            sourceQuest,
            sourcePlugin,
            relationships);
        var progress = SkyrimQuestProgressMapper.Map(
            sourceQuest,
            sourcePlugin,
            _selectedResolver!);
        var topology = SkyrimQuestTopologyMapper.Map(
            _mod,
            sourceQuest,
            sourcePlugin,
            _selectedResolver!,
            _dialogueAudit!);
        cancellationToken.ThrowIfCancellationRequested();
        return new SkyrimQuestInspection(
            mapped.Details,
            progress,
            topology,
            SkyrimNarrativeProjectionMapper.Map(
                topology,
                referenceResolver: _selectedResolver,
                npcConnectionsComplete: false),
            SkyrimScriptMapMapper.Map(_mod, sourceQuest, sourcePlugin),
            _dialogueAudit!);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = DisposeWhenIdleAsync();
    }

    private async Task DisposeWhenIdleAsync()
    {
        await _gate.WaitAsync();
        try
        {
            _modLifetime?.Dispose();
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private void EnsureLoaded(CancellationToken cancellationToken)
    {
        if (_mod is not null)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var pluginPath = Path.GetFullPath(request.PluginPath);
        var fileName = Path.GetFileName(pluginPath);
        if (!ModKey.TryFromNameAndExtension(fileName, out var modKey))
        {
            throw new InvalidDataException(
                $"'{fileName}' is not a supported Skyrim plugin name.");
        }

        var constructed = SkyrimMod.Create(SkyrimRelease.SkyrimSE)
            .FromPath(new ModPath(modKey, pluginPath))
            .WithDataFolder(new DirectoryPath(
                Path.GetFullPath(request.DataDirectory)))
            .Construct();
        _mod = constructed;
        _modLifetime = constructed;
        _selectedResolver = new SkyrimSelectedPluginIdentityResolver(
            _mod,
            identityResolver);
        _dialogueAudit = SkyrimPluginDialogueAuditMapper.Map(
            _mod,
            _selectedResolver,
            cancellationToken);
        _relationshipCounts = SkyrimQuestRelationshipCounter.Count(_mod);
    }
}
