using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Authoring;

public enum ConditionCapabilitySupport
{
    Full,
    Partial,
    None,
}

public enum ConditionSupportReasonCode
{
    None,
    UnknownFunction,
    UnsupportedRunOn,
    UnresolvedIdentity,
    BooleanGrouping,
    ParameterTyping,
    ComparisonDecode,
    MissingRequiredData,
    DefinitionReadOnly,
    DecodeFailure,
    LegacyAssessmentUnavailable,
    MissingReferenceContext,
    NullSentinelNormalized,
    IdentityAbsent,
    IdentityNotFoundInValidCache,
    InvalidIdentity,
    CacheStale,
    CacheMissing,
    CacheUnsupportedVersion,
}

public sealed record ConditionSupportReason
{
    public ConditionSupportReason(
        ConditionSupportReasonCode code,
        string message)
    {
        if (code == ConditionSupportReasonCode.None)
        {
            throw new ArgumentOutOfRangeException(nameof(code));
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Code = code;
        Message = message.Trim();
    }

    public ConditionSupportReasonCode Code { get; }

    public string Message { get; }
}

public sealed record ConditionMemberCapabilityAssessment
{
    public ConditionMemberCapabilityAssessment(
        string functionName,
        bool isFunctionRecognized,
        bool areParametersDecoded,
        IEnumerable<ConditionParameterKind> parameterTypes,
        bool isRunOnDecoded,
        bool isComparisonDecoded,
        bool areIdentitiesResolved,
        bool isGroupingPreserved,
        bool isEditable,
        ConditionCapabilitySupport decodeSupport,
        ConditionCapabilitySupport explanationSupport,
        ConditionCapabilitySupport authoringSupport,
        IEnumerable<ConditionSupportReason>? blockingReasons = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        ArgumentNullException.ThrowIfNull(parameterTypes);
        FunctionName = functionName.Trim();
        IsFunctionRecognized = isFunctionRecognized;
        AreParametersDecoded = areParametersDecoded;
        ParameterTypes = Array.AsReadOnly(parameterTypes.Distinct().ToArray());
        IsRunOnDecoded = isRunOnDecoded;
        IsComparisonDecoded = isComparisonDecoded;
        AreIdentitiesResolved = areIdentitiesResolved;
        IsGroupingPreserved = isGroupingPreserved;
        IsEditable = isEditable;
        DecodeSupport = decodeSupport;
        ExplanationSupport = explanationSupport;
        AuthoringSupport = authoringSupport;
        BlockingReasons = Array.AsReadOnly((blockingReasons ?? []).ToArray());
    }

    public string FunctionName { get; }
    public bool IsFunctionRecognized { get; }
    public bool AreParametersDecoded { get; }
    public IReadOnlyList<ConditionParameterKind> ParameterTypes { get; }
    public bool IsRunOnDecoded { get; }
    public bool IsComparisonDecoded { get; }
    public bool AreIdentitiesResolved { get; }
    public bool IsGroupingPreserved { get; }
    public bool IsEditable { get; }
    public ConditionCapabilitySupport DecodeSupport { get; }
    public ConditionCapabilitySupport ExplanationSupport { get; }
    public ConditionCapabilitySupport AuthoringSupport { get; }
    public IReadOnlyList<ConditionSupportReason> BlockingReasons { get; }
    public ConditionSupportReasonCode PrimaryBlockingReasonCode =>
        BlockingReasons.FirstOrDefault()?.Code ?? ConditionSupportReasonCode.None;
    public string? ExactBlockingReason =>
        BlockingReasons.Count == 0
            ? null
            : string.Join("; ", BlockingReasons.Select(reason => reason.Message));
}

public sealed record AuthoringConditionGroupMember
{
    public AuthoringConditionGroupMember(
        int sourceOrder,
        string sourceIdentity,
        ConditionSupportLevel supportLevel,
        bool isOrMember,
        ConditionInstance? condition,
        string rawExpression,
        ConditionMemberCapabilityAssessment? capability = null)
    {
        if (sourceOrder < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceOrder));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(rawExpression);
        SourceOrder = sourceOrder;
        SourceIdentity = sourceIdentity.Trim();
        SupportLevel = supportLevel;
        IsOrMember = isOrMember;
        Condition = condition;
        RawExpression = rawExpression.Trim();
        Capability = capability ?? LegacyCapability(condition, supportLevel);
    }

    public int SourceOrder { get; }

    public string SourceIdentity { get; }

    public ConditionSupportLevel SupportLevel { get; }

