using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum SkyrimInterpretationStatus
{
    NotApplicable,
    Absent,
    Resolved,
    Partial,
    Unresolved,
}

public enum SkyrimInfoOwnershipKind
{
    Quest,
    Branch,
    Scene,
    Shared,
    ExternalOrUnresolved,
    Unowned,
}

public enum SkyrimInfoGraphInclusionKind
{
    QuestLocal,
    SceneContainerOnly,
    SharedWithoutQuestOwner,
    ExternalOrUnresolvedOwner,
    NoQuestEvidence,
}

public enum SkyrimInfoSpeakerEvidenceKind
{
    None,
    ExplicitNpc,
    QuestAliasCondition,
    IdentityCondition,
    Ambiguous,
    Unresolved,
}

public enum SkyrimSceneSpatialSetupState
{
    Unknown,
    PackageOrLocationEvidencePresent,
}

public sealed record SkyrimInfoReferencedIdentity(
    string RawIdentity,
    string? DisplayLabel,
    SkyrimInterpretationStatus Status,
    string? Diagnostic = null);

public sealed record SkyrimInfoScriptPropertyEvidence
{
    public SkyrimInfoScriptPropertyEvidence(
        string name,
        string valueKind,
        string valueDisplay,
        string flags,
        IEnumerable<SkyrimInfoReferencedIdentity>? referencedIdentities = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(valueKind);
        Name = name;
        ValueKind = valueKind;
        ValueDisplay = valueDisplay;
        Flags = flags;
        ReferencedIdentities = Array.AsReadOnly(
            (referencedIdentities ?? []).ToArray());
    }

    public string Name { get; }
    public string ValueKind { get; }
    public string ValueDisplay { get; }
    public string Flags { get; }
    public IReadOnlyList<SkyrimInfoReferencedIdentity> ReferencedIdentities { get; }
}

public sealed record SkyrimInfoAttachedScriptEvidence
{
    public SkyrimInfoAttachedScriptEvidence(
        string name,
        string flags,
        IEnumerable<SkyrimInfoScriptPropertyEvidence>? properties = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Flags = flags;
        Properties = Array.AsReadOnly((properties ?? []).ToArray());
    }

    public string Name { get; }
    public string Flags { get; }
    public IReadOnlyList<SkyrimInfoScriptPropertyEvidence> Properties { get; }
}

public sealed record SkyrimInfoFragmentEvidence(
    string Slot,
    string? FileName,
    string? ScriptName,
    string? FragmentName,
    sbyte ExtraBindDataVersion);

public sealed record SkyrimInfoVmadEvidence
{
    public SkyrimInfoVmadEvidence(
        IEnumerable<SkyrimInfoAttachedScriptEvidence>? scripts = null,
        IEnumerable<SkyrimInfoFragmentEvidence>? fragments = null,
        SkyrimInterpretationStatus structuralStatus =
            SkyrimInterpretationStatus.Absent)
    {
        Scripts = Array.AsReadOnly((scripts ?? []).ToArray());
        Fragments = Array.AsReadOnly((fragments ?? []).ToArray());
        StructuralStatus = structuralStatus;
    }

    public IReadOnlyList<SkyrimInfoAttachedScriptEvidence> Scripts { get; }
    public IReadOnlyList<SkyrimInfoFragmentEvidence> Fragments { get; }
    public SkyrimInterpretationStatus StructuralStatus { get; }
    public bool IsPresent => StructuralStatus != SkyrimInterpretationStatus.Absent;
    public string Summary => !IsPresent
        ? "No VMAD attachment"
        : $"{Scripts.Count} script(s), {Fragments.Count} fragment(s); behavior is not interpreted";
}

