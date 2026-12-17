namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimQuestDetails
{
    public SkyrimQuestDetails(
        string sourceFormKey,
        string sourcePlugin,
        string? editorId,
        byte priority,
        string questFlags,
        string? eventType,
        int aliasCount,
        int stageCount,
        int dialogueBranchCount,
        int dialogueTopicCount,
        int referencedSceneCount,
        bool hasVirtualMachineAdapter,
        int attachedScriptCount,
        SkyrimLocalizationState displayNameLocalizationState,
        SkyrimLocalizationState stageLogLocalizationState,
        IEnumerable<QuestReadDiagnostic> diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFormKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePlugin);
        ArgumentNullException.ThrowIfNull(diagnostics);

        SourceFormKey = sourceFormKey;
        SourcePlugin = sourcePlugin;
        EditorId = editorId;
        Priority = priority;
        QuestFlags = questFlags;
        EventType = eventType;
        AliasCount = aliasCount;
        StageCount = stageCount;
        DialogueBranchCount = dialogueBranchCount;
        DialogueTopicCount = dialogueTopicCount;
        ReferencedSceneCount = referencedSceneCount;
        HasVirtualMachineAdapter = hasVirtualMachineAdapter;
        AttachedScriptCount = attachedScriptCount;
        DisplayNameLocalizationState = displayNameLocalizationState;
        StageLogLocalizationState = stageLogLocalizationState;
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
    }

    public string SourceFormKey { get; }

    public string SourcePlugin { get; }

    public string? EditorId { get; }

    public byte Priority { get; }

    public string QuestFlags { get; }

    public string? EventType { get; }

    public int AliasCount { get; }

    public int StageCount { get; }

    public int DialogueBranchCount { get; }

    public int DialogueTopicCount { get; }

    public int ReferencedSceneCount { get; }

    public bool HasVirtualMachineAdapter { get; }

    public int AttachedScriptCount { get; }

    public bool HasAttachedScripts => AttachedScriptCount > 0;

    public SkyrimLocalizationState DisplayNameLocalizationState { get; }

    public SkyrimLocalizationState StageLogLocalizationState { get; }

    public IReadOnlyList<QuestReadDiagnostic> Diagnostics { get; }
}
