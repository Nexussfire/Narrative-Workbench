using System.ComponentModel;
using System.Runtime.CompilerServices;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public sealed class QuestAliasInspectorViewData : INotifyPropertyChanged
{
    private readonly IAuthoringSession? _session;
    private NarrativeBindingSlot _slot;

    public QuestAliasInspectorViewData(
        NarrativeBindingSlot slot,
        IAuthoringSession? session = null,
        SourceAliasProjection? source = null)
    {
        _slot = slot ?? throw new ArgumentNullException(nameof(slot));
        _session = session;
        Source = source;
        RoleOptions =
        [
            new QuestAliasRoleOptionViewData(null, "(none)"),
            .. (_session?.Document.Roles ?? [])
                .OrderBy(role => role.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Select(role => new QuestAliasRoleOptionViewData(
                    role.RoleId,
                    role.DisplayName)),
        ];
        PurposeOptions = Enum.GetValues<NarrativeAliasPurpose>()
            .Select(purpose => new QuestAliasPurposeOptionViewData(
                purpose,
                _slot.Purposes.Contains(purpose),
                SetPurpose))
            .ToArray();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AuthoringAliasId AliasId => _slot.AliasId;

    public SourceAliasProjection? Source { get; }

    public string AliasName
    {
        get => _slot.AliasName;
        set
        {
            if (!CanEdit || string.IsNullOrWhiteSpace(value)
                || string.Equals(
                    value.Trim(),
                    _slot.AliasName,
                    StringComparison.Ordinal))
            {
                return;
            }

            Replace(Copy(aliasName: value.Trim()));
        }
    }

    public NarrativeBindingTargetKind TargetKind => _slot.TargetKind;

    public NarrativeBindingIntent BindingIntent
    {
        get => _slot.BindingIntent;
        set
        {
            if (!CanEdit || value == _slot.BindingIntent)
            {
                return;
            }

            Replace(Copy(bindingIntent: value));
        }
    }

    public string Purposes => _slot.Purposes.Count == 0
        ? "(none)"
        : string.Join(", ", _slot.Purposes.Select(SplitName));

    public string NarrativeRole =>
        _slot.PrimaryRoleId is null
            ? "(none)"
            : _session?.Document.Roles.FirstOrDefault(role =>
                role.RoleId == _slot.PrimaryRoleId)?.DisplayName
                ?? _slot.PrimaryRoleId.Value;

    public IReadOnlyList<QuestAliasRoleOptionViewData> RoleOptions { get; }

    public QuestAliasRoleOptionViewData SelectedRole
    {
        get => RoleOptions.FirstOrDefault(option =>
            option.RoleId == _slot.PrimaryRoleId) ?? RoleOptions[0];
        set
        {
            if (!CanEdit || value.RoleId == _slot.PrimaryRoleId)
            {
                return;
            }

            Replace(Copy(
                primaryRoleId: value.RoleId,
                preservePrimaryRole: false));
            Notify(nameof(NarrativeRole));
        }
    }

    public IReadOnlyList<QuestAliasPurposeOptionViewData> PurposeOptions
        { get; }

    public string BindingSummary =>
        _slot.BoundIdentity?.DisplayLabel
        ?? SplitName(_slot.BindingIntent.ToString());

    public bool CanEdit =>
        _slot.Ownership == NarrativeBindingOwnership.DraftOwned
        && _session is not null;

    public bool IsSourceBacked =>
        _slot.Ownership == NarrativeBindingOwnership.SourceBacked;

    public string OwnershipLabel => IsSourceBacked
        ? "Imported source alias"
        : "Draft-owned Quest Alias";

    public string SourceSummary => Source is not null
        ? $"Source alias ID: {Source.Reference.NumericAliasId}"
            + Environment.NewLine
            + $"Source identity: {Source.SourceIdentifier}"
            + Environment.NewLine
            + $"Source role type: {Source.SourceRoleType}"
        : "This Quest Alias exists only inside Narrative Workbench."
            + Environment.NewLine
            + "No Skyrim Alias ID has been allocated.";

    public IReadOnlyList<NarrativeBindingIntent> BindingIntents { get; } =
        Enum.GetValues<NarrativeBindingIntent>();

    private NarrativeBindingSlot Copy(
        string? aliasName = null,
        NarrativeBindingIntent? bindingIntent = null,
        NarrativeRoleId? primaryRoleId = null,
        bool preservePrimaryRole = true,
        IEnumerable<NarrativeAliasPurpose>? purposes = null) =>
        new(
            _slot.AliasId,
            _slot.OwningQuestId,
            aliasName ?? _slot.AliasName,
            _slot.TargetKind,
            bindingIntent ?? _slot.BindingIntent,
            purposes ?? _slot.Purposes,
            _slot.Ownership,
            _slot.LinkedCastMemberId,
            preservePrimaryRole ? _slot.PrimaryRoleId : primaryRoleId,
            _slot.BoundIdentity,
            _slot.AuthorNote,
            _slot.SourceAlias);

    private void Replace(NarrativeBindingSlot replacement)
    {
        if (_session?.ReplaceBindingSlot(replacement) != true)
        {
            return;
        }

        _slot = replacement;
        Notify(nameof(AliasName));
        Notify(nameof(BindingIntent));
        Notify(nameof(BindingSummary));
    }

    private void SetPurpose(
        NarrativeAliasPurpose purpose,
        bool selected)
    {
        if (!CanEdit)
        {
            return;
        }

        var purposes = selected
            ? _slot.Purposes.Append(purpose).Distinct()
            : _slot.Purposes.Where(value => value != purpose);
        Replace(Copy(purposes: purposes));
        Notify(nameof(Purposes));
    }

    private void Notify([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));

    private static string SplitName(NarrativeAliasPurpose value) =>
        SplitName(value.ToString());

    private static string SplitName(string value)
    {
        var result = new System.Text.StringBuilder(value.Length + 4);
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

public sealed record QuestAliasRoleOptionViewData(
    NarrativeRoleId? RoleId,
    string DisplayName);

public sealed class QuestAliasPurposeOptionViewData : INotifyPropertyChanged
{
    private readonly Action<NarrativeAliasPurpose, bool> _changed;
    private bool _isSelected;

    public QuestAliasPurposeOptionViewData(
        NarrativeAliasPurpose purpose,
        bool isSelected,
        Action<NarrativeAliasPurpose, bool> changed)
    {
        Purpose = purpose;
        _isSelected = isSelected;
        _changed = changed;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public NarrativeAliasPurpose Purpose { get; }

    public string DisplayName
    {
        get
        {
            var value = Purpose.ToString();
            return string.Concat(value.Select((character, index) =>
                index > 0 && char.IsUpper(character)
                    ? $" {character}"
                    : character.ToString()));
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;
            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(nameof(IsSelected)));
            _changed(Purpose, value);
        }
    }
}
