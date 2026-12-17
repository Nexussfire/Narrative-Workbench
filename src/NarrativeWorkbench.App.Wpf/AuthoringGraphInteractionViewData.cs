using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf;

public enum AuthoringPinTargetState
{
    Neutral,
    Source,
    Compatible,
    Incompatible,
}

internal enum NarrativeGraphPinAnchorProviderKind
{
    None,
    Interactive,
    Passive,
}

public sealed class AuthoringGraphPinViewData : INotifyPropertyChanged
{
    private Point _anchor;
    private bool _hasValidAnchor;
    private object? _interactiveAnchorProvider;
    private Point _interactiveAnchor;
    private object? _passiveAnchorProvider;
    private Point _passiveAnchor;
    private int _connectionCount;
    private AuthoringPinTargetState _targetState;

    public AuthoringGraphPinViewData(
        NarrativeGraphNodeViewData node,
        AuthoringPinDefinition definition)
    {
        Node = node;
        Definition = definition;
    }

    public NarrativeGraphNodeViewData Node { get; }

    public AuthoringPinDefinition Definition { get; private set; }

    public string PinId => Definition.PinId;

    public string Label => Definition.Label;

    public string Description => Definition.Description;

    public bool IsInput =>
        Definition.Direction == AuthoringPinDirection.Input;

    public bool CanStartConnection => !IsInput && Node.ArePinsVisible;

    public bool IsInteractionEnabled => Node.ArePinsVisible;

    public int ConnectionCount => _connectionCount;

    public bool IsConnected => ConnectionCount > 0;

    public bool HasMultipleConnections => ConnectionCount > 1;

    internal NarrativeGraphPinAnchorProviderKind AnchorProvider =>
        _interactiveAnchorProvider is not null
            ? NarrativeGraphPinAnchorProviderKind.Interactive
            : _passiveAnchorProvider is not null
                ? NarrativeGraphPinAnchorProviderKind.Passive
                : NarrativeGraphPinAnchorProviderKind.None;

    public AuthoringPinTargetState TargetState => _targetState;

    public bool IsCompatibleTarget =>
        TargetState == AuthoringPinTargetState.Compatible;

    public bool IsIncompatibleTarget =>
        TargetState == AuthoringPinTargetState.Incompatible;

    public string CompatibilityFamily => Definition.Semantic switch
    {
        AuthoringPinSemantic.AppliesTo or AuthoringPinSemantic.Conditions =>
            "Condition gate",
        AuthoringPinSemantic.EnterMenu => "Dialogue menu entry",
        AuthoringPinSemantic.ReturnToMenu => "Dialogue menu return",
        AuthoringPinSemantic.SelectedPath => "Player-choice path",
        AuthoringPinSemantic.EndFlow => "Terminal flow",
        AuthoringPinSemantic.Complete
            when Node.AuthoringNode?.Kind == AuthoringNodeKind.SceneTransition =>
            "Scene transition",
        AuthoringPinSemantic.SceneIntoTopic => "Scene transition",
        AuthoringPinSemantic.ContinueIntoTopic => "Return / topic link",
        _ => "Narrative flow",
    };

    public Brush CompatibilityBrush =>
        Application.Current?.TryFindResource(Definition.Semantic switch
        {
            AuthoringPinSemantic.AppliesTo or AuthoringPinSemantic.Conditions =>
                "Brush.DiagnosticWarning",
            AuthoringPinSemantic.ReturnToMenu => "Brush.GraphReturn",
            AuthoringPinSemantic.EndFlow => "Brush.SecondaryText",
            AuthoringPinSemantic.Complete
                when Node.AuthoringNode?.Kind == AuthoringNodeKind.SceneTransition =>
                "Brush.Category.Scene",
            AuthoringPinSemantic.SceneIntoTopic => "Brush.Category.Scene",
            AuthoringPinSemantic.ContinueIntoTopic => "Brush.GraphReturn",
            _ => "Brush.Category.Dialogue",
        }) as Brush ?? Brushes.Gray;

