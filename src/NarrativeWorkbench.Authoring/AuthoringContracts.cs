using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Authoring;

public static class NarrativeAuthoringFormatVersion
{
    public const int Current = 13;

    public const int OldestSupported = 1;
}

public sealed record AuthoringScriptEdit
{
    public AuthoringScriptEdit(
        string scriptIdentity,
        string scriptName,
        string sourcePath,
        string originalSha256,
        string editedText,
        string encodingName,
        DateTimeOffset modifiedUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptName);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(originalSha256);
        ArgumentNullException.ThrowIfNull(editedText);
        ArgumentException.ThrowIfNullOrWhiteSpace(encodingName);

        ScriptIdentity = scriptIdentity.Trim();
        ScriptName = scriptName.Trim();
        SourcePath = Path.GetFullPath(sourcePath);
        OriginalSha256 = originalSha256.Trim().ToUpperInvariant();
        EditedText = editedText;
        EncodingName = encodingName.Trim();
        ModifiedUtc = modifiedUtc.ToUniversalTime();
    }

    public string ScriptIdentity { get; }

    public string ScriptName { get; }

    public string SourcePath { get; }

    public string OriginalSha256 { get; }

    public string EditedText { get; }

    public string EncodingName { get; }

    public DateTimeOffset ModifiedUtc { get; }
}

public sealed record AuthoringPoint(double X, double Y);

public sealed record AuthoringSourceFingerprint
{
    public AuthoringSourceFingerprint(
        long fileSize,
        DateTimeOffset lastModifiedUtc,
        string sha256)
    {
        if (fileSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fileSize));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        FileSize = fileSize;
        LastModifiedUtc = lastModifiedUtc.ToUniversalTime();
        Sha256 = sha256;
    }

    public long FileSize { get; }

    public DateTimeOffset LastModifiedUtc { get; }

    public string Sha256 { get; }
}

public sealed record AuthoringSourceLink
{
    public AuthoringSourceLink(string identity, string sourcePlugin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePlugin);
        Identity = identity;
        SourcePlugin = sourcePlugin;
    }

    public string Identity { get; }

    public string SourcePlugin { get; }
}

public sealed record AuthoringPinDefinition
{
    public AuthoringPinDefinition(
        string pinId,
        string label,
        AuthoringPinDirection direction,
        AuthoringPinSemantic semantic)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pinId);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        PinId = pinId;
        Label = label;
        Direction = direction;
        Semantic = semantic;
    }

    public string PinId { get; }

    public string Label { get; }

    public AuthoringPinDirection Direction { get; }

    public AuthoringPinSemantic Semantic { get; }

    public string Description =>
        $"{Direction} pin: {Label} ({Semantic})";
}

public sealed record AuthoringValidationIssue
{
    public AuthoringValidationIssue(
        AuthoringDiagnosticSeverity severity,
        string message,
        string? elementId = null,
        string code = "AUTHORING",
        string? fixHint = null,
        string? parameterId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        Severity = severity;
        Message = message;
        ElementId = string.IsNullOrWhiteSpace(elementId)
            ? null
            : elementId;
        Code = code;
        FixHint = string.IsNullOrWhiteSpace(fixHint) ? null : fixHint;
        ParameterId = string.IsNullOrWhiteSpace(parameterId)
            ? null
            : parameterId;
    }

    public AuthoringDiagnosticSeverity Severity { get; }

    public string Message { get; }

    public string? ElementId { get; }

    public string Code { get; }

    public string? FixHint { get; }

    public string? ParameterId { get; }
}

public sealed record AuthoringCondition
{
    public AuthoringCondition(
        AuthoringConditionPreset preset,
        string? subject = null,
        string? reference = null,
        AuthoringComparisonOperator comparison =
            AuthoringComparisonOperator.Equal,
        string? value = null,
        int? aliasId = null,
        bool hasFailBranch = false)
        : this(
            new ConditionInstance(
                new ConditionDefinitionId($"legacy.{preset}"),
                LegacyValues(
                    subject,
                    reference,
                    value,
                    aliasId,
                    hasFailBranch),
                ConditionRunOnTargetKind.Subject,
                comparison,
                value),
            preset,
            hasFailBranch)
    {
    }

    public AuthoringCondition(
        ConditionInstance instance,
        AuthoringConditionPreset? legacyPreset = null,
        bool hasFailBranch = false)
    {
        ArgumentNullException.ThrowIfNull(instance);
        Instance = instance;
        Preset = legacyPreset ?? InferLegacyPreset(instance.DefinitionId);
        HasFailBranch = hasFailBranch;
    }

    public ConditionInstance Instance { get; }

    public AuthoringConditionPreset Preset { get; }

