using System.ComponentModel;
using System.Windows;
using NarrativeWorkbench.Authoring;

namespace NarrativeWorkbench.App.Wpf;

public sealed class NarrativeGraphConnectionEndpointViewData
    : INotifyPropertyChanged, IDisposable
{
    private readonly NarrativeGraphNodeViewData _node;
    private readonly AuthoringPinDirection _direction;
    private readonly string? _pinId;
    private readonly IReadOnlyList<AuthoringPinSemantic> _preferredSemantics;
    private AuthoringGraphPinViewData? _pin;
    private NarrativeGraphEndpointResolutionStatus _resolutionStatus;
    private string _resolutionDiagnostic = string.Empty;

    public NarrativeGraphConnectionEndpointViewData(
        NarrativeGraphNodeViewData node,
        AuthoringPinDirection direction,
        string? pinId,
        IReadOnlyList<AuthoringPinSemantic> preferredSemantics)
    {
        _node = node ?? throw new ArgumentNullException(nameof(node));
        _direction = direction;
        _pinId = pinId;
        _preferredSemantics = preferredSemantics
            ?? throw new ArgumentNullException(nameof(preferredSemantics));
        _node.PropertyChanged += Node_PropertyChanged;
        ResolvePin();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Point Anchor => _pin?.Anchor ?? default;

    /// <summary>
    /// A stable graph-space endpoint that remains available when the node's
    /// connector template is outside the realized viewport.
    /// </summary>
    public Point DisplayAnchor => _pin?.HasValidAnchor == true
        ? _pin.Anchor
        : new Point(
            _node.Location.X
                + (_direction == AuthoringPinDirection.Output
                    ? _node.LogicalPresentationWidth
                    : 0),
            _node.Location.Y + Math.Max(60, _node.MinimapHeight) / 2);

    public bool HasValidAnchor => _pin?.HasValidAnchor == true;

    public string AnchorStatus => _pin?.AnchorStatus
        ?? "Connection endpoint unresolved";

    public bool UsesPinAnchor => _pin is not null;

    public NarrativeGraphEndpointResolutionStatus ResolutionStatus =>
        _resolutionStatus;

    public string ResolutionDiagnostic => _resolutionDiagnostic;

    public string? PinId => _pin?.PinId;

    internal AuthoringGraphPinViewData? Pin => _pin;

    public void Dispose()
    {
        _node.PropertyChanged -= Node_PropertyChanged;
        if (_pin is not null)
        {
            _pin.PropertyChanged -= Pin_PropertyChanged;
            _pin = null;
        }
    }

    private void Node_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NarrativeGraphNodeViewData.AuthoringPins))
        {
            ResolvePin();
        }
        else if (e.PropertyName is nameof(NarrativeGraphNodeViewData.Location)
                 or nameof(NarrativeGraphNodeViewData.MinimapHeight))
        {
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(DisplayAnchor)));
        }
    }

    private void Pin_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AuthoringGraphPinViewData.Anchor))
        {
            OnAnchorChanged();
        }
        else if (e.PropertyName == nameof(
                     AuthoringGraphPinViewData.HasValidAnchor))
        {
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(HasValidAnchor)));
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(AnchorStatus)));
        }
    }

    private void ResolvePin()
    {
        var result = _node.ResolveAuthoringPin(
            _direction,
            _pinId,
            _preferredSemantics);
        var resolved = result.Pin;
        var resolutionChanged = result.Status != _resolutionStatus
            || !string.Equals(
                result.Diagnostic,
                _resolutionDiagnostic,
                StringComparison.Ordinal);
        _resolutionStatus = result.Status;
        _resolutionDiagnostic = result.Diagnostic;
        if (ReferenceEquals(resolved, _pin))
        {
            if (resolutionChanged)
            {
                PropertyChanged?.Invoke(this,
                    new PropertyChangedEventArgs(nameof(ResolutionStatus)));
                PropertyChanged?.Invoke(this,
                    new PropertyChangedEventArgs(nameof(ResolutionDiagnostic)));
            }
            return;
        }
        if (_pin is not null) _pin.PropertyChanged -= Pin_PropertyChanged;
        _pin = resolved;
        if (_pin is not null) _pin.PropertyChanged += Pin_PropertyChanged;
        OnAnchorChanged();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UsesPinAnchor)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PinId)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(HasValidAnchor)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(AnchorStatus)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(ResolutionStatus)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(ResolutionDiagnostic)));
    }

    private void OnAnchorChanged() =>
        NotifyAnchorStateChanged();

    private void NotifyAnchorStateChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Anchor)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(DisplayAnchor)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(HasValidAnchor)));
        PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(AnchorStatus)));
    }
}

public enum NarrativeGraphEndpointResolutionStatus
{
    Resolved,
    Unresolved,
    Ambiguous,
}
