namespace NarrativeWorkbench.Bethesda.Skyrim;

[Flags]
public enum SkyrimDialogueEntryRole
{
    Unknown = 0,
    BranchRoot = 1,
    ContinuationEntry = 2,
    SceneEntry = 4,
    SharedEntry = 8,
}

public enum SkyrimDialogueSourcePattern
{
    Ordinary,
    Shared,
    ExternalOrUnresolved,
    SceneOwned,
    Unknown,
}

public enum SkyrimSpeakerResolutionStatus
{
    Resolved,
    Ambiguous,
    Partial,
    Unresolved,
    Invalid,
    Pending,
}

public sealed record SkyrimSpeakerCandidate(
    string SourceIdentity,
    string DisplayLabel,
    string Evidence,
    string? SourceAliasIdentifier = null,
    string? CanonicalSourceIdentity = null)
{
    /// <summary>
    /// Identity used when comparing candidates for speaker ambiguity.  A
    /// placed reference may retain its raw source identity for provenance
    /// while resolving to an actor-base identity for this comparison.
    /// </summary>
    public string CanonicalIdentity =>
        string.IsNullOrWhiteSpace(CanonicalSourceIdentity)
            ? SourceIdentity
            : CanonicalSourceIdentity;
}

public sealed record SkyrimSpeakerResolution
{
    public SkyrimSpeakerResolution(
        SkyrimSpeakerResolutionStatus status,
        IEnumerable<SkyrimSpeakerCandidate>? candidates = null,
        string? diagnostic = null)
    {
        Status = status;
        var normalized = SkyrimSpeakerCandidateMerger
            .Collapse(candidates ?? []);
        if (status == SkyrimSpeakerResolutionStatus.Resolved)
        {
            normalized = SkyrimSpeakerCandidateMerger
                .CollapseSupportingEvidence(normalized);
        }
        Candidates = Array.AsReadOnly(normalized
            .OrderBy(value => value.CanonicalIdentity,
                StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value.SourceIdentity, StringComparer.Ordinal)
            .ToArray());
        Diagnostic = string.IsNullOrWhiteSpace(diagnostic)
            ? null
            : diagnostic.Trim();
    }

    public SkyrimSpeakerResolutionStatus Status { get; }

    public IReadOnlyList<SkyrimSpeakerCandidate> Candidates { get; }

    public string? Diagnostic { get; }

    public SkyrimSpeakerCandidate? ResolvedCandidate =>
        Status == SkyrimSpeakerResolutionStatus.Resolved
            ? Candidates.FirstOrDefault(candidate =>
                !string.IsNullOrWhiteSpace(candidate.DisplayLabel)
                && !candidate.DisplayLabel.StartsWith(
                    "[Unresolved ",
                    StringComparison.Ordinal)
                && !string.Equals(
                    candidate.DisplayLabel,
                    candidate.SourceIdentity,
                    StringComparison.OrdinalIgnoreCase))
            : null;
}

internal static class SkyrimSpeakerCandidateMerger
{
    public static IReadOnlyList<SkyrimSpeakerCandidate> Collapse(
        IEnumerable<SkyrimSpeakerCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        return candidates
            .Where(candidate => !string.IsNullOrWhiteSpace(
                candidate.SourceIdentity))
            .GroupBy(candidate => candidate.CanonicalIdentity,
                StringComparer.OrdinalIgnoreCase)
            .Select(Merge)
            .ToArray();
    }

    public static IReadOnlyList<SkyrimSpeakerCandidate>
        CollapseSupportingEvidence(
            IReadOnlyList<SkyrimSpeakerCandidate> candidates)
    {
        var resolved = candidates
            .Where(value => IsResolvedDisplay(value.DisplayLabel)
                && !string.Equals(
                    value.DisplayLabel,
                    value.SourceIdentity,
                    StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (resolved.Length != 1 || candidates.Count == 1)
        {
            return candidates;
        }

        var primary = resolved[0];
        var supporting = candidates.Where(value =>
            !string.Equals(
                value.CanonicalIdentity,
                primary.CanonicalIdentity,
                StringComparison.OrdinalIgnoreCase));
        return [MergeValues(
            new[] { primary }.Concat(supporting),
            primary.CanonicalIdentity)];
    }

    private static SkyrimSpeakerCandidate Merge(
        IGrouping<string, SkyrimSpeakerCandidate> group)
        => MergeValues(group, group.Key);

    private static SkyrimSpeakerCandidate MergeValues(
        IEnumerable<SkyrimSpeakerCandidate> values,
        string canonicalIdentity)
    {
        var ordered = values
            .OrderByDescending(value => IsResolvedDisplay(
                value.DisplayLabel))
            .ThenByDescending(value => value.SourceAliasIdentifier is not null)
            .ThenBy(value => value.Evidence, StringComparer.Ordinal)
            .ThenBy(value => value.SourceIdentity, StringComparer.Ordinal)
            .ToArray();
        var primary = ordered[0];
        var sourceIdentities = ordered
            .Select(value => value.SourceIdentity)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var evidence = ordered
            .Select(value => value.Evidence)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (sourceIdentities.Length > 1)
        {
            evidence.Add(
                "Source identities: "
                + string.Join(", ", sourceIdentities));
        }

        return primary with
        {
            Evidence = string.Join("; ", evidence),
            CanonicalSourceIdentity = canonicalIdentity,
        };
    }

    private static bool IsResolvedDisplay(string? display) =>
        !string.IsNullOrWhiteSpace(display)
        && !display.StartsWith("[Unresolved ", StringComparison.Ordinal);
}