public sealed record SkyrimInfoCompleteness(
    SkyrimInterpretationStatus Ownership,
    SkyrimInterpretationStatus Ordering,
    SkyrimInterpretationStatus Prompt,
    SkyrimInterpretationStatus Responses,
    SkyrimInterpretationStatus Speaker,
    SkyrimInterpretationStatus Conditions,
    SkyrimInterpretationStatus Continuations,
    SkyrimInterpretationStatus SharedResponseData,
    SkyrimInterpretationStatus ReferencedIdentities,
    SkyrimInterpretationStatus Vmad)
{
    public SkyrimInterpretationStatus Overall =>
        new[]
        {
            Ownership,
            Ordering,
            Prompt,
            Responses,
            Speaker,
            Conditions,
            Continuations,
            SharedResponseData,
            ReferencedIdentities,
            Vmad,
        }.Any(value => value == SkyrimInterpretationStatus.Unresolved)
            ? SkyrimInterpretationStatus.Unresolved
            : new[]
            {
                Ownership,
                Ordering,
                Prompt,
                Responses,
                Speaker,
                Conditions,
                Continuations,
                SharedResponseData,
                ReferencedIdentities,
                Vmad,
            }.Any(value => value == SkyrimInterpretationStatus.Partial)
                ? SkyrimInterpretationStatus.Partial
                : SkyrimInterpretationStatus.Resolved;
}

public sealed record SkyrimInfoResponseLine
{
    public SkyrimInfoResponseLine(
        int sourceOrder,
        byte responseNumber,
        string? text,
        SkyrimLocalizationState localizationState,
        string emotion,
        uint emotionValue,
        SkyrimInfoReferencedIdentity? sound = null,
        string flags = "None",
        string? scriptNotes = null,
        string? edits = null,
        SkyrimInfoReferencedIdentity? speakerIdleAnimation = null,
        SkyrimInfoReferencedIdentity? listenerIdleAnimation = null)
    {
        SourceOrder = sourceOrder;
        ResponseNumber = responseNumber;
        Text = text;
        LocalizationState = localizationState;
        Emotion = emotion;
        EmotionValue = emotionValue;
        Sound = sound;
        Flags = flags;
        ScriptNotes = scriptNotes;
        Edits = edits;
        SpeakerIdleAnimation = speakerIdleAnimation;
        ListenerIdleAnimation = listenerIdleAnimation;
    }

    public int SourceOrder { get; }

    public byte ResponseNumber { get; }

    public string? Text { get; }

    public SkyrimLocalizationState LocalizationState { get; }

    public string Emotion { get; }

    public uint EmotionValue { get; }

    public SkyrimInfoReferencedIdentity? Sound { get; }

    public string Flags { get; }

    public string? ScriptNotes { get; }

    public string? Edits { get; }

    public SkyrimInfoReferencedIdentity? SpeakerIdleAnimation { get; }

    public SkyrimInfoReferencedIdentity? ListenerIdleAnimation { get; }
}

public sealed record SkyrimInfoTopicContinuation(
    int SourceOrder,
    string RelationshipKind,
    string TargetIdentity);

