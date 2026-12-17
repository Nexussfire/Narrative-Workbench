using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimReferenceResolutionRefreshService
{
    public SkyrimQuestReadResult Refresh(
        SkyrimQuestReadResult source,
        IIdentityResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(resolver);
        var topologies = source.QuestTopologies.ToDictionary(
            pair => pair.Key,
            pair => Refresh(pair.Value, resolver),
            StringComparer.Ordinal);
        var npcConnections = SkyrimNpcQuestAssociationEvaluator.Evaluate(
            source.Quests,
            topologies,
            source.SelectedPluginActorIdentities);
        var projections = topologies.ToDictionary(
            pair => pair.Key,
            pair => SkyrimNarrativeProjectionMapper.Map(
                pair.Value,
                npcConnections,
                resolver,
                npcConnectionsComplete: true),
            StringComparer.Ordinal);
        return new SkyrimQuestReadResult(
            source.Quests,
            source.QuestDetails,
            topologies,
            projections,
            source.Diagnostics,
            source.RequiredMasterFilenames,
            npcConnections,
            source.ScriptMaps,
            source.SelectedPluginActorRecords,
            source.SelectedPluginActorIdentities,
            source.DialogueAudit,
            questProgress: source.QuestProgress);
    }

    private static SkyrimQuestTopology Refresh(
        SkyrimQuestTopology source,
        IIdentityResolver resolver)
    {
        var detailed = resolver as IDetailedIdentityResolver;
        var elements = source.Elements.Select(element =>
        {
            var metadata = new Dictionary<string, string>(
                element.Metadata,
                StringComparer.Ordinal);
            foreach (var identityField in IdentityFields(metadata).ToArray())
            {
                var raw = metadata.GetValueOrDefault(identityField);
                var prefix = identityField == "RunOnReference"
                    ? identityField
                    : identityField[..^"Identity".Length];
                ClearResolution(metadata, prefix);
                var resolution = detailed?.Resolve(raw)
                    ?? LegacyResolution(resolver, raw);
                ApplyResolution(metadata, prefix, resolution);
            }
            RefreshConditionExpression(metadata);

            var label = element.DisplayLabel;
            if (element.SourceIdentity.Scope
                    == SkyrimTopologySourceScope.ExternalReferenceUnresolved
                && detailed?.Resolve(element.SourceIdentifier).Identity
                    is { } resolved)
            {
                label = resolved.HumanReadableLabel;
            }
            return new SkyrimTopologyElement(
                element.SourceIdentity,
                element.Kind,
                label,
                metadata);
        }).ToArray();
        return new SkyrimQuestTopology(
            source.QuestSourceIdentifier,
            elements,
            source.Relationships,
            source.Completeness,
            source.Diagnostics);
    }

    private static void RefreshConditionExpression(
        Dictionary<string, string> metadata)
    {
        if (!metadata.TryGetValue("Function", out var function))
        {
            return;
        }
        var parameters = Enumerable.Range(1, 2)
            .Select(index => metadata.GetValueOrDefault(
                    $"Parameter{index}Display")
                ?? metadata.GetValueOrDefault($"Parameter{index}Raw"))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .ToArray();
        var comparison = metadata.GetValueOrDefault(
                "ComparisonOperatorSymbol")
            ?? metadata.GetValueOrDefault("ComparisonOperator")
            ?? "==";
        var value = metadata.GetValueOrDefault("ComparisonValue")
            ?? metadata.GetValueOrDefault("ComparisonValueRaw")
            ?? "Unknown";
        metadata["EngineExpression"] = SkyrimConditionDisplayFormatter.Format(
            function,
            parameters,
            comparison,
            value);
    }

    private static IEnumerable<string> IdentityFields(
        IReadOnlyDictionary<string, string> metadata) => metadata.Keys.Where(
        key => key.Equals("RunOnReference", StringComparison.Ordinal)
            || key.EndsWith("Identity", StringComparison.Ordinal)
                && SerializedSourceIdentity.TryGetSourcePlugin(
                    metadata.GetValueOrDefault(key),
                    out _));

    private static void ClearResolution(
        IDictionary<string, string> metadata,
        string prefix)
    {
        foreach (var suffix in new[]
        {
            "Display",
            "Technical",
            "ResolutionState",
            "ResolutionDiagnostic",
            "CachePath",
            "CacheStatus",
            "SourcePlugin",
            "RecordType",
        })
        {
            metadata.Remove(prefix + suffix);
        }
    }

    private static void ApplyResolution(
        IDictionary<string, string> metadata,
        string prefix,
        IdentityResolutionResult resolution)
    {
        metadata[prefix + "ResolutionState"] = resolution.State.ToString();
        if (resolution.Identity is { } identity)
        {
            metadata[prefix + "RecordType"] = identity.Identity.RecordType;
            if (prefix == "ComparisonValue")
            {
                metadata[prefix] = identity.HumanReadableLabel;
            }
            else
            {
                metadata[prefix + "Display"] = identity.HumanReadableLabel;
            }
            metadata[prefix + "Technical"] = identity.TechnicalLabel;
        }
        else if (!SerializedSourceIdentity.IsAbsent(resolution.RawIdentity)
            && prefix != "RunOnReference")
        {
            metadata[prefix + "Display"] =
                $"[Unresolved {resolution.RawIdentity}]";
        }
        if (resolution.CachePath is { } cachePath)
        {
            metadata[prefix + "CachePath"] = cachePath;
        }
        if (resolution.CacheStatus is { } cacheStatus)
        {
            metadata[prefix + "CacheStatus"] = cacheStatus.ToString();
        }
        if (resolution.SourcePluginName is { } plugin)
        {
            metadata[prefix + "SourcePlugin"] = plugin;
        }
        if (resolution.Diagnostic is { } diagnostic)
        {
            metadata[prefix + "ResolutionDiagnostic"] = diagnostic;
        }
    }

    private static IdentityResolutionResult LegacyResolution(
        IIdentityResolver resolver,
        string? raw) => resolver.TryResolve(raw ?? string.Empty, out var identity)
        ? new IdentityResolutionResult(
            raw,
            identity.Identity.SourcePluginName,
            IdentityResolutionState.Resolved,
            identity)
        : new IdentityResolutionResult(
            raw,
            null,
            SerializedSourceIdentity.IsAbsent(raw)
                ? IdentityResolutionState.Absent
                : IdentityResolutionState.LegacyUnknown);
}
