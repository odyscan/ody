using Odyssey.Abstractions.Versioning;

namespace Odyssey.Abstractions.Tests.Versioning;

public sealed partial class VersionNormalizerTests
{
    [Test]
    public async Task Newest_ReturnsTheHighestVersion()
    {
        var result = VersionNormalizer.Newest(["1.0.0", "3.0.0", "2.0.0"]);

        await Assert.That(result).IsEqualTo("3.0.0");
    }

    [Test]
    public async Task Newest_ReturnsTheOriginalStringNotTheNormalizedKey()
    {
        var result = VersionNormalizer.Newest(["1.0.0", "v3.0.0"]);

        await Assert.That(result).IsEqualTo("v3.0.0");
    }

    [Test]
    public async Task Newest_WithNoCandidates_ReturnsNull()
    {
        var result = VersionNormalizer.Newest([]);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task Newest_WithOnlyBlankCandidates_ReturnsNull()
    {
        var result = VersionNormalizer.Newest(["", "   ", null]);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task Newest_WithEqualPrecedenceCandidates_DoesNotDependOnInputOrder()
    {
        var forwards = VersionNormalizer.Newest(["1.0.0", "1.0.0+build.2"]);
        var backwards = VersionNormalizer.Newest(["1.0.0+build.2", "1.0.0"]);

        await Assert.That(forwards).IsEqualTo(backwards)
            .Because("build metadata does not count for precedence, so an ordinal tie-break settles it");
    }

    [Test]
    public async Task Newest_WithEqualPrecedenceCandidates_DoesNotChurnTheFloor()
    {
        var newest = VersionNormalizer.Newest(["1.0.0", "1.0.0+build.2"]);

        await Assert.That(VersionNormalizer.Compare(newest, "1.0.0")).IsEqualTo(0)
            .Because("the floor only moves on strictly newer precedence, so either spelling leaves it alone");
    }

    [Test]
    public async Task Newest_UnparseableCandidateDoesNotDisplaceARealVersion()
    {
        var result = VersionNormalizer.Newest(["1.0.0", "not-a-version"]);

        await Assert.That(result).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task Newest_WithOnlyUnparseableCandidates_FallsBackToLexicographicOrder()
    {
        var result = VersionNormalizer.Newest(["abc", "abd"]);

        await Assert.That(result).IsEqualTo("abd");
    }

    [Test]
    public async Task Newest_PrereleaseDoesNotDisplaceTheStableVersionItDerivesFrom()
    {
        var result = VersionNormalizer.Newest(["1.0.0", "1.0.0-rc.1"]);

        await Assert.That(result).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task Newest_PromotesAPrereleaseThatIsGenuinelyAhead()
    {
        var result = VersionNormalizer.Newest(["3.0.0", "3.1.0-beta.1"]);

        await Assert.That(result).IsEqualTo("3.1.0-beta.1");
    }

    [Test]
    public async Task Oldest_ReturnsTheLowestVersion()
    {
        var result = VersionNormalizer.Oldest(["3.0.0", "1.0.0", "2.0.0"]);

        await Assert.That(result).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task Oldest_UnparseableCandidateDoesNotBecomeTheOldest()
    {
        var result = VersionNormalizer.Oldest(["1.0.0", "not-a-version"]);

        await Assert.That(result).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task Oldest_WithNoCandidates_ReturnsNull()
    {
        var result = VersionNormalizer.Oldest([]);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task Oldest_WithOnlyUnparseableCandidates_FallsBackToLexicographicOrder()
    {
        var result = VersionNormalizer.Oldest(["abd", "abc"]);

        await Assert.That(result).IsEqualTo("abc");
    }

    [Test]
    public async Task Oldest_PrereleaseIsOlderThanTheStableVersionItDerivesFrom()
    {
        var result = VersionNormalizer.Oldest(["1.0.0", "1.0.0-rc.1"]);

        await Assert.That(result).IsEqualTo("1.0.0-rc.1");
    }

    [Test]
    public async Task Oldest_WithEqualPrecedenceCandidates_DoesNotDependOnInputOrder()
    {
        var forwards = VersionNormalizer.Oldest(["1.0.0", "1.0.0+build.2"]);
        var backwards = VersionNormalizer.Oldest(["1.0.0+build.2", "1.0.0"]);

        await Assert.That(forwards).IsEqualTo(backwards);
    }

    [Test]
    public async Task Oldest_WithBlankCandidatesOnly_ReturnsNull()
    {
        var result = VersionNormalizer.Oldest(["", "   ", null]);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task Newest_PicksTheHigherOfTwoFourPartVersions()
    {
        var result = VersionNormalizer.Newest(["8.0.0.1", "8.0.0.5"]);

        await Assert.That(result).IsEqualTo("8.0.0.5");
    }
}
