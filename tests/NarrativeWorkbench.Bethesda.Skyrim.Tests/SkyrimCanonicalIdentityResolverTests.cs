using System.Diagnostics.CodeAnalysis;
using NarrativeWorkbench.Bethesda.Skyrim;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimCanonicalIdentityResolverTests
{
    [Theory]
    [InlineData("000014:Skyrim.esm")]
    [InlineData("00000014:Skyrim.esm")]
    [InlineData("14:SKYRIM.ESM")]
    public void ResolvesCanonicalPlayerReference(string sourceIdentity)
    {
        var resolver = SkyrimCanonicalIdentityResolver.Wrap(null);

        var resolved = resolver.TryResolve(sourceIdentity, out var identity);

        Assert.True(resolved);
        Assert.NotNull(identity);
        Assert.Equal("Player", identity.HumanReadableLabel);
        Assert.Equal(
            "ACHR / PlayerRef / 000014:Skyrim.esm",
            identity.TechnicalLabel);
        Assert.Equal("000014:Skyrim.esm", identity.RawIdentity);
    }

    [Theory]
    [InlineData("000014:Update.esm")]
    [InlineData("not-a-form-key")]
    public void DoesNotMisidentifyOtherRecordsAsPlayerRef(
        string sourceIdentity)
    {
        var resolver = SkyrimCanonicalIdentityResolver.Wrap(null);

        Assert.False(resolver.TryResolve(sourceIdentity, out _));
        Assert.Equal(
            $"[Unresolved {sourceIdentity}]",
            resolver.ResolveDisplayLabel(sourceIdentity));
    }

    [Fact]
    public void ResolvesCanonicalPlayerBaseWithoutCallingItPlayerRef()
    {
        var resolver = SkyrimCanonicalIdentityResolver.Wrap(null);

        Assert.True(resolver.TryResolve(
            "000007:Skyrim.esm",
            out var identity));
        Assert.Equal("Player", identity?.HumanReadableLabel);
        Assert.Equal(
            "NPC_ / Player / 000007:Skyrim.esm",
            identity?.TechnicalLabel);
        Assert.DoesNotContain(
            "PlayerRef",
            identity?.TechnicalLabel ?? string.Empty);
    }

    [Fact]
    public void DelegatesNonCanonicalIdentitiesAndPluginAvailability()
    {
        var delegatedRecord = new NwrefIdentityRecord(
            "000123:Skyrim.esm",
            "Skyrim.esm",
            "NPC_",
            "ExampleNpc",
            "Example NPC",
            NwrefLocalizationState.Resolved,
            false);
        var inner = new StubResolver(
            new ResolvedReferenceIdentity(delegatedRecord));
        var resolver = SkyrimCanonicalIdentityResolver.Wrap(inner);

        var resolved = resolver.TryResolve(
            delegatedRecord.SourceIdentity,
            out var identity);

        Assert.True(resolved);
        Assert.Equal("Example NPC", identity?.HumanReadableLabel);
        Assert.True(resolver.HasPlugin("Skyrim.esm"));
    }

    [Fact]
    public void WrapIsIdempotent()
    {
        var first = SkyrimCanonicalIdentityResolver.Wrap(null);

        var second = SkyrimCanonicalIdentityResolver.Wrap(first);

        Assert.Same(first, second);
    }

    private sealed class StubResolver : IIdentityResolver
    {
        private readonly ResolvedReferenceIdentity _identity;

        public StubResolver(ResolvedReferenceIdentity identity)
        {
            _identity = identity;
        }

        public bool HasPlugin(string sourcePluginName) =>
            sourcePluginName.Equals(
                "Skyrim.esm",
                StringComparison.OrdinalIgnoreCase);

        public bool TryResolve(
            string sourceIdentity,
            [NotNullWhen(true)] out ResolvedReferenceIdentity? identity)
        {
            if (sourceIdentity.Equals(
                _identity.RawIdentity,
                StringComparison.OrdinalIgnoreCase))
            {
                identity = _identity;
                return true;
            }

            identity = null;
            return false;
        }

        public string ResolveDisplayLabel(string sourceIdentity) =>
            TryResolve(sourceIdentity, out var identity)
                ? identity.HumanReadableLabel
                : $"[Unresolved {sourceIdentity}]";
    }
}
