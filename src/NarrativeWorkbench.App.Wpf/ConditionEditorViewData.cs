using System.ComponentModel;
using System.Runtime.CompilerServices;
using NarrativeWorkbench.Authoring;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.App.Wpf;

public sealed record ConditionCategoryOption(
    ConditionCategory Category,
    string DisplayLabel)
{
    public override string ToString() => DisplayLabel;
}

public sealed class ConditionEditorFieldViewData : INotifyPropertyChanged
{
    private string? _value;
    private readonly Action<ConditionEditorFieldViewData, string?> _changed;

    public ConditionEditorFieldViewData(
        ConditionParameterDefinition definition,
        ConditionParameterValue? value,
        Action<ConditionEditorFieldViewData, string?> changed,
        IEnumerable<string>? validationMessages = null,
        bool isModified = false)
    {
        Definition = definition;
        _value = value?.Value;
        DisplayValue = value?.EffectiveDisplay;
        IsResolved = value?.IsResolved ?? true;
        _changed = changed;
        ValidationMessages = Array.AsReadOnly(
            (validationMessages ?? []).ToArray());
        IsModified = isModified;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ConditionParameterDefinition Definition { get; }

    public string ParameterId => Definition.ParameterId;

    public string Label => Definition.DisplayLabel;

    public string HelpText => Definition.HelpText;

    public ConditionParameterKind Kind => Definition.Kind;

    public string ExpectedTypes => Definition.AllowedIdentityRecordTypes.Count == 0
        ? string.Empty
        : string.Join(", ", Definition.AllowedIdentityRecordTypes);

    public string? DisplayValue { get; }

    public bool IsResolved { get; }

    public bool IsRequired => Definition.IsRequired;

    public bool IsModified { get; }

    public IReadOnlyList<string> ValidationMessages { get; }

    public bool HasValidationMessages => ValidationMessages.Count > 0;

    public string? Value
    {
        get => _value;
        set
        {
            if (_value == value)
            {
                return;
            }
            _value = value;
            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(nameof(Value)));
            _changed(this, value);
        }
    }
}