    public string? Subject => Instance.GetParameter("subject")?.Value;

    public string? Reference =>
        Instance.GetParameter("reference")?.Value
        ?? Instance.GetParameter("alias")?.Value;

    public AuthoringComparisonOperator Comparison =>
        Instance.ComparisonOperator;

    public string? Value => Instance.ComparisonValue
        ?? Instance.GetParameter("value")?.Value;

    public int? AliasId => int.TryParse(
        Instance.GetParameter("alias")?.Value,
        out var value)
            ? value
            : null;

    public bool HasFailBranch { get; }

    private static IEnumerable<ConditionParameterValue> LegacyValues(
        string? subject,
        string? reference,
        string? value,
        int? aliasId,
        bool hasFailBranch)
    {
        if (!string.IsNullOrWhiteSpace(subject))
        {
            yield return new(
                "subject",
                ConditionParameterKind.RunOnTarget,
                subject);
        }
        if (!string.IsNullOrWhiteSpace(reference))
        {
            yield return new(
                "reference",
                ConditionParameterKind.ActorOrReferenceIdentity,
                reference);
        }
        if (!string.IsNullOrWhiteSpace(value))
        {
            yield return new(
                "value",
                ConditionParameterKind.NumericLiteral,
                value);
        }
        if (aliasId is not null)
        {
            yield return new(
                "alias",
                ConditionParameterKind.QuestAlias,
                aliasId.Value.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
        }
        yield return new(
            "failOutput",
            ConditionParameterKind.FailOutput,
            hasFailBranch ? "true" : "false");
    }

    private static AuthoringConditionPreset InferLegacyPreset(
        ConditionDefinitionId id) =>
        id.Value switch
        {
            "skyrim.alias.speaker-matches"
                or "legacy.SpeakerMatchesQuestAlias" =>
                AuthoringConditionPreset.SpeakerMatchesQuestAlias,
            "skyrim.inventory.item-count"
                or "legacy.ItemCount" =>
                AuthoringConditionPreset.ItemCount,
            "skyrim.quest.stage"
                or "legacy.QuestStage" =>
                AuthoringConditionPreset.QuestStage,
            "skyrim.relationship.rank"
                or "legacy.RelationshipRank" =>
                AuthoringConditionPreset.RelationshipRank,
            _ => AuthoringConditionPreset.ActorIdentity,
        };
}

public sealed record AuthoringWorkspaceState(
    string? SelectedNodeId,
    AuthoringPoint ViewportLocation,
    double ViewportZoom,
    bool IsMinimapVisible,
    GraphInteractionMode Mode);

public sealed record AuthoringDraftAttachmentResult(
    AuthoringDraftAttachmentStatus Status,
    IReadOnlyList<string> OrphanedNodeIds,
    string Message)
{
    public bool CanAttach =>
        Status is AuthoringDraftAttachmentStatus.Valid
            or AuthoringDraftAttachmentStatus.SourceChanged
            or AuthoringDraftAttachmentStatus.OrphanedSourceLinks;
}

public sealed record AuthoringSessionDiagnostic
{
    public AuthoringSessionDiagnostic(
        AuthoringDiagnosticSeverity severity,
        string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Severity = severity;
        Message = message;
    }

    public AuthoringDiagnosticSeverity Severity { get; }

    public string Message { get; }
}

public sealed class NarrativeAuthoringNode
{
    private AuthoringPoint _position;
    private string? _titleOverride;
    private string? _dialogueText;
    private string? _authorNote;
    private AuthoringTerminalKind _terminalKind;
    private AuthoringCondition? _condition;
    private IReadOnlyList<AuthoringPinDefinition> _pins;

    public NarrativeAuthoringNode(
        string authoringNodeId,
        string? sourceProjectionId,
        AuthoringNodeKind kind,
        string title,
        AuthoringPoint position,
        bool isSourceBacked,
        AuthoringChangeState changeState,
        IEnumerable<AuthoringSourceLink> sourceLinks,
        IEnumerable<AuthoringPinDefinition> pins,
        string? dialogueText = null,
        string? authorNote = null,
        string? titleOverride = null,
        AuthoringTerminalKind terminalKind =
            AuthoringTerminalKind.Unspecified,
        AuthoringCondition? condition = null,
        bool isEditableInDraft = false,
        string? originalDialogueText = null,
        string? originalAuthorNote = null,
        string? originalTitleOverride = null,
        bool isOrphanedSourceLink = false,
        AuthoringCondition? originalCondition = null,
        AuthoringAliasReference? speakerAliasReference = null,
        DialogueEntryRole entryRoles = DialogueEntryRole.Unknown,
        AuthoringImportedConditionGroup? importedConditionGroup = null,
        AuthoringSpeakerOwnership? speakerOwnership = null,
        bool endsConversation = false,
        bool hasContinuation = false,
        AuthoringSourcePatternKind sourcePattern =
            AuthoringSourcePatternKind.Ordinary)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authoringNodeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(sourceLinks);
        ArgumentNullException.ThrowIfNull(pins);