    public bool IsOrMember { get; }

    public ConditionInstance? Condition { get; }

    public string RawExpression { get; }

    public ConditionMemberCapabilityAssessment Capability { get; }

    private static ConditionMemberCapabilityAssessment LegacyCapability(
        ConditionInstance? condition,
        ConditionSupportLevel supportLevel)
    {
        var full = supportLevel == ConditionSupportLevel.FullyRecognized;
        return new ConditionMemberCapabilityAssessment(
            condition?.RawSource?.FunctionName ?? "Unknown",
            condition is not null,
            full,
            condition?.ParameterValues.Values.Select(value => value.Kind) ?? [],
            condition?.RunOnTarget != ConditionRunOnTargetKind.Unknown,
            condition is not null,
            condition?.ParameterValues.Values.All(value => value.IsResolved)
                ?? false,
            true,
            full,
            full ? ConditionCapabilitySupport.Full
                : ConditionCapabilitySupport.Partial,
            condition is null ? ConditionCapabilitySupport.None
                : full ? ConditionCapabilitySupport.Full
                    : ConditionCapabilitySupport.Partial,
            full ? ConditionCapabilitySupport.Full
                : ConditionCapabilitySupport.None,
            full
                ? []
                : [new ConditionSupportReason(
                    ConditionSupportReasonCode.LegacyAssessmentUnavailable,
                    "This member predates detailed capability assessment.")]);
    }
}

public sealed record AuthoringImportedConditionGroup
{
    public AuthoringImportedConditionGroup(
        IEnumerable<AuthoringConditionGroupMember> members,
        ConditionLogicOperator grouping,
        ConditionSupportLevel supportLevel,
        bool isEditable,
        string? editLockReason = null,
        ConditionCapabilitySupport? decodeSupport = null,
        ConditionCapabilitySupport? explanationSupport = null,
        ConditionCapabilitySupport? authoringSupport = null,
        ConditionSupportReasonCode? unsupportedReasonCode = null)
    {
        ArgumentNullException.ThrowIfNull(members);
        var ordered = members.OrderBy(member => member.SourceOrder).ToArray();
        if (ordered.Length == 0)
        {
            throw new ArgumentException(
                "An imported condition group requires at least one member.",
                nameof(members));
        }

        Members = Array.AsReadOnly(ordered);
        Grouping = grouping;
        SupportLevel = supportLevel;
        IsEditable = isEditable;
        EditLockReason = string.IsNullOrWhiteSpace(editLockReason)
            ? null
            : editLockReason.Trim();
        DecodeSupport = decodeSupport ?? Lowest(
            Members.Select(member => member.Capability.DecodeSupport));
        ExplanationSupport = explanationSupport ?? Lowest(
            Members.Select(member => member.Capability.ExplanationSupport));
        AuthoringSupport = authoringSupport ?? Lowest(
            Members.Select(member => member.Capability.AuthoringSupport));
        UnsupportedReasonCode = unsupportedReasonCode
            ?? Members.Select(member => member.Capability.PrimaryBlockingReasonCode)
                .FirstOrDefault(code => code != ConditionSupportReasonCode.None);
    }

    public IReadOnlyList<AuthoringConditionGroupMember> Members { get; }

    public ConditionLogicOperator Grouping { get; }

    public ConditionSupportLevel SupportLevel { get; }

    public bool IsEditable { get; }

    public string? EditLockReason { get; }

    public ConditionCapabilitySupport DecodeSupport { get; }
    public ConditionCapabilitySupport ExplanationSupport { get; }
    public ConditionCapabilitySupport AuthoringSupport { get; }
    public ConditionSupportReasonCode UnsupportedReasonCode { get; }

    private static ConditionCapabilitySupport Lowest(
        IEnumerable<ConditionCapabilitySupport> values) =>
        values.OrderByDescending(value => value).First();
}

