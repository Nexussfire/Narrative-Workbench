namespace NarrativeWorkbench.ReferenceFormat;

public static class NwrefValidator
{
    public static void Validate(NwrefDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var header = document.Header;

        if (header.FormatVersion < NwrefFormatVersion.OldestReadable
            || header.FormatVersion > NwrefFormatVersion.Current)
        {
            throw new NwrefUnsupportedVersionException(
                $"Unsupported NWREF format version {header.FormatVersion}. "
                + $"This reader supports versions "
                + $"{NwrefFormatVersion.OldestReadable} through "
                + $"{NwrefFormatVersion.Current}.");
        }

        RequireText(header.AdapterIdentifier, "adapter identifier");
        RequireText(header.SourcePluginFilename, "source plugin filename");
        if (header.SourceFileSize < 0)
        {
            throw new NwrefValidationException(
                "The source file size cannot be negative.");
        }

        if (header.SourceSha256.Length != 64
            || !header.SourceSha256.All(Uri.IsHexDigit))
        {
            throw new NwrefValidationException(
                "The source SHA-256 must contain exactly 64 hexadecimal characters.");
        }

        if (header.TotalIdentityRecordCount != document.Identities.Count)
        {
            throw new NwrefValidationException(
                "The header identity count does not match the payload.");
        }

        var previousIdentity = string.Empty;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var sourcePluginName = Path.GetFileName(header.SourcePluginFilename);
        foreach (var identity in document.Identities)
        {
            RequireText(identity.SourceIdentity, "source identity");
            RequireText(identity.SourcePluginName, "source plugin name");
            RequireText(identity.RecordType, "record type");
            if (!string.Equals(
                    Path.GetFileName(identity.SourcePluginName),
                    sourcePluginName,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new NwrefValidationException(
                    $"Identity '{identity.SourceIdentity}' belongs to "
                    + $"'{identity.SourcePluginName}', not the header source "
                    + $"plugin '{header.SourcePluginFilename}'.");
            }

            if (!seen.Add(identity.SourceIdentity))
            {
                throw new NwrefValidationException(
                    $"Duplicate source identity '{identity.SourceIdentity}'.");
            }

            if (string.CompareOrdinal(
                    previousIdentity,
                    identity.SourceIdentity) > 0)
            {
                throw new NwrefValidationException(
                    "Identity records are not in deterministic ordinal order.");
            }

            previousIdentity = identity.SourceIdentity;
        }

        var actualCounts = document.Identities
            .GroupBy(identity => identity.RecordType, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Count(),
                StringComparer.Ordinal);
        if (actualCounts.Count != header.RecordCountsByType.Count
            || actualCounts.Any(pair =>
                !header.RecordCountsByType.TryGetValue(
                    pair.Key,
                    out var expected)
                || expected != pair.Value))
        {
            throw new NwrefValidationException(
                "The header record-type counts do not match the payload.");
        }


        ValidateActorIndex(document);
    }

    public static void ValidateForWrite(NwrefDocument document)
    {
        Validate(document);
        if (document.Header.FormatVersion != NwrefFormatVersion.Current)
        {
            throw new NwrefUnsupportedVersionException(
                $"NWREF writers only emit version "
                + $"{NwrefFormatVersion.Current}. Rebuild legacy caches "
                + "instead of rewriting them as legacy output.");
        }
    }

    private static void ValidateActorIndex(NwrefDocument document)
    {
        var header = document.Header;
        if (header.FormatVersion == NwrefFormatVersion.IdentityOnly)
        {
            if (document.ActorRecords.Count != 0
                || header.TotalActorRecordCount != 0
                || header.ActorCountsByKind.Count != 0)
            {
                throw new NwrefValidationException(
                    "NWREF version 1 cannot contain actor-index metadata.");
            }

            return;
        }

        if (header.TotalActorRecordCount != document.ActorRecords.Count)
        {
            throw new NwrefValidationException(
                "The header actor count does not match the payload.");
        }

        var identities = document.Identities.ToDictionary(
            identity => identity.SourceIdentity,
            StringComparer.Ordinal);
        var previousIdentity = string.Empty;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var actor in document.ActorRecords)
        {
            RequireText(actor.SourceIdentity, "actor source identity");
            RequireText(actor.SourcePluginName, "actor source plugin");
            if (!string.Equals(
                    Path.GetFileName(actor.SourcePluginName),
                    Path.GetFileName(header.SourcePluginFilename),
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new NwrefValidationException(
                    $"Actor metadata '{actor.SourceIdentity}' belongs to "
                    + $"'{actor.SourcePluginName}', not the header source "
                    + $"plugin '{header.SourcePluginFilename}'.");
            }
            if (!identities.TryGetValue(
                    actor.SourceIdentity,
                    out var identity))
            {
                throw new NwrefValidationException(
                    $"Actor metadata '{actor.SourceIdentity}' has no "
                    + "matching identity record.");
            }
            if (!string.Equals(
                    identity.SourcePluginName,
                    actor.SourcePluginName,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new NwrefValidationException(
                    $"Actor metadata '{actor.SourceIdentity}' disagrees with "
                    + "its identity record source plugin.");
            }
            if (!seen.Add(actor.SourceIdentity))
            {
                throw new NwrefValidationException(
                    $"Duplicate actor metadata '{actor.SourceIdentity}'.");
            }
            if (string.CompareOrdinal(
                    previousIdentity,
                    actor.SourceIdentity) > 0)
            {
                throw new NwrefValidationException(
                    "Actor records are not in deterministic ordinal order.");
            }
            if (actor.Kind != NwrefActorRecordKind.ActorBase
                && actor.UniquenessState
                    != NwrefActorUniquenessState.Unknown)
            {
                throw new NwrefValidationException(
                    "Only actor-base records may declare uniqueness.");
            }
            if (actor.Kind == NwrefActorRecordKind.ActorBase
                && actor.ActorBaseIdentity is not null)
            {
                throw new NwrefValidationException(
                    "Actor-base records cannot link to another actor base.");
            }

            previousIdentity = actor.SourceIdentity;
        }

        var actualCounts = document.ActorRecords
            .GroupBy(actor => actor.Kind.ToString(), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Count(),
                StringComparer.Ordinal);
        if (actualCounts.Count != header.ActorCountsByKind.Count
            || actualCounts.Any(pair =>
                !header.ActorCountsByKind.TryGetValue(
                    pair.Key,
                    out var expected)
                || expected != pair.Value))
        {
            throw new NwrefValidationException(
                "The header actor-kind counts do not match the payload.");
        }
    }

    private static void RequireText(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new NwrefValidationException(
                $"The {field} is required.");
        }
    }
}
