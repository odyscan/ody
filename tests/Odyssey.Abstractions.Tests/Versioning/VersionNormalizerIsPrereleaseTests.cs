using Odyssey.Abstractions.Versioning;

namespace Odyssey.Abstractions.Tests.Versioning;

/// <summary>The one prerelease check every engine uses, npm's edge cases included.</summary>
public sealed class VersionNormalizerIsPrereleaseTests
{
    [Test]
    [Arguments("1.0.0-beta.1", true)]
    [Arguments("v2.0.0-alpha", true)]
    [Arguments("1.0.0-0", true)]
    [Arguments("1.0.0-x.7.z.92", true)]
    [Arguments("4.0.0-next.0", true)]
    [Arguments("1.0.0-alpha+build.5", true)]
    [Arguments("v1.0.0-rc.1+build.5", true)]
    [Arguments("1.0.0", false)]
    [Arguments("v2.0.0", false)]
    [Arguments("1.0.0+build.5", false)]
    [Arguments("1.0.0+build-5", false)]
    [Arguments("1.0.0.1", false)]
    public async Task IsPrerelease_ReadsThePrereleaseLabelOffTheVersion(string version, bool expected)
    {
        await Assert.That(VersionNormalizer.IsPrerelease(version)).IsEqualTo(expected);
    }

    [Test]
    public async Task IsPrerelease_WithTwoPartVersion_ReadsTheLabel()
    {
        await Assert.That(VersionNormalizer.IsPrerelease("1.0-alpha")).IsTrue();
    }

    [Test]
    [Arguments("v2/2.0.0-beta.1", true)]
    [Arguments("v2/2.0.0", false)]
    [Arguments("v2/2.0.0-beta.1/0f3a9c2e5b7d4e1f8a6c3b9d2e5f7a1c", true)]
    public async Task IsPrerelease_WithPathPrefixedVersion_ReadsTheInnerVersion(string version, bool expected)
    {
        await Assert.That(VersionNormalizer.IsPrerelease(version)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("2024-01-15", false)]
    [Arguments("2024-09-30.acacia", false)]
    [Arguments("2024-01-15-preview", true)]
    [Arguments("v2/2024-01-15", false)]
    [Arguments("2020-09-14_1.822.2", false)]
    public async Task IsPrerelease_WithDashDateVersion_ReadsOnlyALabelAfterTheDate(string version, bool expected)
    {
        await Assert.That(VersionNormalizer.IsPrerelease(version)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("not-a-version")]
    [Arguments("latest")]
    [Arguments("")]
    [Arguments("  ")]
    [Arguments(null)]
    [Arguments("1.0.0-beta_1")]
    [Arguments("1.0.0-")]
    [Arguments("٢٠٢٤-٠١-١٥")]
    public async Task IsPrerelease_WithNoParseableVersion_ReturnsFalse(string? version)
    {
        await Assert.That(VersionNormalizer.IsPrerelease(version)).IsFalse()
            .Because("callers hide prereleases from projects that do not track them, so a guess would hide stable versions");
    }

    [Test]
    [Arguments("2.0.0", false, true)]
    [Arguments("2.0.0-beta.1", false, false)]
    [Arguments("2.0.0-beta.1", true, true)]
    [Arguments("2024-01-15", false, true)]
    public async Task IsReported_ShowsAPrereleaseOnlyWhenTracked(string version, bool tracksPrerelease, bool expected)
    {
        await Assert.That(VersionNormalizer.IsReported(version, tracksPrerelease)).IsEqualTo(expected);
    }
}