        AuthoringNodeId = authoringNodeId;
        SourceProjectionId = string.IsNullOrWhiteSpace(sourceProjectionId)
            ? null
            : sourceProjectionId;
        Kind = kind;
        Title = title;
        _position = position;
        IsSourceBacked = isSourceBacked;
        ChangeState = changeState;
        SourceLinks = Array.AsReadOnly(sourceLinks.ToArray());
        _pins = Array.AsReadOnly(pins.ToArray());
        _dialogueText = dialogueText;
        _authorNote = authorNote;
        _titleOverride = titleOverride;
        _terminalKind = terminalKind;
        _condition = condition;
        EntryRoles = entryRoles;
        ImportedConditionGroup = importedConditionGroup;
        SpeakerOwnership = speakerOwnership;
        EndsConversation = endsConversation;
        HasContinuation = hasContinuation;
        SourcePattern = sourcePattern;
        IsEditableInDraft = isEditableInDraft
            || !IsSourceBacked
            || SupportsDirectSourceDialogueEditing;
        OriginalDialogueText = originalDialogueText ?? dialogueText;
        OriginalAuthorNote = originalAuthorNote ?? authorNote;
        OriginalTitleOverride = originalTitleOverride ?? titleOverride;
        OriginalCondition = originalCondition ?? condition;
        IsOrphanedSourceLink = isOrphanedSourceLink;
        SpeakerAliasReference = speakerAliasReference;
    }

    public string AuthoringNodeId { get; }

    public string? SourceProjectionId { get; }

    public AuthoringNodeKind Kind { get; }

    public string Title { get; }

    public string DisplayTitle => string.IsNullOrWhiteSpace(TitleOverride)
        ? Title
        : TitleOverride;

    public AuthoringPoint Position => _position;

    public bool IsSourceBacked { get; }

    public AuthoringChangeState ChangeState { get; private set; }

    public IReadOnlyList<AuthoringSourceLink> SourceLinks { get; }

    public IReadOnlyList<AuthoringPinDefinition> Pins => _pins;

    public string? DialogueText => _dialogueText;

    public string? AuthorNote => _authorNote;

    public string? TitleOverride => _titleOverride;

    public AuthoringTerminalKind TerminalKind => _terminalKind;

    public AuthoringCondition? Condition => _condition;

    public bool IsEditableInDraft { get; private set; }

    public bool SupportsDirectSourceDialogueEditing =>
        IsSourceBacked
        && Kind is (AuthoringNodeKind.NpcResponse
            or AuthoringNodeKind.PlayerChoice)
        && SourcePattern != AuthoringSourcePatternKind.Shared;

    public string? OriginalDialogueText { get; }

    public string? OriginalAuthorNote { get; }

    public string? OriginalTitleOverride { get; }

    public AuthoringCondition? OriginalCondition { get; }

    public bool IsOrphanedSourceLink { get; private set; }

    public AuthoringAliasReference? SpeakerAliasReference { get; private set; }

    public DialogueEntryRole EntryRoles { get; }

    public AuthoringImportedConditionGroup? ImportedConditionGroup { get; }

    public AuthoringSpeakerOwnership? SpeakerOwnership { get; }

    public bool EndsConversation { get; }

    public bool HasContinuation { get; }

    public AuthoringSourcePatternKind SourcePattern { get; }

    internal bool MoveTo(AuthoringPoint position)
    {
        ArgumentNullException.ThrowIfNull(position);
        if (_position == position)
        {
            return false;
        }

        _position = position;
        if (ChangeState == AuthoringChangeState.Unchanged)
        {
            ChangeState = AuthoringChangeState.Modified;
        }

        return true;
    }

    internal bool SetEditableFields(
        string? dialogueText,
        string? authorNote,
        string? titleOverride,
        AuthoringTerminalKind terminalKind,
        AuthoringCondition? condition,
        IReadOnlyList<AuthoringPinDefinition>? pins = null)
    {
        if (_dialogueText == dialogueText
            && _authorNote == authorNote
            && _titleOverride == titleOverride
            && _terminalKind == terminalKind
            && Equals(_condition, condition)
            && pins is null)
        {
            return false;
        }

        _dialogueText = dialogueText;
        _authorNote = authorNote;
        _titleOverride = titleOverride;
        _terminalKind = terminalKind;
        _condition = condition;
        if (pins is not null)
        {
            _pins = Array.AsReadOnly(pins.ToArray());
        }

        MarkChanged();
        return true;
    }