public sealed record SkyrimInfoInterpretation
{
    public SkyrimInfoInterpretation(
        string sourceIdentity,
        string sourcePlugin,
        string? editorId,
        string topicIdentity,
        string? topicEditorId,
        string topicCategory,
        string topicSubtype,
        string? questIdentity,
        string? branchIdentity,
        IEnumerable<string> sceneIdentities,
        IEnumerable<SkyrimInfoOwnershipKind> ownership,
        SkyrimInfoGraphInclusionKind graphInclusion,
        string graphInclusionReason,
        int dialLocalOrder,
        string? previousInfoIdentity,
        SkyrimInterpretationStatus predecessorStatus,
        IEnumerable<SkyrimInfoResponseLine> responseLines,
        IEnumerable<SkyrimInfoTopicContinuation> topicContinuations,
        string? sharedResponseDataIdentity,
        SkyrimInfoSpeakerEvidenceKind speakerEvidence,
        string? speakerIdentity,
        string? speakerDisplay,
        SkyrimInterpretationStatus speakerStatus,
        int conditionCount,
        string conditionGroupState,
        SkyrimInterpretationStatus conditionStatus,
        bool isGoodbye,
        bool hasVirtualMachineAdapter,
        int attachedScriptCount,
        SkyrimInterpretationStatus localizationStatus,
        SkyrimInterpretationStatus completenessStatus,
        IEnumerable<QuestReadDiagnostic> diagnostics,
        string? topicText = null,
        SkyrimLocalizationState topicTextLocalizationState =
            SkyrimLocalizationState.Absent,
        string? prompt = null,
        SkyrimLocalizationState promptLocalizationState =
            SkyrimLocalizationState.Absent,
        IEnumerable<string>? behaviorFlags = null,
        float? resetHours = null,
        string? favorLevel = null,
        string majorFlags = "None",
        bool isDeleted = false,
        SkyrimInfoReferencedIdentity? audioOutputOverride = null,
        bool hasRawData = false,
        int uninterpretedDataCount = 0,
        SkyrimInfoVmadEvidence? vmadEvidence = null,
        SkyrimInfoCompleteness? completeness = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePlugin);
        ArgumentException.ThrowIfNullOrWhiteSpace(topicIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(graphInclusionReason);
        SourceIdentity = sourceIdentity;
        SourcePlugin = sourcePlugin;
        EditorId = editorId;
        TopicIdentity = topicIdentity;
        TopicEditorId = topicEditorId;
        TopicCategory = topicCategory;
        TopicSubtype = topicSubtype;
        QuestIdentity = questIdentity;
        BranchIdentity = branchIdentity;
        SceneIdentities = ReadOnly(sceneIdentities);
        Ownership = ReadOnly(ownership.Distinct().OrderBy(value => value));
        GraphInclusion = graphInclusion;
        GraphInclusionReason = graphInclusionReason;
        DialLocalOrder = dialLocalOrder;
        PreviousInfoIdentity = previousInfoIdentity;
        PredecessorStatus = predecessorStatus;
        ResponseLines = ReadOnly(responseLines.OrderBy(value => value.SourceOrder));
        TopicContinuations = ReadOnly(topicContinuations);
        SharedResponseDataIdentity = sharedResponseDataIdentity;
        SpeakerEvidence = speakerEvidence;
        SpeakerIdentity = speakerIdentity;
        SpeakerDisplay = speakerDisplay;
        SpeakerStatus = speakerStatus;
        ConditionCount = conditionCount;
        ConditionGroupState = conditionGroupState;
        ConditionStatus = conditionStatus;
        IsGoodbye = isGoodbye;
        HasVirtualMachineAdapter = hasVirtualMachineAdapter;
        AttachedScriptCount = attachedScriptCount;
        LocalizationStatus = localizationStatus;
        CompletenessStatus = completenessStatus;
        Diagnostics = ReadOnly(diagnostics);
        TopicText = topicText;
        TopicTextLocalizationState = topicTextLocalizationState;
        Prompt = prompt;
        PromptLocalizationState = promptLocalizationState;
        BehaviorFlags = ReadOnly(behaviorFlags ?? []);
        ResetHours = resetHours;
        FavorLevel = favorLevel;
        MajorFlags = majorFlags;
        IsDeleted = isDeleted;
        AudioOutputOverride = audioOutputOverride;
        HasRawData = hasRawData;
        UninterpretedDataCount = uninterpretedDataCount;
        VmadEvidence = vmadEvidence ?? new SkyrimInfoVmadEvidence();
        Completeness = completeness ?? new SkyrimInfoCompleteness(
            CompletenessStatus,
            PredecessorStatus,
            SkyrimInterpretationStatus.Absent,
            LocalizationStatus,
            SpeakerStatus,
            ConditionStatus,
            TopicContinuations.Count == 0
                ? SkyrimInterpretationStatus.Absent
                : SkyrimInterpretationStatus.Partial,
            SharedResponseDataIdentity is null
                ? SkyrimInterpretationStatus.Absent
                : SkyrimInterpretationStatus.Partial,
            SkyrimInterpretationStatus.Absent,
            HasVirtualMachineAdapter
                ? SkyrimInterpretationStatus.Partial
                : SkyrimInterpretationStatus.Absent);
    }

