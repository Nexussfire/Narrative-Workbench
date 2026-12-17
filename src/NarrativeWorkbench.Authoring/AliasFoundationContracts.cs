using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;

namespace NarrativeWorkbench.Authoring;

public sealed record AuthoringQuestId
{
    public AuthoringQuestId(string value)
    {
        if (!Guid.TryParse(value, out var parsed))
        {
            throw new ArgumentException(
                "Authoring quest IDs must be GUIDs.",
                nameof(value));
        }

        Value = parsed.ToString("D");
    }

    public string Value { get; }

    public static AuthoringQuestId Create() =>
        new(Guid.NewGuid().ToString("D"));

    public static AuthoringQuestId FromSource(
        string adapterId,
        string pluginFilename,
        string sourceQuestIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adapterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginFilename);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceQuestIdentity);
        return FromStableText(
            $"{adapterId.Trim()}\n{Path.GetFileName(pluginFilename)}\n"
            + sourceQuestIdentity.Trim());
    }

    public static AuthoringQuestId FromLegacyDocument(
        string documentId,
        string? sourceQuestIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        return FromStableText(
            $"{documentId.Trim()}\n{sourceQuestIdentity?.Trim()}");
    }

    public override string ToString() => Value;

    private static AuthoringQuestId FromStableText(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        Span<byte> guidBytes = stackalloc byte[16];
        bytes.AsSpan(0, 16).CopyTo(guidBytes);
        guidBytes[7] = (byte)((guidBytes[7] & 0x0F) | 0x50);
        guidBytes[8] = (byte)((guidBytes[8] & 0x3F) | 0x80);
        return new AuthoringQuestId(new Guid(guidBytes).ToString("D"));
    }
}

public sealed record AuthoringAliasId
{
    public AuthoringAliasId(string value)
    {
        if (!Guid.TryParse(value, out var parsed))
        {
            throw new ArgumentException(
                "Authoring alias IDs must be GUIDs.",
                nameof(value));
        }

        Value = parsed.ToString("D");
    }

    public string Value { get; }

    public static AuthoringAliasId Create() =>
        new(Guid.NewGuid().ToString("D"));

    public static AuthoringAliasId FromSource(
        AuthoringQuestId owningQuestId,
        int numericAliasId)
    {
        ArgumentNullException.ThrowIfNull(owningQuestId);
        if (numericAliasId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numericAliasId));
        }

        var stable = AuthoringQuestId.FromLegacyDocument(
            $"source-alias:{owningQuestId.Value}:{numericAliasId}",
            owningQuestId.Value);
        return new AuthoringAliasId(stable.Value);
    }

    public override string ToString() => Value;
}

public sealed record NarrativeCastMemberId
{
    public NarrativeCastMemberId(string value)
    {
        if (!Guid.TryParse(value, out var parsed))
        {
            throw new ArgumentException(
                "Narrative cast member IDs must be GUIDs.",
                nameof(value));
        }

        Value = parsed.ToString("D");
    }

    public string Value { get; }

    public static NarrativeCastMemberId Create() =>
        new(Guid.NewGuid().ToString("D"));

    public override string ToString() => Value;
}

public sealed record NarrativeRoleId
{
    public NarrativeRoleId(string value)
    {
        if (!Guid.TryParse(value, out var parsed))
        {
            throw new ArgumentException(
                "Narrative role IDs must be GUIDs.",
                nameof(value));
        }

        Value = parsed.ToString("D");
    }

    public string Value { get; }

    public static NarrativeRoleId Create() =>
        new(Guid.NewGuid().ToString("D"));

    public override string ToString() => Value;
}

public enum AuthoringQuestOrigin
{
    SourceBacked,
    NewQuest,
}

public enum NarrativeRoleKind
{
    QuestGiver,
    Ally,
    Target,
    Opponent,
    Witness,
    Beneficiary,
    Victim,
    Authority,
    TurnInParticipant,
    PrimarySpeaker,
    SupportingSpeaker,
    Participant,
    Companion,
    ObjectiveTarget,
    SceneActor,
    ReferenceOnly,
    Custom,
}

public enum NarrativeBindingTargetKind
{
    Actor,
    Location,
    Reference,
}

