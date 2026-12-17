namespace NarrativeWorkbench.ReferenceFormat;

public enum IdentityResolutionState
{
    Resolved,
    Absent,
    MissingReferenceContext,
    UnresolvedIdentity,
    InvalidIdentity,
    UnsupportedIdentityKind,
    ExternalContextUnavailable,
    LegacyUnknown,
}

public sealed record IdentityResolutionResult(
    string? RawIdentity,
    string? SourcePluginName,
    IdentityResolutionState State,
    ResolvedReferenceIdentity? Identity = null,
    string? CachePath = null,
    ReferenceLibraryCacheStatus? CacheStatus = null,
    string? Diagnostic = null)
{
    public bool IsResolved => State == IdentityResolutionState.Resolved;
}

public interface IDetailedIdentityResolver : IIdentityResolver
{
    IdentityResolutionResult Resolve(string? sourceIdentity);
}

public static class SerializedSourceIdentity
{
    public static bool IsAbsent(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || value.Trim().Equals("Null", StringComparison.OrdinalIgnoreCase);

    public static bool TryGetSourcePlugin(
        string? value,
        out string sourcePluginName)
    {
        sourcePluginName = string.Empty;
        if (IsAbsent(value))
        {
            return false;
        }

        var trimmed = value!.Trim();
        var separator = trimmed.LastIndexOf(':');
        if (separator <= 0 || separator == trimmed.Length - 1)
        {
            return false;
        }

        var localId = trimmed.AsSpan(0, separator);
        var plugin = trimmed[(separator + 1)..].Trim();
        if (localId.IsEmpty
            || !localId.ToString().All(Uri.IsHexDigit)
            || !plugin.EndsWith(".esm", StringComparison.OrdinalIgnoreCase)
                && !plugin.EndsWith(".esp", StringComparison.OrdinalIgnoreCase)
                && !plugin.EndsWith(".esl", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        sourcePluginName = Path.GetFileName(plugin);
        return sourcePluginName.Equals(plugin, StringComparison.Ordinal);
    }
}