    public string SourceIdentity { get; }
    public string SourcePlugin { get; }
    public string? EditorId { get; }
    public string TopicIdentity { get; }
    public string? TopicEditorId { get; }
    public string TopicCategory { get; }
    public string TopicSubtype { get; }
    public string? QuestIdentity { get; }
    public string? BranchIdentity { get; }
    public IReadOnlyList<string> SceneIdentities { get; }
    public IReadOnlyList<SkyrimInfoOwnershipKind> Ownership { get; }
    public SkyrimInfoGraphInclusionKind GraphInclusion { get; }
    public string GraphInclusionReason { get; }
    public int DialLocalOrder { get; }
    public string? PreviousInfoIdentity { get; }
    public SkyrimInterpretationStatus PredecessorStatus { get; }
    public IReadOnlyList<SkyrimInfoResponseLine> ResponseLines { get; }
    public IReadOnlyList<SkyrimInfoTopicContinuation> TopicContinuations { get; }
    public IReadOnlyList<string> OutgoingTopicIdentities => Array.AsReadOnly(
        TopicContinuations.Select(value => value.TargetIdentity).ToArray());
    public bool OutgoingTopicOrderIsProven => false;
    public string? SharedResponseDataIdentity { get; }
    public bool ReusesSharedResponseData => SharedResponseDataIdentity is not null;
    public SkyrimInfoSpeakerEvidenceKind SpeakerEvidence { get; }
    public string? SpeakerIdentity { get; }
    public string? SpeakerDisplay { get; }
    public SkyrimInterpretationStatus SpeakerStatus { get; }
    public int ConditionCount { get; }
    public string ConditionGroupState { get; }
    public SkyrimInterpretationStatus ConditionStatus { get; }
    public bool IsGoodbye { get; }
    public bool HasStructuralTerminalShape => OutgoingTopicIdentities.Count == 0;
    public bool IsProvenTerminal => false;
    public string TerminalStatus => IsGoodbye
        ? OutgoingTopicIdentities.Count == 0
            ? "Goodbye flag present; no continuation is mapped, but terminal completeness is structural."
            : "Goodbye flag present alongside continuation evidence."
        : OutgoingTopicIdentities.Count == 0
            ? "No continuation is mapped; terminal shape is structural, not proven complete."
            : "Continuation evidence is present.";
    public bool HasVirtualMachineAdapter { get; }
    public int AttachedScriptCount { get; }
    public SkyrimInterpretationStatus LocalizationStatus { get; }
    public SkyrimInterpretationStatus CompletenessStatus { get; }
    public IReadOnlyList<QuestReadDiagnostic> Diagnostics { get; }
    public string? TopicText { get; }
    public SkyrimLocalizationState TopicTextLocalizationState { get; }
    public string? Prompt { get; }
    public SkyrimLocalizationState PromptLocalizationState { get; }
    public IReadOnlyList<string> BehaviorFlags { get; }
    public IReadOnlyList<string> BehaviorLabels => Array.AsReadOnly(
        BehaviorFlags.Select(HumanizeBehaviorFlag).ToArray());
    public string BehaviorFlagsDisplay => BehaviorFlags.Count == 0
        ? "None"
        : string.Join(", ", BehaviorLabels);
    public float? ResetHours { get; }
    public string? FavorLevel { get; }
    public string MajorFlags { get; }
    public bool IsDeleted { get; }
    public SkyrimInfoReferencedIdentity? AudioOutputOverride { get; }
    public bool HasRawData { get; }
    public int UninterpretedDataCount { get; }
    public SkyrimInfoVmadEvidence VmadEvidence { get; }
    public SkyrimInfoCompleteness Completeness { get; }
    public string BehaviorSummary => string.Join(", ", new[]
    {
        BehaviorFlagsDisplay,
        ResetHours is { } hours ? $"Reset: {hours:G} hours" : null,
        FavorLevel is { Length: > 0 } favor ? $"Favor: {favor}" : null,
    }.Where(value => value is not null));