public enum NarrativeBindingIntent
{
    ExistingActorIdentity,
    ExistingPlacedReference,
    Player,
    RuntimeAssigned,
    Unspecified,
}

public enum NarrativeAliasPurpose
{
    DialogueSpeaker,
    ConditionSubject,
    SceneParticipant,
    ObjectiveTarget,
    GeneralReference,
}

public enum NarrativeBindingOwnership
{
    SourceBacked,
    DraftOwned,
}

public enum NarrativeIdentityKind
{
    ActorIdentity,
    PlacedReference,
    Player,
    Location,
    Reference,
    Unknown,
}

public sealed record NarrativeIdentityReference
{
    public NarrativeIdentityReference(
        string sourceIdentity,
        string displayLabel,
        NarrativeIdentityKind kind,
        bool isResolved = true,
        bool isDeleted = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);
        SourceIdentity = sourceIdentity.Trim();
        DisplayLabel = displayLabel.Trim();
        Kind = kind;
        IsResolved = isResolved;
        IsDeleted = isDeleted;
    }

    public string SourceIdentity { get; }

    public string DisplayLabel { get; }

    public NarrativeIdentityKind Kind { get; }

    public bool IsResolved { get; }

    public bool IsDeleted { get; }
}

public sealed record NarrativeRole
{
    public NarrativeRole(
        NarrativeRoleId roleId,
        AuthoringQuestId owningQuestId,
        NarrativeCastMemberId castMemberId,
        NarrativeRoleKind kind,
        string? customName = null,
        string? authorNote = null)
    {
        RoleId = roleId ?? throw new ArgumentNullException(nameof(roleId));
        OwningQuestId = owningQuestId
            ?? throw new ArgumentNullException(nameof(owningQuestId));
        CastMemberId = castMemberId
            ?? throw new ArgumentNullException(nameof(castMemberId));
        if (kind == NarrativeRoleKind.Custom
            && string.IsNullOrWhiteSpace(customName))
        {
            throw new ArgumentException(
                "Custom narrative roles require a name.",
                nameof(customName));
        }

        Kind = kind;
        CustomName = Normalize(customName);
        AuthorNote = Normalize(authorNote);
    }

    public NarrativeRoleId RoleId { get; }

    public AuthoringQuestId OwningQuestId { get; }

    public NarrativeCastMemberId CastMemberId { get; }

    public NarrativeRoleKind Kind { get; }

    public string? CustomName { get; }

    public string? AuthorNote { get; }

    public string DisplayName => Kind == NarrativeRoleKind.Custom
        ? CustomName!
        : SplitName(Kind.ToString());

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string SplitName(string value)
    {
        var result = new StringBuilder(value.Length + 4);
        for (var index = 0; index < value.Length; index++)
        {
            if (index > 0 && char.IsUpper(value[index]))
            {
                result.Append(' ');
            }

            result.Append(value[index]);
        }

        return result.ToString();
    }
}

public sealed record NarrativeCastMember
{
    public NarrativeCastMember(
        NarrativeCastMemberId castMemberId,
        AuthoringQuestId owningQuestId,
        string displayName,
        NarrativeIdentityReference? actorIdentity,
        IEnumerable<NarrativeRoleId> roleIds,
        string? authorNote = null,
        NarrativeAlignment alignment = NarrativeAlignment.Unspecified)
    {
        CastMemberId = castMemberId
            ?? throw new ArgumentNullException(nameof(castMemberId));
        OwningQuestId = owningQuestId
            ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentNullException.ThrowIfNull(roleIds);
        DisplayName = displayName.Trim();
        ActorIdentity = actorIdentity;
        RoleIds = Array.AsReadOnly(
            roleIds.Distinct().OrderBy(id => id.Value, StringComparer.Ordinal)
                .ToArray());
        AuthorNote = Normalize(authorNote);
        Alignment = alignment;
    }

    public NarrativeCastMemberId CastMemberId { get; }

    public AuthoringQuestId OwningQuestId { get; }

    public string DisplayName { get; }

    public NarrativeIdentityReference? ActorIdentity { get; }

    public IReadOnlyList<NarrativeRoleId> RoleIds { get; }

    public string? AuthorNote { get; }