public sealed record ConditionSupportAggregate(
    int TotalMembers,
    IReadOnlyDictionary<ConditionSupportReasonCode, int> ByPrimaryReason,
    IReadOnlyDictionary<ConditionCapabilitySupport, int> DecodeSupport,
    IReadOnlyDictionary<ConditionCapabilitySupport, int> ExplanationSupport,
    IReadOnlyDictionary<ConditionCapabilitySupport, int> AuthoringSupport)
{
    public static ConditionSupportAggregate Create(
        IEnumerable<AuthoringConditionGroupMember> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var values = members.ToArray();
        return new ConditionSupportAggregate(
            values.Length,
            Count(values.Select(member =>
                member.Capability.PrimaryBlockingReasonCode)),
            Count(values.Select(member => member.Capability.DecodeSupport)),
            Count(values.Select(member =>
                member.Capability.ExplanationSupport)),
            Count(values.Select(member => member.Capability.AuthoringSupport)));
    }

    public static ConditionSupportAggregate Create(
        IEnumerable<AuthoringImportedConditionGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var values = groups.SelectMany(group => group.Members.Select(member =>
            new
            {
                Member = member,
                PrimaryReason = member.Capability.PrimaryBlockingReasonCode
                    != ConditionSupportReasonCode.None
                        ? member.Capability.PrimaryBlockingReasonCode
                        : group.UnsupportedReasonCode,
                AuthoringSupport = group.IsEditable
                    ? member.Capability.AuthoringSupport
                    : ConditionCapabilitySupport.None,
            })).ToArray();
        return new ConditionSupportAggregate(
            values.Length,
            Count(values.Select(value => value.PrimaryReason)),
            Count(values.Select(value =>
                value.Member.Capability.DecodeSupport)),
            Count(values.Select(value =>
                value.Member.Capability.ExplanationSupport)),
            Count(values.Select(value => value.AuthoringSupport)));
    }

    private static IReadOnlyDictionary<T, int> Count<T>(IEnumerable<T> values)
        where T : notnull =>
        new ReadOnlyDictionary<T, int>(values
            .GroupBy(value => value)
            .OrderBy(group => group.Key)
            .ToDictionary(group => group.Key, group => group.Count()));
}

public sealed record AuthoringSpeakerCandidate
{
    public AuthoringSpeakerCandidate(
        string sourceIdentity,
        string displayLabel,
        AuthoringAliasReference? aliasReference = null,
        string? evidence = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);
        SourceIdentity = sourceIdentity.Trim();
        DisplayLabel = displayLabel.Trim();
        AliasReference = aliasReference;
        Evidence = string.IsNullOrWhiteSpace(evidence)
            ? null
            : evidence.Trim();
    }

    public string SourceIdentity { get; }

    public string DisplayLabel { get; }

    public AuthoringAliasReference? AliasReference { get; }

    public string? Evidence { get; }
}

public sealed record AuthoringSpeakerOwnership
{
    public AuthoringSpeakerOwnership(
        AuthoringSpeakerResolutionStatus status,
        IEnumerable<AuthoringSpeakerCandidate> candidates,
        string? diagnostic = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        Candidates = new ReadOnlyCollection<AuthoringSpeakerCandidate>(
            candidates
                .DistinctBy(candidate => candidate.SourceIdentity,
                    StringComparer.Ordinal)
                .OrderBy(candidate => candidate.SourceIdentity,
                    StringComparer.Ordinal)
                .ToArray());
        Status = status;
        Diagnostic = string.IsNullOrWhiteSpace(diagnostic)
            ? null
            : diagnostic.Trim();
    }

    public AuthoringSpeakerResolutionStatus Status { get; }

    public IReadOnlyList<AuthoringSpeakerCandidate> Candidates { get; }

    public string? Diagnostic { get; }

    public AuthoringSpeakerCandidate? ResolvedCandidate =>
        Status == AuthoringSpeakerResolutionStatus.Resolved
            ? Candidates.SingleOrDefault()
            : null;
}

public sealed record AuthoringImportDiagnostic(
    string Code,
    string Message,
    string? SourceRelationshipId = null);

public sealed record AuthoringImportAudit
{
    public AuthoringImportAudit(
        int importedRelationshipCount,
        int validTypedMappings,
        int unresolvedMappings,
        int grammarRejections,
        IEnumerable<AuthoringImportDiagnostic>? diagnostics = null)
    {
        if (importedRelationshipCount < 0
            || validTypedMappings < 0
            || unresolvedMappings < 0
            || grammarRejections < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(importedRelationshipCount));
        }

        ImportedRelationshipCount = importedRelationshipCount;
        ValidTypedMappings = validTypedMappings;
        UnresolvedMappings = unresolvedMappings;
        GrammarRejections = grammarRejections;
        Diagnostics = Array.AsReadOnly((diagnostics ?? []).ToArray());
    }

    public int ImportedRelationshipCount { get; }

    public int ValidTypedMappings { get; }

    public int UnresolvedMappings { get; }

    public int GrammarRejections { get; }

    public IReadOnlyList<AuthoringImportDiagnostic> Diagnostics { get; }
}
