using System.Diagnostics.CodeAnalysis;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal sealed class SkyrimSelectedPluginIdentityResolver
    : IDetailedIdentityResolver
{
    private readonly IIdentityResolver _inner;
    private readonly IReadOnlyDictionary<string, NwrefIdentityRecord> _npcs;
    private readonly string _pluginName;

    public SkyrimSelectedPluginIdentityResolver(
        ISkyrimModGetter sourceMod,
        IIdentityResolver inner)
    {
        ArgumentNullException.ThrowIfNull(sourceMod);
        ArgumentNullException.ThrowIfNull(inner);

        _inner = inner;
        _pluginName = sourceMod.ModKey.FileName.String;
        _npcs = sourceMod.Npcs.ToDictionary(
            npc => npc.FormKey.ToString(),
            npc =>
            {
                var localizedName = SkyrimLocalizationMapper.Map(npc.Name);
                return new NwrefIdentityRecord(
                    npc.FormKey.ToString(),
                    npc.FormKey.ModKey.FileName.String,
                    "NPC_",
                    npc.EditorID,
                    localizedName.Text,
                    localizedName.State switch
                    {
                        SkyrimLocalizationState.Resolved =>
                            NwrefLocalizationState.Resolved,
                        SkyrimLocalizationState.Unresolved =>
                            NwrefLocalizationState.Unresolved,
                        _ => NwrefLocalizationState.Absent,
                    },
                    npc.IsDeleted);
            },
            StringComparer.OrdinalIgnoreCase);
    }

    public bool HasPlugin(string sourcePluginName)
    {
        return string.Equals(
                sourcePluginName,
                _pluginName,
                StringComparison.OrdinalIgnoreCase)
            || _inner.HasPlugin(sourcePluginName);
    }

    public bool TryResolve(
        string sourceIdentity,
        [NotNullWhen(true)] out ResolvedReferenceIdentity? identity)
    {
        if (_npcs.TryGetValue(sourceIdentity, out var npc))
        {
            identity = new ResolvedReferenceIdentity(npc);
            return true;
        }

        return _inner.TryResolve(sourceIdentity, out identity);
    }

    public string ResolveDisplayLabel(string sourceIdentity)
    {
        return TryResolve(sourceIdentity, out var identity)
            ? identity.HumanReadableLabel
            : $"[Unresolved {sourceIdentity}]";
    }

    public IdentityResolutionResult Resolve(string? sourceIdentity)
    {
        if (SerializedSourceIdentity.IsAbsent(sourceIdentity))
        {
            return new IdentityResolutionResult(
                sourceIdentity,
                null,
                IdentityResolutionState.Absent,
                Diagnostic: "No explicit Skyrim identity is present.");
        }
        if (_npcs.TryGetValue(sourceIdentity!, out var npc))
        {
            return new IdentityResolutionResult(
                sourceIdentity,
                _pluginName,
                IdentityResolutionState.Resolved,
                new ResolvedReferenceIdentity(npc),
                Diagnostic: "Resolved from the selected plugin actor index.");
        }
        if (_inner is IDetailedIdentityResolver detailed)
        {
            return detailed.Resolve(sourceIdentity);
        }
        return SerializedSourceIdentity.TryGetSourcePlugin(
                sourceIdentity,
                out var plugin)
            ? new IdentityResolutionResult(
                sourceIdentity,
                plugin,
                IdentityResolutionState.ExternalContextUnavailable,
                Diagnostic: "No detailed identity resolver is attached.")
            : new IdentityResolutionResult(
                sourceIdentity,
                null,
                IdentityResolutionState.InvalidIdentity,
                Diagnostic: $"'{sourceIdentity}' is not a valid serialized source identity.");
    }
}