    public string Guidance =>
        $"{Definition.Direction}: {Label}. {CompatibilityFamily} pin. "
        + "Begin on an output pin and finish on a compatible input pin.";

    public Point Anchor
    {
        get => _anchor;
        set
        {
            if (_anchor == value) return;
            _anchor = value;
            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(nameof(Anchor)));
        }
    }

    public bool HasValidAnchor
    {
        get => _hasValidAnchor;
        set
        {
            if (_hasValidAnchor == value) return;
            _hasValidAnchor = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AnchorStatus));
        }
    }

    public string AnchorStatus => AnchorProvider switch
    {
        NarrativeGraphPinAnchorProviderKind.Interactive =>
            "Measured by visible connector",
        NarrativeGraphPinAnchorProviderKind.Passive =>
            "Measured by passive presenter",
        _ => "Never measured",
    };

    internal void SetInteractiveAnchor(object provider, Point anchor)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _interactiveAnchorProvider = provider;
        _interactiveAnchor = anchor;
        PublishEffectiveAnchor();
    }

    internal void InvalidateInteractiveAnchor(object provider)
    {
        if (!ReferenceEquals(_interactiveAnchorProvider, provider)) return;
        _interactiveAnchorProvider = null;
        PublishEffectiveAnchor();
    }

    internal void SetPassiveAnchor(object provider, Point anchor)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _passiveAnchorProvider = provider;
        _passiveAnchor = anchor;
        PublishEffectiveAnchor();
    }

    internal void InvalidatePassiveAnchor(object provider)
    {
        if (!ReferenceEquals(_passiveAnchorProvider, provider)) return;
        _passiveAnchorProvider = null;
        PublishEffectiveAnchor();
    }

    private void PublishEffectiveAnchor()
    {
        if (_interactiveAnchorProvider is not null)
        {
            Anchor = _interactiveAnchor;
            HasValidAnchor = true;
        }
        else if (_passiveAnchorProvider is not null)
        {
            Anchor = _passiveAnchor;
            HasValidAnchor = true;
        }
        else
        {
            HasValidAnchor = false;
        }
        OnPropertyChanged(nameof(AnchorProvider));
        OnPropertyChanged(nameof(AnchorStatus));
    }

    internal void UpdateDefinition(AuthoringPinDefinition definition)
    {
        if (Definition == definition)
        {
            return;
        }

        Definition = definition;
        OnPropertyChanged(nameof(PinId));
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(IsInput));
        OnPropertyChanged(nameof(CanStartConnection));
        OnPropertyChanged(nameof(CompatibilityFamily));
        OnPropertyChanged(nameof(CompatibilityBrush));
        OnPropertyChanged(nameof(Guidance));
    }

    internal void SetConnectionCount(int count)
    {
        count = Math.Max(0, count);
        if (_connectionCount == count) return;
        _connectionCount = count;
        OnPropertyChanged(nameof(ConnectionCount));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(HasMultipleConnections));
    }

    internal void SetTargetState(AuthoringPinTargetState state)
    {
        if (_targetState == state) return;
        _targetState = state;
        OnPropertyChanged(nameof(TargetState));
        OnPropertyChanged(nameof(IsCompatibleTarget));
        OnPropertyChanged(nameof(IsIncompatibleTarget));
    }

    internal void NotifyInteractionModeChanged()
    {
        OnPropertyChanged(nameof(CanStartConnection));
        OnPropertyChanged(nameof(IsInteractionEnabled));
        OnPropertyChanged(nameof(Guidance));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed class PendingAuthoringConnectionViewData
    : INotifyPropertyChanged
{
    private AuthoringGraphPinViewData? _source;
    private AuthoringGraphPinViewData? _target;
    private bool _isVisible;
    private Point _targetLocation;
    private AuthoringGraphPinViewData? _hoverTarget;
    private AuthoringConnectionValidationResult? _hoverValidation;

    public event PropertyChangedEventHandler? PropertyChanged;

    public AuthoringGraphPinViewData? Source
    {
        get => _source;
        set
        {
            if (SetField(ref _source, value))
            {
                OnPropertyChanged(nameof(ConnectionBrush));
                OnPropertyChanged(nameof(StrokeDashArray));
                OnPropertyChanged(nameof(RelationshipLabel));
            }
        }
    }

    public AuthoringGraphPinViewData? Target
    {
        get => _target;
        set => SetField(ref _target, value);
    }

    public AuthoringGraphPinViewData? HoverTarget
    {
        get => _hoverTarget;
        set
        {
            if (!SetField(ref _hoverTarget, value)) return;
            OnPropertyChanged(nameof(RelationshipLabel));
        }
    }

    public AuthoringConnectionValidationResult? HoverValidation
    {
        get => _hoverValidation;
        set
        {
            if (!SetField(ref _hoverValidation, value)) return;
            OnPropertyChanged(nameof(RelationshipLabel));
        }
    }

    public bool IsVisible
    {
        get => _isVisible;
        set => SetField(ref _isVisible, value);
    }

    public Point TargetLocation
    {
        get => _targetLocation;
        set => SetField(ref _targetLocation, value);
    }

    public string RelationshipLabel => HoverValidation is { IsValid: false } invalid
        ? $"Unavailable: {invalid.Message}"
        : Source is not null && HoverTarget is not null
            ? RelationshipLabelFor(Source, HoverTarget)
            : Source?.Definition.Semantic switch
            {
                AuthoringPinSemantic.AppliesTo => "Condition",
                AuthoringPinSemantic.Complete => "Scene or flow",
                AuthoringPinSemantic.SelectedPath => "Selected path",
                _ => "Compatible flow",
            };

    public Brush ConnectionBrush =>
        Application.Current?.TryFindResource(Source?.Definition.Semantic switch
        {
            AuthoringPinSemantic.AppliesTo => "Brush.DiagnosticWarning",
            AuthoringPinSemantic.SceneIntoTopic => "Brush.Category.Scene",
            AuthoringPinSemantic.ContinueIntoTopic => "Brush.GraphReturn",
            _ => "Brush.Category.Dialogue",
        }) as Brush ?? Brushes.Gray;

    public DoubleCollection? StrokeDashArray =>
        Source?.Definition.Semantic switch
        {
            AuthoringPinSemantic.AppliesTo => new DoubleCollection([3, 2]),
            AuthoringPinSemantic.SceneIntoTopic =>
                new DoubleCollection([2, 2]),
            AuthoringPinSemantic.ContinueIntoTopic =>
                new DoubleCollection([6, 2]),
            _ => null,
        };

    public void Reset()
    {
        Source = null;
        Target = null;
        HoverTarget = null;
        HoverValidation = null;
        IsVisible = false;
    }

    private static string RelationshipLabelFor(
        AuthoringGraphPinViewData source,
        AuthoringGraphPinViewData target) => target.Definition.Semantic switch
    {
        AuthoringPinSemantic.Conditions => "Condition",
        AuthoringPinSemantic.ReturnToMenu => "Return to menu",
        AuthoringPinSemantic.EnterMenu => "Menu transition",
        AuthoringPinSemantic.ContinueIntoTopic => "Return / topic link",
        AuthoringPinSemantic.SceneIntoTopic => "Scene",
        AuthoringPinSemantic.EndFlow => "Terminal",
        AuthoringPinSemantic.PresentedBy => "Present choice",
        _ when source.Definition.Semantic == AuthoringPinSemantic.SelectedPath =>
            "Selected path",
        _ => "Flow",
    };

    private bool SetField<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
}

internal sealed class RelayCommand<T>(
    Action<T?> execute,
    Predicate<T?>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) =>
        canExecute?.Invoke(parameter is T value ? value : default) ?? true;

    public void Execute(object? parameter) =>
        execute(parameter is T value ? value : default);

    public void RaiseCanExecuteChanged() =>
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