    internal bool SetSpeakerAlias(AuthoringAliasReference? reference)
    {
        if (Equals(SpeakerAliasReference, reference))
        {
            return false;
        }

        SpeakerAliasReference = reference;
        MarkChanged();
        return true;
    }

    internal bool MarkRelatedAuthoringChanged()
    {
        var previous = ChangeState;
        MarkChanged();
        return previous != ChangeState;
    }

    internal bool BeginDraftModification()
    {
        if (!IsSourceBacked || IsEditableInDraft)
        {
            return false;
        }

        IsEditableInDraft = true;
        if (_condition is { } condition)
        {
            _condition = new AuthoringCondition(
                new ConditionInstance(
                    condition.Instance.DefinitionId,
                    condition.Instance.ParameterValues.Values,
                    condition.Instance.RunOnTarget,
                    condition.Instance.ComparisonOperator,
                    condition.Instance.ComparisonValue,
                    condition.Instance.LogicGroupId,
                    condition.Instance.SupportLevel,
                    condition.Instance.RawSource,
                    condition.Instance.SourceIdentity,
                    AuthoringChangeState.Modified,
                    condition.Instance.AuthorNote),
                condition.Preset,
                condition.HasFailBranch);
        }
        MarkChanged();
        return true;
    }

    internal bool RevertDraftModification(
        IReadOnlyList<AuthoringPinDefinition> pins)
    {
        if (!IsSourceBacked
            || ChangeState != AuthoringChangeState.Modified)
        {
            return false;
        }

        _dialogueText = OriginalDialogueText;
        _authorNote = OriginalAuthorNote;
        _titleOverride = OriginalTitleOverride;
        _condition = OriginalCondition;
        _pins = pins;
        IsEditableInDraft = SupportsDirectSourceDialogueEditing;
        ChangeState = AuthoringChangeState.Unchanged;
        return true;
    }

    internal void SetOrphaned(bool value)
    {
        IsOrphanedSourceLink = value;
    }

    private void MarkChanged()
    {
        if (ChangeState == AuthoringChangeState.Unchanged)
        {
            ChangeState = AuthoringChangeState.Modified;
        }
    }

    internal NarrativeAuthoringNode Clone() =>
        new(
            AuthoringNodeId,
            SourceProjectionId,
            Kind,
            Title,
            Position,
            IsSourceBacked,
            ChangeState,
            SourceLinks,
            Pins,
            DialogueText,
            AuthorNote,
            TitleOverride,
            TerminalKind,
            Condition,
            IsEditableInDraft,
            OriginalDialogueText,
            OriginalAuthorNote,
            OriginalTitleOverride,
            IsOrphanedSourceLink,
            OriginalCondition,
            SpeakerAliasReference,
            EntryRoles,
            ImportedConditionGroup,
            SpeakerOwnership,
            EndsConversation,
            HasContinuation,
            SourcePattern);
}

public sealed record NarrativeAuthoringConnection
{
    public NarrativeAuthoringConnection(
        string authoringConnectionId,
        string? sourceProjectionId,
        string sourceNodeId,
        string sourcePinId,
        string targetNodeId,
        string targetPinId,
        string? label,
        bool isSourceBacked,
        AuthoringChangeState changeState,
        IEnumerable<AuthoringSourceLink> sourceLinks,
        ConditionConnectionKind kind = ConditionConnectionKind.Flow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authoringConnectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceNodeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePinId);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetNodeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPinId);
        ArgumentNullException.ThrowIfNull(sourceLinks);

        AuthoringConnectionId = authoringConnectionId;
        SourceProjectionId = string.IsNullOrWhiteSpace(sourceProjectionId)
            ? null
            : sourceProjectionId;
        SourceNodeId = sourceNodeId;
        SourcePinId = sourcePinId;
        TargetNodeId = targetNodeId;
        TargetPinId = targetPinId;
        Label = string.IsNullOrWhiteSpace(label) ? null : label;
        IsSourceBacked = isSourceBacked;
        ChangeState = changeState;
        Kind = kind;
        SourceLinks = new ReadOnlyCollection<AuthoringSourceLink>(
            sourceLinks.ToArray());
    }

    public string AuthoringConnectionId { get; }

    public string? SourceProjectionId { get; }

    public string SourceNodeId { get; }

    public string SourcePinId { get; }

    public string TargetNodeId { get; }

    public string TargetPinId { get; }

    public string? Label { get; }

    public bool IsSourceBacked { get; }

    public AuthoringChangeState ChangeState { get; }

    public IReadOnlyList<AuthoringSourceLink> SourceLinks { get; }

    public ConditionConnectionKind Kind { get; }
}