    private static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> values) =>
        Array.AsReadOnly(values.ToArray());

    private static string HumanizeBehaviorFlag(string value) => value switch
    {
        "SayOnce" => "Say Once",
        "RandomEnd" => "Random End",
        "InvisibleContinue" => "Invisible Continue",
        "WalkAway" => "Walk Away",
        "WalkAwayInvisibleInMenu" => "Walk Away Invisible In Menu",
        "ForceSubtitle" => "Force Subtitle",
        "CanMoveWhileGreeting" => "Can Move While Greeting",
        "NoLipFile" => "No LIP File",
        "RequiresPostProcessing" => "Requires Post Processing",
        "AudioOutputOverride" => "Audio Output Override",
        "SpendsFavorPoints" => "Spends Favor Points",
        _ => value,
    };
}

public sealed record SkyrimScenePhaseInterpretation
{
    public SkyrimScenePhaseInterpretation(
        int sourceOrder,
        string displayLabel,
        int startConditionCount,
        int completionConditionCount,
        IEnumerable<int> actionOrders)
    {
        SourceOrder = sourceOrder;
        DisplayLabel = displayLabel;
        StartConditionCount = startConditionCount;
        CompletionConditionCount = completionConditionCount;
        ActionOrders = Array.AsReadOnly(actionOrders.Order().ToArray());
    }

    public int SourceOrder { get; }
    public string DisplayLabel { get; }
    public int StartConditionCount { get; }
    public int CompletionConditionCount { get; }
    public IReadOnlyList<int> ActionOrders { get; }
}

public sealed record SkyrimSceneActionInterpretation
{
    public SkyrimSceneActionInterpretation(
        int sourceOrder,
        string actionType,
        string displayLabel,
        int? actorAliasId,
        int? headtrackAliasId,
        uint? startPhase,
        uint? endPhase,
        string? topicIdentity,
        IEnumerable<string> packageIdentities)
    {
        SourceOrder = sourceOrder;
        ActionType = actionType;
        DisplayLabel = displayLabel;
        ActorAliasId = actorAliasId;
        HeadtrackAliasId = headtrackAliasId;
        StartPhase = startPhase;
        EndPhase = endPhase;
        TopicIdentity = topicIdentity;
        PackageIdentities = Array.AsReadOnly(packageIdentities.ToArray());
    }

    public int SourceOrder { get; }
    public string ActionType { get; }
    public string DisplayLabel { get; }
    public int? ActorAliasId { get; }
    public int? HeadtrackAliasId { get; }
    public uint? StartPhase { get; }
    public uint? EndPhase { get; }
    public string? TopicIdentity { get; }
    public IReadOnlyList<string> PackageIdentities { get; }
    public string PackageSummary => PackageIdentities.Count == 0
        ? "No package reference"
        : string.Join(", ", PackageIdentities);
}

public sealed record SkyrimSceneInterpretation
{
    public const string CreationKitGuidance =
        "Scene structure is read-only. Spatial setup, packages, markers, "
        + "navmesh-dependent behavior, and final Scene authoring must be "
        + "completed and validated in Creation Kit.";

