using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimCanonicalIdentityResolver : IDetailedIdentityResolver
{
    private const string SkyrimMaster = "Skyrim.esm";
    private const uint PlayerReferenceId = 0x14;
    private const uint PlayerBaseId = 0x7;
    private static readonly ResolvedReferenceIdentity PlayerReference =
        new(new NwrefIdentityRecord(
            "000014:Skyrim.esm",
            SkyrimMaster,
            "ACHR",
            "PlayerRef",
            "Player",
            NwrefLocalizationState.Resolved,
            false));
    private static readonly ResolvedReferenceIdentity PlayerBase =
        new(new NwrefIdentityRecord(
            "000007:Skyrim.esm",
            SkyrimMaster,
            "NPC_",
            "Player",
            "Player",
            NwrefLocalizationState.Resolved,
            false));

    private readonly IIdentityResolver _inner;

    public SkyrimCanonicalIdentityResolver(IIdentityResolver inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public static IIdentityResolver Wrap(IIdentityResolver? inner)
    {
        return inner is SkyrimCanonicalIdentityResolver
            ? inner
            : new SkyrimCanonicalIdentityResolver(
                inner ?? NwrefIdentityResolver.Empty);
    }

    public bool HasPlugin(string sourcePluginName) =>
        _inner.HasPlugin(sourcePluginName);

    public bool TryResolve(
        string sourceIdentity,
        [NotNullWhen(true)] out ResolvedReferenceIdentity? identity)
    {
        if (IsPlayerReference(sourceIdentity))
        {
            identity = PlayerReference;
            return true;
        }
        if (IsCanonicalSkyrimIdentity(sourceIdentity, PlayerBaseId))
        {
            identity = PlayerBase;
            return true;
        }

        return _inner.TryResolve(sourceIdentity, out identity);
    }

    public string ResolveDisplayLabel(string sourceIdentity)
    {
        return TryResolve(sourceIdentity, out var identity)
            ? identity.HumanReadableLabel
            : $"[Unresolved {sourceIdentity}]";
    }

    public IdentityResolutionResult Resolve(string? sourceIdentity)
    {
        if (SerializedSourceIdentity.IsAbsent(sourceIdentity))
        {
            return new IdentityResolutionResult(
                sourceIdentity,
                null,
                IdentityResolutionState.Absent,
                Diagnostic: "No explicit Skyrim identity is present.");
        }
        if (IsPlayerReference(sourceIdentity!)
            || IsCanonicalSkyrimIdentity(sourceIdentity!, PlayerBaseId))
        {
            TryResolve(sourceIdentity!, out var resolved);
            return new IdentityResolutionResult(
                sourceIdentity,
                resolved!.Identity.SourcePluginName,
                IdentityResolutionState.Resolved,
                resolved,
                Diagnostic:
                    "Resolved by the Skyrim canonical identity registry.");
        }
        if (_inner is IDetailedIdentityResolver detailed)
        {
            return detailed.Resolve(sourceIdentity);
        }
        if (_inner.TryResolve(sourceIdentity!, out var innerResolved))
        {
            return new IdentityResolutionResult(
                sourceIdentity,
                innerResolved.Identity.SourcePluginName,
                IdentityResolutionState.Resolved,
                innerResolved,
                Diagnostic: "Resolved by the attached identity resolver.");
        }

        return SerializedSourceIdentity.TryGetSourcePlugin(
                sourceIdentity,
                out var plugin)
            ? new IdentityResolutionResult(
                sourceIdentity,
                plugin,
                IdentityResolutionState.ExternalContextUnavailable,
                Diagnostic: "The attached resolver does not expose reference-context details.")
            : new IdentityResolutionResult(
                sourceIdentity,
                null,
                IdentityResolutionState.InvalidIdentity,
                Diagnostic: $"'{sourceIdentity}' is not a valid serialized source identity.");
    }

    private static bool IsPlayerReference(string sourceIdentity)
    {
        if (string.IsNullOrWhiteSpace(sourceIdentity))
        {
            return false;
        }

        return IsCanonicalSkyrimIdentity(sourceIdentity, PlayerReferenceId);
    }

    private static bool IsCanonicalSkyrimIdentity(
        string sourceIdentity,
        uint expectedFormId)
    {
        var separator = sourceIdentity.LastIndexOf(':');
        if (separator <= 0 || separator == sourceIdentity.Length - 1)
        {
            return false;
        }

        var pluginName = sourceIdentity[(separator + 1)..].Trim();
        return pluginName.Equals(
                SkyrimMaster,
                StringComparison.OrdinalIgnoreCase)
            && uint.TryParse(
                sourceIdentity.AsSpan(0, separator).Trim(),
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out var formId)
            && formId == expectedFormId;
    }
}
