using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.ReferenceFormat;
using System.Globalization;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimPluginDialogueAuditMapper
{
    public static SkyrimPluginDialogueAudit Map(
        ISkyrimModGetter source,
        IIdentityResolver? identityResolver = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var resolver = SkyrimCanonicalIdentityResolver.Wrap(identityResolver);
        var branches = source.DialogBranches.ToDictionary(
            value => value.FormKey,
            value => value);
        var sceneIdsByTopic = source.Scenes
            .SelectMany(scene => scene.Actions
                .Select(action => action.Topic.FormKeyNullable)
                .Where(key => key is { IsNull: false })
                .Select(key => (Topic: key!.Value, Scene: scene.FormKey)))
            .GroupBy(value => value.Topic)
            .ToDictionary(
                group => group.Key,
                group => group.Select(value => value.Scene.ToString())
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToArray());
        var selectedInfoTopics = source.DialogTopics
            .SelectMany(topic => topic.Responses.Select(info =>
                (Info: info.FormKey, Topic: (FormKey?)topic.FormKey)))
            .ToDictionary(value => value.Info, value => value.Topic);
        var infos = new List<SkyrimInfoInterpretation>();

        foreach (var topic in source.DialogTopics)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var index = 0; index < topic.Responses.Count; index++)
            {
                var info = topic.Responses[index];
                infos.Add(MapInfo(
                    source,
                    topic,
                    info,
                    index,
                    branches,
                    sceneIdsByTopic.GetValueOrDefault(topic.FormKey, []),
                    selectedInfoTopics,
                    resolver));
            }
        }

        var scenes = source.Scenes
            .Select(scene =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return MapScene(
                    scene,
                    source.ModKey.FileName.String,
                    resolver);
            })
            .ToArray();
        var diagnostics = infos.SelectMany(value => value.Diagnostics)
            .Concat(scenes.SelectMany(value => value.Diagnostics))
            .Prepend(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"Dialogue audit accounted for {infos.Count:N0} selected-plugin "
                    + $"INFO record(s) and {scenes.Length:N0} Scene record(s).",
                "DIALOGUE_AUDIT"))
            .ToArray();
        return new SkyrimPluginDialogueAudit(
            source.ModKey.FileName.String,
            infos,
            scenes,
            diagnostics);
    }

    private static SkyrimInfoInterpretation MapInfo(
        ISkyrimModGetter source,
        IDialogTopicGetter topic,
        IDialogResponsesGetter info,
        int dialLocalOrder,
        IReadOnlyDictionary<FormKey, IDialogBranchGetter> branches,
        IReadOnlyList<string> sceneIdentities,
        IReadOnlyDictionary<FormKey, FormKey?> selectedInfoTopics,
        IIdentityResolver resolver)
    {
        var diagnostics = new List<QuestReadDiagnostic>();
        var sourceId = info.FormKey.ToString();
        var questKey = NonNull(topic.Quest.FormKeyNullable);
        var branchKey = NonNull(topic.Branch.FormKeyNullable);
        var branchQuestKey = branchKey is { } branch
            && branches.TryGetValue(branch, out var branchRecord)
                ? NonNull(branchRecord.Quest.FormKeyNullable)
                : null;
        var owningQuest = questKey ?? branchQuestKey;
        var sharedResponseData = NonNull(info.ResponseData.FormKeyNullable);
        var shared = topic.Subtype == DialogTopic.SubtypeEnum.SharedInfo
            || sharedResponseData is not null;
        var ownership = new List<SkyrimInfoOwnershipKind>();
        if (questKey is not null || branchQuestKey is not null)
        {
            ownership.Add(SkyrimInfoOwnershipKind.Quest);
        }
        if (branchKey is not null)
        {
            ownership.Add(SkyrimInfoOwnershipKind.Branch);
        }
        if (sceneIdentities.Count > 0
            || topic.Category == DialogTopic.CategoryEnum.Scene)
        {
            ownership.Add(SkyrimInfoOwnershipKind.Scene);
        }
        if (shared)
        {
            ownership.Add(SkyrimInfoOwnershipKind.Shared);
        }

        var localQuest = owningQuest is { } owner
            && owner.ModKey == source.ModKey;
        SkyrimInfoGraphInclusionKind graphInclusion;
        string graphReason;
        if (localQuest)
        {
            graphInclusion = SkyrimInfoGraphInclusionKind.QuestLocal;
            graphReason = questKey is not null
                ? "Included through the DIAL record's selected-plugin quest ownership."
                : "Included through the DIAL record's selected-plugin branch ownership.";
        }
        else if (sceneIdentities.Count > 0
            || topic.Category == DialogTopic.CategoryEnum.Scene)
        {
            graphInclusion = SkyrimInfoGraphInclusionKind.SceneContainerOnly;
            graphReason = "Preserved under Scene ownership; it is not assigned to a quest-local dialogue graph without quest evidence.";
        }
        else if (shared)
        {
            graphInclusion = SkyrimInfoGraphInclusionKind.SharedWithoutQuestOwner;
            graphReason = "Preserved as shared INFO reuse; no quest-local owner is inferred.";
        }
        else if (owningQuest is not null || branchKey is not null)
        {
            ownership.Add(SkyrimInfoOwnershipKind.ExternalOrUnresolved);
            graphInclusion = SkyrimInfoGraphInclusionKind.ExternalOrUnresolvedOwner;
            graphReason = "The declared owner is external or unresolved and is not traversed by the explicit-plugin reader.";
        }
        else
        {
            ownership.Add(SkyrimInfoOwnershipKind.Unowned);
            graphInclusion = SkyrimInfoGraphInclusionKind.NoQuestEvidence;
            graphReason = "No quest, branch, or Scene evidence establishes a quest-local owner.";
        }

        if (graphInclusion != SkyrimInfoGraphInclusionKind.QuestLocal)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                graphReason,
                sourceId));
        }

        var previous = NonNull(info.PreviousDialog.FormKeyNullable);
        var predecessorStatus = previous is null
            ? SkyrimInterpretationStatus.Absent
            : selectedInfoTopics.TryGetValue(
                    previous.Value,
                    out var previousTopic)
                ? NonNull(previousTopic) == topic.FormKey
                    ? SkyrimInterpretationStatus.Resolved
                    : SkyrimInterpretationStatus.Partial
                : SkyrimInterpretationStatus.Unresolved;
        if (predecessorStatus == SkyrimInterpretationStatus.Unresolved)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                $"Previous INFO '{previous}' is recorded but is not available among selected-plugin INFO records.",
                sourceId));
        }
        else if (predecessorStatus == SkyrimInterpretationStatus.Partial)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                $"Previous INFO '{previous}' resolves to a different DIAL record. The link is preserved but is not treated as DIAL-local order.",
                sourceId));
        }

        var responseLines = info.Responses.Select((response, index) =>
        {
            var localized = SkyrimLocalizationMapper.Map(response.Text);
            return new SkyrimInfoResponseLine(
                index,
                response.ResponseNumber,
                localized.Text,
                localized.State,
                response.Emotion.ToString(),
                response.EmotionValue,
                ResolveIdentity(response.Sound.FormKey, resolver),
                response.Flags.ToString(),
                Normalize(response.ScriptNotes),
                Normalize(response.Edits),
                ResolveIdentity(
                    response.SpeakerIdleAnimation.FormKeyNullable,
                    resolver),
                ResolveIdentity(
                    response.ListenerIdleAnimation.FormKeyNullable,
                    resolver));
        }).ToArray();
        var localization = LocalizationStatus(responseLines);
        if (localization == SkyrimInterpretationStatus.Unresolved
            || localization == SkyrimInterpretationStatus.Partial)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                "One or more ordered response lines have unresolved localized text.",
                sourceId));
        }

        var outgoing = info.LinkTo.Select((value, index) =>
                new SkyrimInfoTopicContinuation(
                    index,
                    "LinkTo",
                    value.FormKey.ToString()))
            .ToList();
        if (NonNull(info.WalkAwayTopic.FormKeyNullable) is { } walkAway)
        {
            outgoing.Add(new SkyrimInfoTopicContinuation(
                outgoing.Count,
                "WalkAwayTopic",
                walkAway.ToString()));
        }
        if (outgoing.Count > 1)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                $"INFO exposes {outgoing.Count} topic continuations. All are preserved, but their priority and narrative meaning are not inferred.",
                sourceId));
        }

        var speaker = SpeakerEvidence(info, resolver);
        if (speaker.Status is SkyrimInterpretationStatus.Partial
            or SkyrimInterpretationStatus.Unresolved)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                $"Speaker evidence is {speaker.Kind}: {speaker.Description}",
                sourceId));
        }

        var conditionState = ConditionGroupState(info.Conditions);
        var decodedConditions = info.Conditions.Select((condition, index) =>
                new SkyrimConditionDecoder().Decode(
                    SkyrimQuestTopologyMapper.MapConditionEvidence(
                        condition,
                        index,
                        sourceId,
                        source.ModKey.FileName.String,
                        resolver)))
            .ToArray();
        var conditionStatus = decodedConditions.Length == 0
            ? SkyrimInterpretationStatus.Absent
            : decodedConditions.Any(value =>
                value.Outcome == ConditionSupportLevel.InvalidSourceData)
                ? SkyrimInterpretationStatus.Unresolved
                : decodedConditions.All(value =>
                    value.Outcome == ConditionSupportLevel.FullyRecognized)
                    && conditionState != "Contains OR grouping markers"
                    ? SkyrimInterpretationStatus.Resolved
                    : SkyrimInterpretationStatus.Partial;
        if (conditionStatus == SkyrimInterpretationStatus.Partial)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                "Condition source order and OR markers are preserved; nested Boolean meaning is not flattened or inferred.",
                sourceId));
        }
        var conditionReasons = decodedConditions
            .SelectMany(value => value.Capability?.BlockingReasons ?? [])
            .Select(value => value.Code.ToString())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        if (conditionReasons.Length > 0)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                conditionStatus == SkyrimInterpretationStatus.Unresolved
                    ? QuestReadDiagnosticSeverity.Warning
                    : QuestReadDiagnosticSeverity.Information,
                "Condition interpretation is not fully authorable: "
                    + string.Join(", ", conditionReasons)
                    + ". Raw condition evidence remains preserved.",
                sourceId));
        }

        var vmad = info.VirtualMachineAdapter;
        var vmadEvidence = MapVmad(vmad, resolver);
        if (vmad is not null)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                "VMAD attachment is present. Script and fragment identity is preserved without interpreting Papyrus behavior.",
                sourceId));
        }

        var topicText = SkyrimLocalizationMapper.Map(topic.Name);
        var prompt = SkyrimLocalizationMapper.Map(info.Prompt);
        var behaviorFlags = Enum.GetValues<DialogResponses.Flag>()
            .Where(flag => flag != 0
                && info.Flags?.Flags.HasFlag(flag) == true)
            .Select(flag => flag.ToString())
            .ToArray();
        var audioOutput = ResolveIdentity(
            info.AudioOutputOverride.FormKeyNullable,
            resolver);
        var referencedIdentities = responseLines.SelectMany(response => new[]
            {
                response.Sound,
                response.SpeakerIdleAnimation,
                response.ListenerIdleAnimation,
            })
            .Append(audioOutput)
            .Concat(vmadEvidence.Scripts.SelectMany(script =>
                script.Properties.SelectMany(property =>
                    property.ReferencedIdentities)))
            .Where(value => value is not null)
            .Cast<SkyrimInfoReferencedIdentity>()
            .ToArray();
        var referenceStatus = AggregateIdentityStatus(referencedIdentities);
        foreach (var unresolved in referencedIdentities.Where(value =>
                     value.Status == SkyrimInterpretationStatus.Unresolved))
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                $"Referenced identity '{unresolved.RawIdentity}' could not be resolved."
                    + (string.IsNullOrWhiteSpace(unresolved.Diagnostic)
                        ? string.Empty
                        : " " + unresolved.Diagnostic),
                sourceId));
        }

        var sharedStatus = sharedResponseData is null
            ? SkyrimInterpretationStatus.Absent
            : selectedInfoTopics.ContainsKey(sharedResponseData.Value)
                ? SkyrimInterpretationStatus.Resolved
                : SkyrimInterpretationStatus.Unresolved;
        if (sharedStatus == SkyrimInterpretationStatus.Unresolved)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                $"Shared response INFO '{sharedResponseData}' is recorded but is not available in the selected plugin.",
                sourceId));
        }

        var completeness = new SkyrimInfoCompleteness(
            graphInclusion == SkyrimInfoGraphInclusionKind.QuestLocal
                ? SkyrimInterpretationStatus.Resolved
                : graphInclusion == SkyrimInfoGraphInclusionKind.ExternalOrUnresolvedOwner
                    ? SkyrimInterpretationStatus.Unresolved
                    : SkyrimInterpretationStatus.Partial,
            predecessorStatus == SkyrimInterpretationStatus.Unresolved
                ? SkyrimInterpretationStatus.Unresolved
                : predecessorStatus == SkyrimInterpretationStatus.Partial
                    ? SkyrimInterpretationStatus.Partial
                    : SkyrimInterpretationStatus.Resolved,
            LocalizationStatus(prompt.State),
            localization,
            speaker.Status,
            conditionStatus,
            outgoing.Count switch
            {
                0 => SkyrimInterpretationStatus.Absent,
                1 => SkyrimInterpretationStatus.Resolved,
                _ => SkyrimInterpretationStatus.Partial,
            },
            sharedStatus,
            referenceStatus,
            vmadEvidence.StructuralStatus);

        return new SkyrimInfoInterpretation(
            sourceId,
            source.ModKey.FileName.String,
            info.EditorID,
            topic.FormKey.ToString(),
            topic.EditorID,
            topic.Category.ToString(),
            topic.Subtype.ToString(),
            owningQuest?.ToString(),
            branchKey?.ToString(),
            sceneIdentities,
            ownership,
            graphInclusion,
            graphReason,
            dialLocalOrder,
            previous?.ToString(),
            predecessorStatus,
            responseLines,
            outgoing,
            sharedResponseData?.ToString(),
            speaker.Kind,
            speaker.Identity,
            speaker.Display,
            speaker.Status,
            info.Conditions.Count,
            conditionState,
            conditionStatus,
            info.Flags?.Flags.HasFlag(DialogResponses.Flag.Goodbye) == true,
            vmad is not null,
            vmad?.Scripts.Count ?? 0,
            localization,
            completeness.Overall,
            diagnostics,
            topicText.Text,
            topicText.State,
            prompt.Text,
            prompt.State,
            behaviorFlags,
            info.Flags?.ResetHours,
            info.FavorLevel?.ToString(),
            info.MajorFlags.ToString(),
            info.IsDeleted,
            audioOutput,
            info.DATA.HasValue,
            info.UnknownData.Count,
            vmadEvidence,
            completeness);
    }

    private static SkyrimSceneInterpretation MapScene(
        ISceneGetter scene,
        string sourcePlugin,
        IIdentityResolver resolver)
    {
        var sourceId = scene.FormKey.ToString();
        var diagnostics = new List<QuestReadDiagnostic>();
        var actions = scene.Actions.Select((action, index) =>
            new SkyrimSceneActionInterpretation(
                index,
                action.Type.ToString(),
                string.IsNullOrWhiteSpace(action.Name)
                    ? $"{action.Type} action {index + 1}"
                    : action.Name,
                action.ActorID,
                action.HeadtrackActorID,
                action.StartPhase,
                action.EndPhase,
                NonNull(action.Topic.FormKeyNullable)?.ToString(),
                action.Packages.Select(value => value.FormKey.ToString())))
            .ToArray();
        var phases = scene.Phases.Select((phase, index) =>
            new SkyrimScenePhaseInterpretation(
                index,
                string.IsNullOrWhiteSpace(phase.Name)
                    ? $"Phase {index}"
                    : phase.Name,
                phase.StartConditions.Count,
                phase.CompletionConditions.Count,
                actions.Where(action =>
                        action.StartPhase == index
                        || action.EndPhase == index)
                    .Select(action => action.SourceOrder)))
            .ToArray();
        var conditions = scene.Conditions
            .Concat(scene.Phases.SelectMany(value => value.StartConditions))
            .Concat(scene.Phases.SelectMany(value => value.CompletionConditions))
            .ToArray();
        var stageEvidence = conditions
            .Where(value => value.Data.Function.ToString()
                is "GetStage" or "GetStageDone")
            .Select((value, index) => SkyrimQuestTopologyMapper
                .MapConditionEvidence(
                    value,
                    index,
                    sourceId,
                    sourcePlugin,
                    resolver)
                .Metadata.GetValueOrDefault("EngineExpression")
                ?? value.Data.Function.ToString())
            .ToArray();
        var vmad = scene.VirtualMachineAdapter;
        var scripts = vmad?.Scripts.Select(value => value.Name)
            .Concat(FragmentNames(vmad.ScriptFragments))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray() ?? [];
        var spatial = actions.Any(value => value.PackageIdentities.Count > 0)
            || conditions.Any(value => value.Data.Function.ToString()
                .Contains("Location", StringComparison.OrdinalIgnoreCase))
                ? SkyrimSceneSpatialSetupState.PackageOrLocationEvidencePresent
                : SkyrimSceneSpatialSetupState.Unknown;
        var spatialEvidence = actions
            .SelectMany(value => value.PackageIdentities)
            .Select(value => $"Package reference: {value}")
            .Concat(conditions
                .Where(value => value.Data.Function.ToString()
                    .Contains("Location", StringComparison.OrdinalIgnoreCase))
                .Select((value, index) => SkyrimQuestTopologyMapper
                    .MapConditionEvidence(
                        value,
                        index,
                        sourceId,
                        sourcePlugin,
                        resolver)
                    .Metadata.GetValueOrDefault("EngineExpression")
                    ?? value.Data.Function.ToString()))
            .ToArray();
        diagnostics.Add(new QuestReadDiagnostic(
            QuestReadDiagnosticSeverity.Information,
            SkyrimSceneInterpretation.CreationKitGuidance,
            sourceId));
        if (spatial == SkyrimSceneSpatialSetupState.PackageOrLocationEvidencePresent)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Warning,
                "Package or location evidence indicates spatial setup that Workbench cannot validate.",
                sourceId));
        }
        if (vmad is not null)
        {
            diagnostics.Add(new QuestReadDiagnostic(
                QuestReadDiagnosticSeverity.Information,
                "Scene VMAD scripts and fragments are identified without interpreting code behavior.",
                sourceId));
        }

        return new SkyrimSceneInterpretation(
            sourceId,
            sourcePlugin,
            scene.EditorID,
            NonNull(scene.Quest.FormKeyNullable)?.ToString(),
            scene.Flags?.ToString() ?? "None",
            scene.Actors.Select(value => checked((int)value.ID))
                .Concat(actions.SelectMany(value => new[]
                {
                    value.ActorAliasId,
                    value.HeadtrackAliasId,
                }).Where(value => value.HasValue).Select(value => value!.Value)),
            phases,
            actions,
            scene.Conditions.Count,
            stageEvidence,
            vmad is not null,
            scripts,
            spatial,
            spatialEvidence,
            SkyrimInterpretationStatus.Partial,
            diagnostics);
    }

    private static IEnumerable<string> FragmentNames(
        ISceneScriptFragmentsGetter? fragments)
    {
        if (fragments is null)
        {
            yield break;
        }
        if (fragments.OnBegin is { } begin)
        {
            yield return $"{begin.ScriptName}.{begin.FragmentName}";
        }
        if (fragments.OnEnd is { } end)
        {
            yield return $"{end.ScriptName}.{end.FragmentName}";
        }
        foreach (var phase in fragments.PhaseFragments)
        {
            yield return $"{phase.ScriptName}.{phase.FragmentName}";
        }
    }

    private static string ConditionGroupState(
        IReadOnlyList<IConditionGetter> conditions) => conditions.Count == 0
        ? "Absent"
        : conditions.Any(value => value.Flags.HasFlag(Condition.Flag.OR))
            ? "Contains OR grouping markers"
            : "Ordered AllOf sequence";

    private static SkyrimInterpretationStatus LocalizationStatus(
        IReadOnlyList<SkyrimInfoResponseLine> responses)
    {
        if (responses.Count == 0)
        {
            return SkyrimInterpretationStatus.Absent;
        }
        var unresolved = responses.Count(value =>
            value.LocalizationState == SkyrimLocalizationState.Unresolved);
        return unresolved == 0
            ? SkyrimInterpretationStatus.Resolved
            : unresolved == responses.Count
                ? SkyrimInterpretationStatus.Unresolved
                : SkyrimInterpretationStatus.Partial;
    }

    private static SkyrimInterpretationStatus LocalizationStatus(
        SkyrimLocalizationState state) => state switch
        {
            SkyrimLocalizationState.Absent => SkyrimInterpretationStatus.Absent,
            SkyrimLocalizationState.Resolved => SkyrimInterpretationStatus.Resolved,
            _ => SkyrimInterpretationStatus.Unresolved,
        };

    private static SkyrimInfoVmadEvidence MapVmad(
        IDialogResponsesAdapterGetter? adapter,
        IIdentityResolver resolver)
    {
        if (adapter is null)
        {
            return new SkyrimInfoVmadEvidence();
        }

        var scripts = adapter.Scripts.Select(script =>
            new SkyrimInfoAttachedScriptEvidence(
                script.Name,
                script.Flags.ToString(),
                script.Properties.Select(property =>
                    MapScriptProperty(property, resolver)))).ToArray();
        var fragments = new List<SkyrimInfoFragmentEvidence>();
        if (adapter.ScriptFragments is { } source)
        {
            AddFragment(fragments, "OnBegin", source, source.OnBegin);
            AddFragment(fragments, "OnEnd", source, source.OnEnd);
        }

        return new SkyrimInfoVmadEvidence(
            scripts,
            fragments,
            SkyrimInterpretationStatus.Partial);
    }

    private static void AddFragment(
        ICollection<SkyrimInfoFragmentEvidence> target,
        string slot,
        IScriptFragmentsGetter owner,
        IScriptFragmentGetter? fragment)
    {
        if (fragment is null)
        {
            return;
        }

        target.Add(new SkyrimInfoFragmentEvidence(
            slot,
            Normalize(owner.FileName),
            Normalize(fragment.ScriptName),
            Normalize(fragment.FragmentName),
            fragment.ExtraBindDataVersion));
    }

    private static SkyrimInfoScriptPropertyEvidence MapScriptProperty(
        IScriptPropertyGetter property,
        IIdentityResolver resolver)
    {
        var references = new List<SkyrimInfoReferencedIdentity>();
        string value = property switch
        {
            IScriptBoolPropertyGetter item => item.Data.ToString(),
            IScriptIntPropertyGetter item => item.Data.ToString(
                CultureInfo.InvariantCulture),
            IScriptFloatPropertyGetter item => item.Data.ToString(
                CultureInfo.InvariantCulture),
            IScriptStringPropertyGetter item => item.Data,
            IScriptBoolListPropertyGetter item => string.Join(", ", item.Data),
            IScriptIntListPropertyGetter item => string.Join(", ", item.Data),
            IScriptFloatListPropertyGetter item => string.Join(", ",
                item.Data.Select(number => number.ToString(
                    CultureInfo.InvariantCulture))),
            IScriptStringListPropertyGetter item => string.Join(", ", item.Data),
            IScriptObjectPropertyGetter item => ObjectProperty(
                item,
                resolver,
                references),
            IScriptObjectListPropertyGetter item => string.Join(", ",
                item.Objects.Select(value => ObjectProperty(
                    value,
                    resolver,
                    references))),
            _ => "[Uninterpreted property value]",
        };
        return new SkyrimInfoScriptPropertyEvidence(
            property.Name,
            PropertyKind(property),
            value,
            property.Flags.ToString(),
            references);
    }

    private static string PropertyKind(IScriptPropertyGetter property) =>
        property switch
        {
            IScriptBoolPropertyGetter => "Boolean",
            IScriptIntPropertyGetter => "Integer",
            IScriptFloatPropertyGetter => "Float",
            IScriptStringPropertyGetter => "String",
            IScriptObjectPropertyGetter => "Object",
            IScriptBoolListPropertyGetter => "Boolean list",
            IScriptIntListPropertyGetter => "Integer list",
            IScriptFloatListPropertyGetter => "Float list",
            IScriptStringListPropertyGetter => "String list",
            IScriptObjectListPropertyGetter => "Object list",
            _ => property.GetType().Name,
        };

    private static string ObjectProperty(
        IScriptObjectPropertyGetter property,
        IIdentityResolver resolver,
        ICollection<SkyrimInfoReferencedIdentity> references)
    {
        var identity = ResolveIdentity(property.Object.FormKey, resolver);
        if (identity is not null)
        {
            references.Add(identity);
            return identity.DisplayLabel is { Length: > 0 } label
                ? $"{label} ({identity.RawIdentity}); alias {property.Alias}"
                : $"{identity.RawIdentity}; alias {property.Alias}";
        }

        return $"No object; alias {property.Alias}";
    }

    private static SkyrimInfoReferencedIdentity? ResolveIdentity(
        FormKey? formKey,
        IIdentityResolver resolver)
    {
        var key = NonNull(formKey);
        if (key is null)
        {
            return null;
        }

        var raw = key.Value.ToString();
        var resolution = resolver is IDetailedIdentityResolver detailed
            ? detailed.Resolve(raw)
            : resolver.TryResolve(raw, out var identity)
                ? new IdentityResolutionResult(
                    raw,
                    identity.Identity.SourcePluginName,
                    IdentityResolutionState.Resolved,
                    identity)
                : new IdentityResolutionResult(
                    raw,
                    key.Value.ModKey.FileName.String,
                    IdentityResolutionState.UnresolvedIdentity);
        return new SkyrimInfoReferencedIdentity(
            raw,
            resolution.Identity?.HumanReadableLabel,
            resolution.Identity is null
                ? SkyrimInterpretationStatus.Unresolved
                : SkyrimInterpretationStatus.Resolved,
            resolution.Diagnostic);
    }

    private static SkyrimInterpretationStatus AggregateIdentityStatus(
        IReadOnlyCollection<SkyrimInfoReferencedIdentity> identities)
    {
        if (identities.Count == 0)
        {
            return SkyrimInterpretationStatus.Absent;
        }

        var unresolved = identities.Count(value =>
            value.Status == SkyrimInterpretationStatus.Unresolved);
        return unresolved == 0
            ? SkyrimInterpretationStatus.Resolved
            : unresolved == identities.Count
                ? SkyrimInterpretationStatus.Unresolved
                : SkyrimInterpretationStatus.Partial;
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static SpeakerResult SpeakerEvidence(
        IDialogResponsesGetter info,
        IIdentityResolver resolver)
    {
        if (NonNull(info.Speaker.FormKeyNullable) is { } explicitSpeaker)
        {
            var raw = explicitSpeaker.ToString();
            var resolution = resolver is IDetailedIdentityResolver detailed
                ? detailed.Resolve(raw)
                : resolver.TryResolve(raw, out var identity)
                    ? new IdentityResolutionResult(
                        raw,
                        identity.Identity.SourcePluginName,
                        IdentityResolutionState.Resolved,
                        identity)
                    : new IdentityResolutionResult(
                        raw,
                        explicitSpeaker.ModKey.FileName.String,
                        IdentityResolutionState.UnresolvedIdentity);
            return resolution.Identity is { } resolved
                ? new SpeakerResult(
                    SkyrimInfoSpeakerEvidenceKind.ExplicitNpc,
                    raw,
                    resolved.HumanReadableLabel,
                    SkyrimInterpretationStatus.Resolved,
                    "Explicit INFO speaker resolved.")
                : new SpeakerResult(
                    SkyrimInfoSpeakerEvidenceKind.Unresolved,
                    raw,
                    null,
                    SkyrimInterpretationStatus.Unresolved,
                    "The explicit INFO speaker identity could not be resolved.");
        }

        var evidence = info.Conditions.Select(value =>
                value.Data.Function.ToString())
            .Where(value => value is "GetIsAliasRef" or "GetIsID")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (evidence.Length > 1)
        {
            return new SpeakerResult(
                SkyrimInfoSpeakerEvidenceKind.Ambiguous,
                null,
                null,
                SkyrimInterpretationStatus.Partial,
                "Multiple supported condition forms could constrain a speaker; no single speaker is inferred.");
        }
        if (evidence.Length == 1)
        {
            return new SpeakerResult(
                evidence[0] == "GetIsAliasRef"
                    ? SkyrimInfoSpeakerEvidenceKind.QuestAliasCondition
                    : SkyrimInfoSpeakerEvidenceKind.IdentityCondition,
                null,
                null,
                SkyrimInterpretationStatus.Partial,
                "A condition provides speaker-related evidence, but condition truth is not treated as definitive ownership.");
        }
        return new SpeakerResult(
            SkyrimInfoSpeakerEvidenceKind.None,
            null,
            null,
            SkyrimInterpretationStatus.Absent,
            "No explicit speaker evidence is present.");
    }

    private static FormKey? NonNull(FormKey? value) =>
        value is { IsNull: false } ? value : null;

    private sealed record SpeakerResult(
        SkyrimInfoSpeakerEvidenceKind Kind,
        string? Identity,
        string? Display,
        SkyrimInterpretationStatus Status,
        string Description);
}
