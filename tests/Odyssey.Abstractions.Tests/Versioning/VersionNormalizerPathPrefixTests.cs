using Odyssey.Abstractions.Versioning;

namespace Odyssey.Abstractions.Tests.Versioning;

/// <summary>
/// A version told apart across sources arrives as "&lt;pathPrefix&gt;/&lt;version&gt;", maybe with a source-id
/// suffix. A REST prefix (v2, v2.1) parses as a version itself; the version is the segment after it.
/// </summary>
public sealed class VersionNormalizerPathPrefixTests
{
    [Test]
    public async Task TryNormalize_WithAPathPrefixedVersion_RanksTheVersionSegment()
    {
        await Assert.That(VersionNormalizer.TryNormalize("src/lib/1.2.0")).IsEqualTo(VersionNormalizer.TryNormalize("1.2.0"));
        await Assert.That(VersionNormalizer.IsParsed("src/lib/1.2.0")).IsTrue();
    }

    [Test]
    [Arguments("v2/2.1.0", "2.1.0")]
    [Arguments("v2.1/2.1.0-beta.1", "2.1.0-beta.1")]
    [Arguments("v2/2.1.0/0f3a9c2e5b7d4e1f8a6c3b9d2e5f7a1c", "2.1.0")]
    public async Task TryNormalize_WithAVersionShapedPathPrefix_RanksTheVersionAfterIt(string prefixed, string plain)
    {
        await Assert.That(VersionNormalizer.TryNormalize(prefixed)).IsEqualTo(VersionNormalizer.TryNormalize(plain));
    }

    [Test]
    public async Task IsNewerThan_APathPrefixedVersion_RanksByTheVersionAfterThePrefix()
    {
        await Assert.That(VersionNormalizer.IsNewerThan("v2/2.1.0", "2.0.0")).IsTrue();
    }

    [Test]
    public async Task TryNormalize_WithASlashInAnUnprefixedVersion_RanksTheFirstVersionSegment()
    {
        await Assert.That(VersionNormalizer.TryNormalize("2.1.0/2025.10.4")).IsEqualTo(VersionNormalizer.TryNormalize("2.1.0"))
            .Because("a spec's info.version is free text and may hold a slash of its own");
    }

    [Test]
    [Arguments("v2/latest")]
    [Arguments("v2/latest/0f3a9c2e5b7d4e1f8a6c3b9d2e5f7a1c")]
    public async Task IsParsed_WithAPathPrefixAndNoVersionAfterIt_IsFalse(string version)
    {
        await Assert.That(VersionNormalizer.IsParsed(version)).IsFalse();
    }

    [Test]
    public async Task TryNormalize_WithASlashButNoVersionSegment_KeepsItsLexicographicKey()
    {
        await Assert.That(VersionNormalizer.TryNormalize("lts/*")).IsEqualTo("lts/*");
        await Assert.That(VersionNormalizer.IsParsed("lts/*")).IsFalse();
    }
}
