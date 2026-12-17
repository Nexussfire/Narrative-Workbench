using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using System.Globalization;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimScriptMapMapper
{
    public static SkyrimScriptMap Map(
        ISkyrimModGetter sourceMod,
        IQuestGetter sourceQuest,
        string sourcePlugin)
    {
        ArgumentNullException.ThrowIfNull(sourceMod);
        ArgumentNullException.ThrowIfNull(sourceQuest);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePlugin);

        var builder = new Builder(
            sourceQuest.FormKey.ToString(),
            sourcePlugin);
        var questOwner = builder.AddOwner(
            sourceQuest.FormKey.ToString(),
            Label(sourceQuest.EditorID, "Quest", sourceQuest.FormKey.ToString()));
        MapQuestAdapter(builder, questOwner, sourceQuest.VirtualMachineAdapter);

        var branchKeys = sourceMod.DialogBranches
            .Where(branch => branch.Quest.FormKey == sourceQuest.FormKey)
            .Select(branch => branch.FormKey)
            .ToHashSet();
        var topics = sourceMod.DialogTopics.Where(topic =>
            topic.Quest.FormKey == sourceQuest.FormKey
            || SkyrimFormKeyNormalization.TryGetNonNullFormKey(
                topic.Branch.FormKeyNullable,
                out var branchKey)
                && branchKeys.Contains(branchKey));
        foreach (var info in topics.SelectMany(topic => topic.Responses))
        {
            var adapter = info.VirtualMachineAdapter;
            if (!HasContent(
                    adapter,
                    adapter?.ScriptFragments))
            {
                continue;
            }

            var owner = builder.AddOwner(
                info.FormKey.ToString(),
                Label(info.EditorID, "INFO", info.FormKey.ToString()));
            MapAdapterScripts(builder, owner, adapter);
            MapFragments(
                builder,
                owner,
                adapter?.ScriptFragments,
                "Dialogue");
        }

        foreach (var scene in sourceMod.Scenes.Where(
                     scene => scene.Quest.FormKey == sourceQuest.FormKey))
        {
            var adapter = scene.VirtualMachineAdapter;
            if (!HasContent(adapter, adapter?.ScriptFragments))
            {
                continue;
            }

            var owner = builder.AddOwner(
                scene.FormKey.ToString(),
                Label(scene.EditorID, "Scene", scene.FormKey.ToString()));
            MapAdapterScripts(builder, owner, adapter);
            MapFragments(
                builder,
                owner,
                adapter?.ScriptFragments,
                "Scene");
            if (adapter?.ScriptFragments is { } fragments)
            {
                foreach (var phase in fragments.PhaseFragments)
                {
                    builder.AddFragment(
                        owner,
                        phase.ScriptName,
                        phase.FragmentName,
                        $"Scene phase {phase.Index}",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["PhaseIndex"] = phase.Index.ToString(
                                CultureInfo.InvariantCulture),
                            ["PhaseFlags"] = phase.Flags.ToString(),
                        });
                }
            }
        }

        return builder.Build();
    }

    private static void MapQuestAdapter(
        Builder builder,
        string owner,
        IQuestAdapterGetter? adapter)
    {
        MapAdapterScripts(builder, owner, adapter);
        if (adapter is null)
        {
            return;
        }

        foreach (var fragment in adapter.Fragments)
        {
            builder.AddFragment(
                owner,
                FirstNonEmpty(fragment.ScriptName, adapter.FileName),
                fragment.FragmentName,
                $"Quest stage {fragment.Stage}",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Stage"] = fragment.Stage.ToString(
                        CultureInfo.InvariantCulture),
                    ["StageIndex"] = fragment.StageIndex.ToString(
                        CultureInfo.InvariantCulture),
                });
        }

        for (var aliasIndex = 0; aliasIndex < adapter.Aliases.Count; aliasIndex++)
        {
            var alias = adapter.Aliases[aliasIndex];
            foreach (var script in alias.Scripts)
            {
                builder.AddAttachedScript(
                    owner,
                    script.Name,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["Attachment"] = "Quest fragment alias",
                        ["AliasBindingIndex"] = aliasIndex.ToString(
                            CultureInfo.InvariantCulture),
                    });
            }
        }
    }

    private static void MapAdapterScripts(
        Builder builder,
        string owner,
        IAVirtualMachineAdapterGetter? adapter)
    {
        foreach (var script in adapter?.Scripts ?? [])
        {
            builder.AddAttachedScript(owner, script.Name);
        }
    }

    private static void MapFragments(
        Builder builder,
        string owner,
        IScriptFragmentsGetter? fragments,
        string fragmentType)
    {
        if (fragments is null)
        {
            return;
        }

        AddFragment(
            builder,
            owner,
            fragments.FileName,
            fragments.OnBegin,
            $"{fragmentType} OnBegin");
        AddFragment(
            builder,
            owner,
            fragments.FileName,
            fragments.OnEnd,
            $"{fragmentType} OnEnd");
    }

    private static void AddFragment(
        Builder builder,
        string owner,
        string fallbackScriptName,
        IScriptFragmentGetter? fragment,
        string fragmentType)
    {
        if (fragment is null)
        {
            return;
        }

        builder.AddFragment(
            owner,
            FirstNonEmpty(fragment.ScriptName, fallbackScriptName),
            fragment.FragmentName,
            fragmentType);
    }

    private static bool HasContent(
        IAVirtualMachineAdapterGetter? adapter,
        IScriptFragmentsGetter? fragments) =>
        adapter?.Scripts.Count > 0
        || fragments is not null;

    private static string FirstNonEmpty(string? preferred, string? fallback) =>
        !string.IsNullOrWhiteSpace(preferred)
            ? preferred.Trim()
            : fallback?.Trim() ?? string.Empty;

    private static string Label(
        string? editorId,
        string fallback,
        string sourceIdentity) =>
        string.IsNullOrWhiteSpace(editorId)
            ? $"{fallback} {sourceIdentity}"
            : editorId.Trim();

    private sealed class Builder
    {
        private readonly string _questId;
        private readonly string _sourcePlugin;
        private readonly Dictionary<string, SkyrimScriptMapNode> _nodes =
            new(StringComparer.Ordinal);
        private readonly List<SkyrimScriptMapRelationship> _relationships = [];
        private readonly HashSet<string> _relationshipKeys =
            new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _fragmentOccurrences =
            new(StringComparer.Ordinal);

        public Builder(string questId, string sourcePlugin)
        {
            _questId = questId;
            _sourcePlugin = sourcePlugin;
        }

        public string AddOwner(string sourceIdentity, string label)
        {
            var id = $"owner:{sourceIdentity}";
            _nodes.TryAdd(
                id,
                new SkyrimScriptMapNode(
                    id,
                    SkyrimScriptMapNodeKind.RecordOwner,
                    label,
                    [Identity(sourceIdentity)]));
            return id;
        }

        public string? AddAttachedScript(
            string owner,
            string? scriptName,
            IReadOnlyDictionary<string, string>? metadata = null)
        {
            if (string.IsNullOrWhiteSpace(scriptName))
            {
                return null;
            }

            var normalized = scriptName.Trim();
            var id = ScriptId(normalized);
            if (!_nodes.ContainsKey(id))
            {
                _nodes.Add(
                    id,
                    new SkyrimScriptMapNode(
                        id,
                        SkyrimScriptMapNodeKind.Script,
                        normalized,
                        OwnerSources(owner),
                        scriptName: normalized,
                        metadata: metadata));
            }

            AddRelationship(
                owner,
                SkyrimScriptMapRelationshipKind.AttachesScript,
                id);
            return id;
        }

        public void AddFragment(
            string owner,
            string? scriptName,
            string? fragmentName,
            string fragmentType,
            IReadOnlyDictionary<string, string>? metadata = null)
        {
            var scriptId = AddAttachedScript(owner, scriptName);
            if (scriptId is null)
            {
                return;
            }

            var normalizedFragment = string.IsNullOrWhiteSpace(fragmentName)
                ? "Unnamed fragment"
                : fragmentName.Trim();
            var key = $"{owner}|{scriptId}|{fragmentType}|{normalizedFragment}";
            var occurrence = _fragmentOccurrences.GetValueOrDefault(key);
            _fragmentOccurrences[key] = occurrence + 1;
            var id = $"{scriptId}/fragment/{owner}/{fragmentType}/"
                + $"{normalizedFragment}/{occurrence}";
            var values = new Dictionary<string, string>(
                metadata ?? new Dictionary<string, string>(),
                StringComparer.Ordinal)
            {
                ["FragmentType"] = fragmentType,
                ["OwnerIdentifier"] = owner,
            };
            _nodes.Add(
                id,
                new SkyrimScriptMapNode(
                    id,
                    SkyrimScriptMapNodeKind.Fragment,
                    $"{fragmentType}: {normalizedFragment}",
                    OwnerSources(owner),
                    scriptName,
                    normalizedFragment,
                    metadata: values));
            AddRelationship(
                scriptId,
                SkyrimScriptMapRelationshipKind.OwnsFragment,
                id);
        }

        public SkyrimScriptMap Build()
        {
            var scriptCount = _nodes.Values.Count(
                node => node.Kind == SkyrimScriptMapNodeKind.Script);
            var fragmentCount = _nodes.Values.Count(
                node => node.Kind == SkyrimScriptMapNodeKind.Fragment);
            var diagnostics = new List<QuestReadDiagnostic>
            {
                new(
                    QuestReadDiagnosticSeverity.Information,
                    "Script Map shows VMAD attachments and fragment ownership. "
                    + "Papyrus call order and arbitrary code behavior are not "
                    + "inferred.",
                    _questId),
            };
            if (scriptCount == 0)
            {
                diagnostics.Add(new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Information,
                    "No attached scripts or fragments were identified for "
                    + "this quest.",
                    _questId));
            }

            return new SkyrimScriptMap(
                _questId,
                _nodes.Values.OrderBy(
                    node => node.Identifier,
                    StringComparer.Ordinal),
                _relationships,
                diagnostics.Append(new QuestReadDiagnostic(
                    QuestReadDiagnosticSeverity.Information,
                    $"Mapped {scriptCount} script(s) and {fragmentCount} "
                    + "fragment(s).",
                    _questId)));
        }

        private string ScriptId(string scriptName) =>
            $"script:{_sourcePlugin}:{scriptName.ToUpperInvariant()}";

        private IEnumerable<SkyrimTopologySourceIdentity> OwnerSources(
            string owner) =>
            _nodes.TryGetValue(owner, out var ownerNode)
                ? ownerNode.SourceIdentities
                : [];

        private SkyrimTopologySourceIdentity Identity(string identifier) =>
            new(
                identifier,
                _sourcePlugin,
                SkyrimTopologySourceScope.PresentInSelectedPlugin);

        private void AddRelationship(
            string source,
            SkyrimScriptMapRelationshipKind kind,
            string target)
        {
            var key = $"{source}|{kind}|{target}";
            if (_relationshipKeys.Add(key))
            {
                _relationships.Add(new SkyrimScriptMapRelationship(
                    source,
                    kind,
                    target));
            }
        }
    }
}
