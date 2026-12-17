using System.Collections.ObjectModel;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimNarrativeNode
{
    public SkyrimNarrativeNode(
        string projectionIdentifier,
        SkyrimNarrativeNodeKind kind,
        string displayLabel,
        IEnumerable<SkyrimTopologySourceIdentity> sourceIdentities,
        SkyrimNarrativeSourceState sourceState,
        IEnumerable<string>? conditions = null,
        string? speakerDisplayName = null,
        SkyrimDialogueEntryRole entryRoles =
            SkyrimDialogueEntryRole.Unknown,
        SkyrimSpeakerResolution? speakerResolution = null,
        bool endsConversationFlag = false,
        bool hasContinuation = false,
        SkyrimDialogueSourcePattern sourcePattern =
            SkyrimDialogueSourcePattern.Ordinary,
        IReadOnlyDictionary<string, string>? metadata = null,
        IEnumerable<SkyrimNarrativeResponseLine>? responseLines = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectionIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayLabel);
        ArgumentNullException.ThrowIfNull(sourceIdentities);

        var identities = sourceIdentities
            .DistinctBy(identity => identity.Identifier, StringComparer.Ordinal)
            .ToArray();
        if (identities.Length == 0)
        {
            throw new ArgumentException(
                "A narrative node must retain at least one topology source identity.",
                nameof(sourceIdentities));
        }

        ProjectionIdentifier = projectionIdentifier;
        Kind = kind;
        DisplayLabel = displayLabel;
        SourceIdentities = Array.AsReadOnly(identities);
        SourceState = sourceState;
        Conditions = Array.AsReadOnly((conditions ?? []).ToArray());
        SpeakerDisplayName = string.IsNullOrWhiteSpace(speakerDisplayName)
            ? null
            : speakerDisplayName.Trim();
        EntryRoles = entryRoles;
        SpeakerResolution = speakerResolution;
        EndsConversationFlag = endsConversationFlag;
        HasContinuation = hasContinuation;
        SourcePattern = sourcePattern;
        Metadata = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(
                metadata ?? new Dictionary<string, string>(),
                StringComparer.Ordinal));
        ResponseLines = Array.AsReadOnly((responseLines ?? [])
            .OrderBy(value => value.SourceOrder)
            .ThenBy(value => value.ResponseNumber)
            .ToArray());
    }

    public string ProjectionIdentifier { get; }

    public SkyrimNarrativeNodeKind Kind { get; }

    public string DisplayLabel { get; }

    public IReadOnlyList<SkyrimTopologySourceIdentity> SourceIdentities { get; }

    public SkyrimNarrativeSourceState SourceState { get; }

    public IReadOnlyList<string> Conditions { get; }

    public string? SpeakerDisplayName { get; }

    public SkyrimDialogueEntryRole EntryRoles { get; }

    public SkyrimSpeakerResolution? SpeakerResolution { get; }

    public bool EndsConversationFlag { get; }

    public bool HasContinuation { get; }

    public SkyrimDialogueSourcePattern SourcePattern { get; }

    public IReadOnlyDictionary<string, string> Metadata { get; }

    public IReadOnlyList<SkyrimNarrativeResponseLine> ResponseLines { get; }
}