    public SkyrimSceneInterpretation(
        string sourceIdentity,
        string sourcePlugin,
        string? editorId,
        string? questIdentity,
        string flags,
        IEnumerable<int> actorAliasIds,
        IEnumerable<SkyrimScenePhaseInterpretation> phases,
        IEnumerable<SkyrimSceneActionInterpretation> actions,
        int startConditionCount,
        IEnumerable<string> stageRelationshipEvidence,
        bool hasVirtualMachineAdapter,
        IEnumerable<string> scriptOrFragmentNames,
        SkyrimSceneSpatialSetupState spatialSetupState,
        IEnumerable<string> spatialSetupEvidence,
        SkyrimInterpretationStatus completenessStatus,
        IEnumerable<QuestReadDiagnostic> diagnostics)
    {
        SourceIdentity = sourceIdentity;
        SourcePlugin = sourcePlugin;
        EditorId = editorId;
        QuestIdentity = questIdentity;
        Flags = flags;
        ActorAliasIds = Array.AsReadOnly(actorAliasIds.Distinct().Order().ToArray());
        Phases = Array.AsReadOnly(phases.OrderBy(value => value.SourceOrder).ToArray());
        Actions = Array.AsReadOnly(actions.OrderBy(value => value.SourceOrder).ToArray());
        StartConditionCount = startConditionCount;
        StageRelationshipEvidence = Array.AsReadOnly(stageRelationshipEvidence.ToArray());
        HasVirtualMachineAdapter = hasVirtualMachineAdapter;
        ScriptOrFragmentNames = Array.AsReadOnly(scriptOrFragmentNames.ToArray());
        SpatialSetupState = spatialSetupState;
        SpatialSetupEvidence = Array.AsReadOnly(
            spatialSetupEvidence.ToArray());
        CompletenessStatus = completenessStatus;
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
    }

    public string SourceIdentity { get; }
    public string SourcePlugin { get; }
    public string? EditorId { get; }
    public string? QuestIdentity { get; }
    public string Flags { get; }
    public IReadOnlyList<int> ActorAliasIds { get; }
    public IReadOnlyList<SkyrimScenePhaseInterpretation> Phases { get; }
    public IReadOnlyList<SkyrimSceneActionInterpretation> Actions { get; }
    public int StartConditionCount { get; }
    public IReadOnlyList<string> StageRelationshipEvidence { get; }
    public bool HasVirtualMachineAdapter { get; }
    public IReadOnlyList<string> ScriptOrFragmentNames { get; }
    public SkyrimSceneSpatialSetupState SpatialSetupState { get; }
    public IReadOnlyList<string> SpatialSetupEvidence { get; }
    public SkyrimInterpretationStatus CompletenessStatus { get; }
    public IReadOnlyList<QuestReadDiagnostic> Diagnostics { get; }
    public string AuthoringGuidance => CreationKitGuidance;
}

public sealed class SkyrimPluginDialogueAudit
{
    private readonly IReadOnlyDictionary<string, SkyrimInfoInterpretation> _infos;
    private readonly IReadOnlyDictionary<string, SkyrimSceneInterpretation> _scenes;

    public SkyrimPluginDialogueAudit(
        string sourcePlugin,
        IEnumerable<SkyrimInfoInterpretation> infos,
        IEnumerable<SkyrimSceneInterpretation> scenes,
        IEnumerable<QuestReadDiagnostic> diagnostics)
    {
        SourcePlugin = sourcePlugin;
        _infos = new ReadOnlyDictionary<string, SkyrimInfoInterpretation>(
            infos.OrderBy(value => value.SourceIdentity, StringComparer.Ordinal)
                .ToDictionary(value => value.SourceIdentity, StringComparer.Ordinal));
        _scenes = new ReadOnlyDictionary<string, SkyrimSceneInterpretation>(
            scenes.OrderBy(value => value.SourceIdentity, StringComparer.Ordinal)
                .ToDictionary(value => value.SourceIdentity, StringComparer.Ordinal));
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
    }

    public static SkyrimPluginDialogueAudit Empty(string sourcePlugin) =>
        new(sourcePlugin, [], [], []);

    public string SourcePlugin { get; }
    public IReadOnlyList<SkyrimInfoInterpretation> Infos =>
        Array.AsReadOnly(_infos.Values.ToArray());
    public IReadOnlyList<SkyrimSceneInterpretation> Scenes =>
        Array.AsReadOnly(_scenes.Values.ToArray());
    public IReadOnlyList<QuestReadDiagnostic> Diagnostics { get; }
    public bool TryGetInfo(string identity, out SkyrimInfoInterpretation? info) =>
        _infos.TryGetValue(identity, out info);
    public bool TryGetScene(string identity, out SkyrimSceneInterpretation? scene) =>
        _scenes.TryGetValue(identity, out scene);
}