    public NarrativeAlignment Alignment { get; }

    public NarrativeCastMember WithRole(NarrativeRoleId roleId)
    {
        ArgumentNullException.ThrowIfNull(roleId);
        return RoleIds.Contains(roleId)
            ? this
            : new NarrativeCastMember(
                CastMemberId,
                OwningQuestId,
                DisplayName,
                ActorIdentity,
                RoleIds.Append(roleId),
                AuthorNote,
                Alignment);
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record NarrativeBindingSlot
{
    public NarrativeBindingSlot(
        AuthoringAliasId aliasId,
        AuthoringQuestId owningQuestId,
        string aliasName,
        NarrativeBindingTargetKind targetKind,
        NarrativeBindingIntent bindingIntent,
        IEnumerable<NarrativeAliasPurpose> purposes,
        NarrativeBindingOwnership ownership,
        NarrativeCastMemberId? linkedCastMemberId = null,
        NarrativeRoleId? primaryRoleId = null,
        NarrativeIdentityReference? boundIdentity = null,
        string? authorNote = null,
        SourceAliasReference? sourceAlias = null)
    {
        AliasId = aliasId ?? throw new ArgumentNullException(nameof(aliasId));
        OwningQuestId = owningQuestId
            ?? throw new ArgumentNullException(nameof(owningQuestId));
        ArgumentException.ThrowIfNullOrWhiteSpace(aliasName);
        ArgumentNullException.ThrowIfNull(purposes);
        AliasName = aliasName.Trim();
        TargetKind = targetKind;
        BindingIntent = bindingIntent;
        Purposes = Array.AsReadOnly(
            purposes.Distinct().OrderBy(value => value).ToArray());
        Ownership = ownership;
        LinkedCastMemberId = linkedCastMemberId;
        PrimaryRoleId = primaryRoleId;
        BoundIdentity = boundIdentity;
        AuthorNote = Normalize(authorNote);
        SourceAlias = sourceAlias;
    }

    public AuthoringAliasId AliasId { get; }

    public AuthoringQuestId OwningQuestId { get; }

    public string AliasName { get; }

    public NarrativeBindingTargetKind TargetKind { get; }

    public NarrativeBindingIntent BindingIntent { get; }

    public IReadOnlyList<NarrativeAliasPurpose> Purposes { get; }

    public NarrativeBindingOwnership Ownership { get; }

    public NarrativeCastMemberId? LinkedCastMemberId { get; }

    public NarrativeRoleId? PrimaryRoleId { get; }

    public NarrativeIdentityReference? BoundIdentity { get; }

    public string? AuthorNote { get; }

    public SourceAliasReference? SourceAlias { get; }

    public bool IsActorCompatible =>
        TargetKind == NarrativeBindingTargetKind.Actor;

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public abstract record AuthoringAliasReference
{
    private protected AuthoringAliasReference(AuthoringQuestId owningQuestId)
    {
        OwningQuestId = owningQuestId
            ?? throw new ArgumentNullException(nameof(owningQuestId));
    }

    public AuthoringQuestId OwningQuestId { get; }
}

public sealed record SourceAliasReference : AuthoringAliasReference
{
    public SourceAliasReference(
        AuthoringQuestId owningQuestId,
        string sourceQuestIdentity,
        int numericAliasId,
        string? rawValue = null)
        : base(owningQuestId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceQuestIdentity);
        if (numericAliasId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numericAliasId));
        }

        SourceQuestIdentity = sourceQuestIdentity.Trim();
        NumericAliasId = numericAliasId;
        RawValue = string.IsNullOrWhiteSpace(rawValue)
            ? numericAliasId.ToString(
                System.Globalization.CultureInfo.InvariantCulture)
            : rawValue.Trim();
    }

    public string SourceQuestIdentity { get; }

    public int NumericAliasId { get; }

    public string RawValue { get; }
}

public sealed record DraftAliasReference : AuthoringAliasReference
{
    public DraftAliasReference(
        AuthoringQuestId owningQuestId,
        AuthoringAliasId aliasId)
        : base(owningQuestId)
    {
        AliasId = aliasId ?? throw new ArgumentNullException(nameof(aliasId));
    }

    public AuthoringAliasId AliasId { get; }
}
