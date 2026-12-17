namespace NarrativeWorkbench.Authoring;

public enum GraphInteractionMode
{
    View,
    Edit,
}

public enum AuthoringChangeState
{
    Unchanged,
    Modified,
    New,
    MarkedForDeletion,
}

public enum AuthoringDocumentState
{
    Draft,
}

public enum AuthoringNodeKind
{
    DialogueEntry,
    DialogueMenu,
    NpcResponse,
    PlayerChoice,
    Condition,
    QuestStageReference,
    SceneTransition,
    ScriptOrFragment,
    Terminal,
    Unresolved,
}

public enum AuthoringPinDirection
{
    Input,
    Output,
}

public enum AuthoringPinSemantic
{
    Flow,
    Start,
    PresentedBy,
    Continue,
    SelectedPath,
    Pass,
    Fail,
    Trigger,
    Complete,
    Gate,
    ContinueIntoTopic,
    SceneIntoTopic,
    EnterMenu,
    ReturnToMenu,
    AppliesTo,
    Conditions,
    EndFlow,
}

[Flags]
public enum DialogueEntryRole
{
    Unknown = 0,
    BranchRoot = 1,
    ContinuationEntry = 2,
    SceneEntry = 4,
    SharedEntry = 8,
}

public enum AuthoringSourcePatternKind
{
    Ordinary,
    Shared,
    ExternalOrUnresolved,
    SceneOwned,
    Unknown,
}

public enum AuthoringSpeakerResolutionStatus
{
    Resolved,
    Ambiguous,
    Partial,
    Unresolved,
    Invalid,
}

public enum AuthoringDiagnosticSeverity
{
    Information = 0,
    PlanningWarning = 1,
    Warning = 2,
    Error = 3,
}

public enum AuthoringTerminalKind
{
    Unspecified,
    EndDialogue,
    ReturnOrExit,
}

public enum AuthoringConditionPreset
{
    SpeakerMatchesQuestAlias,
    ActorIdentity,
    ItemCount,
    QuestStage,
    RelationshipRank,
}

public enum AuthoringComparisonOperator
{
    Equal,
    NotEqual,
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,
}

public enum AuthoringDraftAttachmentStatus
{
    Valid,
    SourceUnavailable,
    SourceChanged,
    WrongPlugin,
    WrongQuest,
    OrphanedSourceLinks,
}
