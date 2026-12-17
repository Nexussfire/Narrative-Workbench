using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public enum SkyrimNarrativeRegionEvidenceKind
{
    DialogueView,
    Scene,
    Branch,
    Topic,
    Unresolved,
}

public enum SkyrimNarrativeEvidenceStatus
{
    Proven,
    Partial,
    Unproven,
    Unresolved,
}

public enum SkyrimNarrativeTurnNodeRole
{
    Unknown,
    Prompt,
    ChoiceSet,
    Choice,
    Response,
    Continuation,
    Condition,
    Terminal,
    Scene,
    Unresolved,
}

public enum SkyrimNarrativeTurnRelationshipKind
{
    Entry,
    EntryCandidate,
    MenuTransition,
    ChoiceRoute,
    ResponseContinuation,
    ReturnOrReoffer,
    ConditionGate,
    Terminal,
    Scene,
    Unresolved,
}

public sealed record SkyrimNarrativeRegionDescriptor
{
    public SkyrimNarrativeRegionDescriptor(
        string regionKey,
        string displayLabel,
        SkyrimNarrativeRegionEvidenceKind evidenceKind,
        SkyrimNarrativeEvidenceStatus evidenceStatus,
        IEnumerable<string> memberNodeIdentifiers,
        IEnumerable<string>? evidenceIdentifiers = null,
        IEnumerable<string>? alternateRegionKeys = null,
        string? diagnostic = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(regionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);
        ArgumentNullException.ThrowIfNull(memberNodeIdentifiers);

        RegionKey = regionKey;
        DisplayLabel = displayLabel;
        EvidenceKind = evidenceKind;
        EvidenceStatus = evidenceStatus;
        MemberNodeIdentifiers = Array.AsReadOnly(
            memberNodeIdentifiers
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray());
        EvidenceIdentifiers = Array.AsReadOnly(
            (evidenceIdentifiers ?? [])
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray());
        AlternateRegionKeys = Array.AsReadOnly(
            (alternateRegionKeys ?? [])
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray());
        Diagnostic = string.IsNullOrWhiteSpace(diagnostic)
            ? null
            : diagnostic.Trim();
    }

    public string RegionKey { get; }

    public string DisplayLabel { get; }

    public SkyrimNarrativeRegionEvidenceKind EvidenceKind { get; }

    public SkyrimNarrativeEvidenceStatus EvidenceStatus { get; }

    public IReadOnlyList<string> MemberNodeIdentifiers { get; }

    public IReadOnlyList<string> EvidenceIdentifiers { get; }

    public IReadOnlyList<string> AlternateRegionKeys { get; }

    public string? Diagnostic { get; }
}

public sealed record SkyrimNarrativeTurnNodeContext
{
    public SkyrimNarrativeTurnNodeContext(
        string nodeIdentifier,
        SkyrimNarrativeTurnNodeRole role,
        string? regionKey = null,
        string? orderLabel = null,
        SkyrimNarrativeEvidenceStatus evidenceStatus =
            SkyrimNarrativeEvidenceStatus.Unproven,
        string? diagnostic = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeIdentifier);
        NodeIdentifier = nodeIdentifier;
        Role = role;
        RegionKey = string.IsNullOrWhiteSpace(regionKey) ? null : regionKey;
        OrderLabel = string.IsNullOrWhiteSpace(orderLabel) ? null : orderLabel;
        EvidenceStatus = evidenceStatus;
        Diagnostic = string.IsNullOrWhiteSpace(diagnostic)
            ? null
            : diagnostic.Trim();
    }

    public string NodeIdentifier { get; }

    public SkyrimNarrativeTurnNodeRole Role { get; }

    public string? RegionKey { get; }

    public string? OrderLabel { get; }

    public SkyrimNarrativeEvidenceStatus EvidenceStatus { get; }

    public string? Diagnostic { get; }
}

public sealed record SkyrimNarrativeTurnConnectionContext
{
    public SkyrimNarrativeTurnConnectionContext(
        string connectionIdentifier,
        SkyrimNarrativeTurnRelationshipKind relationshipKind,
        SkyrimNarrativeEvidenceStatus evidenceStatus =
            SkyrimNarrativeEvidenceStatus.Unproven,
        int? order = null,
        string? diagnostic = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionIdentifier);
        ConnectionIdentifier = connectionIdentifier;
        RelationshipKind = relationshipKind;
        EvidenceStatus = evidenceStatus;
        Order = order;
        Diagnostic = string.IsNullOrWhiteSpace(diagnostic)
            ? null
            : diagnostic.Trim();
    }

    public string ConnectionIdentifier { get; }

    public SkyrimNarrativeTurnRelationshipKind RelationshipKind { get; }

    public SkyrimNarrativeEvidenceStatus EvidenceStatus { get; }

    public int? Order { get; }

    public string? Diagnostic { get; }
}

public sealed class SkyrimNarrativeConversationContext
{
    public static SkyrimNarrativeConversationContext Empty { get; } =
        new([], [], [], []);

    public SkyrimNarrativeConversationContext(
        IEnumerable<SkyrimNarrativeRegionDescriptor> regions,
        IEnumerable<SkyrimNarrativeTurnNodeContext> nodeContexts,
        IEnumerable<SkyrimNarrativeTurnConnectionContext> connectionContexts,
        IEnumerable<string> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(nodeContexts);
        ArgumentNullException.ThrowIfNull(connectionContexts);
        ArgumentNullException.ThrowIfNull(diagnostics);

        Regions = Array.AsReadOnly(regions.ToArray());
        NodeContexts = new ReadOnlyDictionary<string, SkyrimNarrativeTurnNodeContext>(
            nodeContexts.ToDictionary(value => value.NodeIdentifier,
                StringComparer.Ordinal));
        ConnectionContexts = new ReadOnlyDictionary<string, SkyrimNarrativeTurnConnectionContext>(
            connectionContexts.ToDictionary(value => value.ConnectionIdentifier,
                StringComparer.Ordinal));
        Diagnostics = Array.AsReadOnly(
            diagnostics
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.Ordinal)
                .ToArray());
    }

    public IReadOnlyList<SkyrimNarrativeRegionDescriptor> Regions { get; }

    public IReadOnlyDictionary<string, SkyrimNarrativeTurnNodeContext> NodeContexts { get; }

    public IReadOnlyDictionary<string, SkyrimNarrativeTurnConnectionContext> ConnectionContexts { get; }

    public IReadOnlyList<string> Diagnostics { get; }
}
