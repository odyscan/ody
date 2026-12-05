using Odyssey.Abstractions.Versioning;
using TUnit.Assertions.Enums;

namespace Odyssey.Abstractions.Tests.Versioning;

/// <summary>
/// The normalizer strips common prefixes (v, release-), parses with NuGet.Versioning, and falls back to a
/// lexicographic key.
/// </summary>
public sealed partial class VersionNormalizerTests
{
    [Test]
    [Arguments("v1.0.0", "0000000001.0000000000.0000000000.0000000000.1")]
    [Arguments("release-2.1.0", "0000000002.0000000001.0000000000.0000000000.1")]
    [Arguments("rel-3.5.0", "0000000003.0000000005.0000000000.0000000000.1")]
    [Arguments("version-1.2.3", "0000000001.0000000002.0000000003.0000000000.1")]
    [Arguments("r4.0.0", "0000000004.0000000000.0000000000.0000000000.1")]
    public async Task TryNormalize_WithPrefix_StripsPrefix(string version, string expected)
    {
        var result = VersionNormalizer.TryNormalize(version);

        await Assert.That(result).IsEqualTo(expected);
    }

    [Test]
    public async Task TryNormalize_WithSemVersion_NormalizesCorrectly()
    {
        var version = "1.0.0";

        var result = VersionNormalizer.TryNormalize(version);

        await Assert.That(result).IsEqualTo("0000000001.0000000000.0000000000.0000000000.1")
            .Because("the key is four zero-padded 10-digit fields, then .1 for a stable release");
    }

    [Test]
    public async Task TryNormalize_WithSemVersionWithPrerelease_NormalizesCorrectly()
    {
        var version = "1.0.0-alpha";

        var result = VersionNormalizer.TryNormalize(version);

        await Assert.That(result).IsNotNull();
        await Assert.That(result).Contains("0alpha")
            .Because("a prerelease label follows a 0, so it sorts below a stable release's 1");
    }

    [Test]
    public async Task TryNormalize_WithSemVersionWithBeta_NormalizesCorrectly()
    {
        var version = "2.1.3-beta";

        var result = VersionNormalizer.TryNormalize(version);

        await Assert.That(result).IsNotNull();
        await Assert.That(result).StartsWith("0000000002.0000000001.0000000003.0000000000.0beta");
    }

    [Test]
    public async Task TryNormalize_WithSemVersionWithNumericPrerelease_NormalizesCorrectly()
    {
        var version = "1.0.0-alpha.1";

        var result = VersionNormalizer.TryNormalize(version);

        await Assert.That(result).IsNotNull();
        await Assert.That(result).Contains("0001");
    }

    [Test]
    public async Task TryNormalize_WithBuildMetadata_IgnoresMetadata()
    {
        var version = "1.0.0+20210101";

        var result = VersionNormalizer.TryNormalize(version);

        await Assert.That(result).IsEqualTo("0000000001.0000000000.0000000000.0000000000.1");
    }

    [Test]
    public async Task TryNormalize_WithDotDateFormat_ParsesAsSemVer()
    {
        var version = "2024.01.15";

        var result = VersionNormalizer.TryNormalize(version);

        await Assert.That(result).IsEqualTo("0000002024.0000000001.0000000015.0000000000.1")
            .Because("a dotted date is valid semver, so NuGet parses it");
    }

    [Test]
    [Arguments("2024-01-15", "0000002024.0000000001.0000000015.0000000000.1")]
    [Arguments("1000-01-01", "0000001000.0000000001.0000000001.0000000000.1")]
    [Arguments("9999-12-31", "0000009999.0000000012.0000000031.0000000000.1")]
    [Arguments("2024-02-29", "0000002024.0000000002.0000000029.0000000000.1")]
    [Arguments("2000-02-29", "0000002000.0000000002.0000000029.0000000000.1")]
    [Arguments("2024-09-30.acacia", "0000002024.0000000009.0000000030.0000000000.1")]
    [Arguments("2024-01-15-preview", "0000002024.0000000001.0000000015.0000000000.0preview")]
    [Arguments("2024-01-15+abc1234", "0000002024.0000000001.0000000015.0000000000.1")]
    [Arguments("2024-09-30.acacia+abc1234", "0000002024.0000000009.0000000030.0000000000.1")]
    [Arguments("2024-01-15-preview+abc1234", "0000002024.0000000001.0000000015.0000000000.0preview")]
    public async Task TryNormalize_WithDashDate_KeysItAsTheDottedDate(string version, string expected)
    {
        await Assert.That(VersionNormalizer.TryNormalize(version)).IsEqualTo(expected)
            .Because("NuGet alone reads \"2024-01-15\" as 2024.0.0 with the prerelease label \"01-15\"");
    }

    [Test]
    public async Task Sort_WithDashDates_OrdersByDateWithAPreviewBeforeItsDate()
    {
        string[] versions = ["2024-09-30.acacia", "2024-06-20", "2024-01-15", "2024-01-15-preview", "2023.12.01"];

        await Assert.That(VersionNormalizer.Sort(versions)).IsEquivalentTo(
            new[] { "2023.12.01", "2024-01-15-preview", "2024-01-15", "2024-06-20", "2024-09-30.acacia" },
            CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("2024-09-30.acacia", "2024-09-30")]
    [Arguments("2024-09-30.acacia", "2024-09-30.basil")]
    [Arguments("2024-01-15+abc1234", "2024-01-15")]
    [Arguments("2020-09-14_1.0.0+abc1234", "2020-09-14_1.0.0")]
    [Arguments("2020-09-14_0.0.0", "2020-09-14")]
    public async Task Compare_DashDatesOnTheSameDay_AreEqual(string version1, string version2)
    {
        await Assert.That(VersionNormalizer.Compare(version1, version2)).IsEqualTo(0)
            .Because("a release name or spec revision is build metadata, and a bare date counts as build 0.0.0");
    }

    [Test]
    [Arguments("2020-09-14", "2020-09-14_0.0.1")]
    [Arguments("2020-09-14_0.0.1", "2020-09-14_1.822.2")]
    [Arguments("2020-09-14_1.822.2", "2020-09-14_1.822.9")]
    [Arguments("2020-09-14_1.822.9", "2020-09-14_1.822.10")]
    [Arguments("2020-09-14_1.999.0", "2020-09-14_1.1000.0")]
    [Arguments("2020-09-14_1.822.10", "2020-09-15")]
    [Arguments("2020-09-14-preview", "2020-09-14_0.0.1")]
    [Arguments("1.0.0", "2020-09-14_1.822.2")]
    [Arguments("v2/2020-09-14_1.822.9", "v2/2020-09-14_1.822.10")]
    public async Task Compare_DashDatesWithABuild_RankByDateThenEachBuildPartAsANumber(string older, string newer)
    {
        await Assert.That(VersionNormalizer.Compare(older, newer)).IsNegative()
            .Because("a bare date counts as build 0.0.0, below any build after its \"_\"");
        await Assert.That(VersionNormalizer.Compare(newer, older)).IsPositive();
    }

    [Test]
    public async Task SortAndNewest_WithDashDateBuilds_OrderEachBuildPartAsANumber()
    {
        string[] versions = ["2020-09-14_1.822.9", "2020-09-14_1.822.10", "2020-09-14"];

        await Assert.That(VersionNormalizer.Sort(versions)).IsEquivalentTo(
            new[] { "2020-09-14", "2020-09-14_1.822.9", "2020-09-14_1.822.10" },
            CollectionOrdering.Matching);
        await Assert.That(VersionNormalizer.Newest(versions)).IsEqualTo("2020-09-14_1.822.10");
    }

    [Test]
    public async Task IsParsed_WithADashDateAndABuild_IsTrue()
    {
        await Assert.That(VersionNormalizer.IsParsed("2020-09-14_1.822.2")).IsTrue();
    }

    [Test]
    [Arguments("2020-13-40_1.0.0")]
    [Arguments("2023-02-29_1.0.0")]
    [Arguments("2020-09-14_abc")]
    public async Task IsParsed_WithABadDateOrANonNumericBuild_IsFalse(string version)
    {
        await Assert.That(VersionNormalizer.IsParsed(version)).IsFalse();
    }

    [Test]
    public async Task TryNormalize_WithCompactDateFormat_ParsesAsSemVer()
    {
        var version = "20240115";

        var result = VersionNormalizer.TryNormalize(version);

        await Assert.That(result).IsEqualTo("0020240115.0000000000.0000000000.0000000000.1");
    }

    [Test]
    public async Task TryNormalize_WithInvalidMonth_ParsesAsSemVer()
    {
        var invalidMonthAndDay = "2024.13.45";

        var result = VersionNormalizer.TryNormalize(invalidMonthAndDay);

        await Assert.That(result).IsEqualTo("0000002024.0000000013.0000000045.0000000000.1")
            .Because("13 and 45 are valid minor and patch numbers");
    }

    [Test]
    [Arguments("2024-13-45", "0000002024.0000000000.0000000000.0000000000.013-45", "no real day keeps NuGet's prerelease reading")]
    [Arguments("0999-12-31", "0000000999.0000000000.0000000000.0000000000.012-31", "a year below 1000 keeps NuGet's prerelease reading")]
    [Arguments("2023-02-29", "0000002023.0000000000.0000000000.0000000000.002-29", "no real day keeps NuGet's prerelease reading")]
    [Arguments("2023-04-31", "0000002023.0000000000.0000000000.0000000000.004-31", "no real day keeps NuGet's prerelease reading")]
    [Arguments("1900-02-29", "0000001900.0000000000.0000000000.0000000000.002-29", "1900 is no leap year, so no real day")]
    [Arguments("1000.01.01", "0000001000.0000000001.0000000001.0000000000.1", "a dotted date is a plain stable version")]
    [Arguments("9999.12.31", "0000009999.0000000012.0000000031.0000000000.1", "a dotted date is a plain stable version")]
    public async Task TryNormalize_WithDateShapedInput_ParsesViaNuGet(
        string version, string expected, string because)
    {
        await Assert.That(VersionNormalizer.TryNormalize(version)).IsEqualTo(expected).Because(because);
    }

    [Test]
    [Arguments("2024.+1.15", "2024.+1.15")]
    [Arguments("1000.+1.+1", "1000.+1.+1")]
    [Arguments("2024.-1.15", "2024..1.15")]
    [Arguments("1000.+0.+1", "1000.+0.+1")]
    public async Task TryNormalize_WithSignedDateParts_FallsBackToLexicographic(
        string version, string expected)
    {
        await Assert.That(VersionNormalizer.TryNormalize(version)).IsEqualTo(expected)
            .Because("NuGet rejects a signed part, so the text key is used, which turns dashes into dots");
    }

    [Test]
    public async Task IsNewerThan_WithHigherMajorVersion_ReturnsTrue()
    {
        var version1 = "2.0.0";
        var version2 = "1.0.0";

        var result = VersionNormalizer.IsNewerThan(version1, version2);

        await Assert.That(result).IsTrue();
    }

    [Test]
    public async Task IsNewerThan_WithLowerMajorVersion_ReturnsFalse()
    {
        var version1 = "1.0.0";
        var version2 = "2.0.0";

        var result = VersionNormalizer.IsNewerThan(version1, version2);

        await Assert.That(result).IsFalse();
    }

    [Test]
    public async Task IsNewerThan_WithSameVersion_ReturnsFalse()
    {
        var version1 = "1.0.0";
        var version2 = "1.0.0";

        var result = VersionNormalizer.IsNewerThan(version1, version2);

        await Assert.That(result).IsFalse();
    }

    [Test]
    public async Task IsNewerThan_WithStableVsPrerelease_StableIsNewer()
    {
        var stable = "1.0.0";
        var prerelease = "1.0.0-alpha";

        var result = VersionNormalizer.IsNewerThan(stable, prerelease);

        await Assert.That(result).IsTrue();
    }

    [Test]
    public async Task IsNewerThan_WithDateVersions_ReturnsCorrectResult()
    {
        var version1 = "2024.02.01";
        var version2 = "2024.01.15";

        var result = VersionNormalizer.IsNewerThan(version1, version2);

        await Assert.That(result).IsTrue();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task IsNewerThan_WithBlankBaseline_ReturnsFalse(string? baseline)
    {
        await Assert.That(VersionNormalizer.IsNewerThan("1.0.0", baseline)).IsFalse();
    }

    [Test]
    public async Task Sort_WithSemVersions_SortsCorrectly()
    {
        var versions = new[] { "2.0.0", "1.0.0", "3.0.0" };

        var result = VersionNormalizer.Sort(versions);

        await Assert.That(result.Count).IsEqualTo(3);
        await Assert.That(result[0]).IsEqualTo("1.0.0");
        await Assert.That(result[1]).IsEqualTo("2.0.0");
        await Assert.That(result[2]).IsEqualTo("3.0.0");
    }

    [Test]
    public async Task Sort_WithPrefixedVersions_SortsCorrectly()
    {
        var versions = new[] { "v2.0.0", "v1.0.0", "v3.0.0" };

        var result = VersionNormalizer.Sort(versions);

        await Assert.That(result.Count).IsEqualTo(3);
        await Assert.That(result[0]).IsEqualTo("v1.0.0");
        await Assert.That(result[1]).IsEqualTo("v2.0.0");
        await Assert.That(result[2]).IsEqualTo("v3.0.0");
    }

    [Test]
    public async Task Sort_WithPrereleaseVersions_PutsPrereleaseBeforeStable()
    {
        var versions = new[] { "1.0.0", "1.0.0-alpha", "1.0.0-beta", "2.0.0" };

        var result = VersionNormalizer.Sort(versions);

        await Assert.That(result.Count).IsEqualTo(4);
        await Assert.That(result[0]).IsEqualTo("1.0.0-alpha");
        await Assert.That(result[1]).IsEqualTo("1.0.0-beta");
        await Assert.That(result[2]).IsEqualTo("1.0.0");
        await Assert.That(result[3]).IsEqualTo("2.0.0");
    }

    [Test]
    public async Task Sort_WithNull_ThrowsRatherThanReturningEmpty()
    {
        await Assert.That(() => VersionNormalizer.Sort(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Sort_WithEmptyCollection_ReturnsEmptyArray()
    {
        var versions = Array.Empty<string>();

        var result = VersionNormalizer.Sort(versions);

        await Assert.That(result).IsEmpty();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task TryNormalize_WithBlank_ReturnsNull(string? version)
    {
        await Assert.That(VersionNormalizer.TryNormalize(version)).IsNull();
    }

    [Test]
    public async Task TryNormalize_WithWhitespacePadding_StripsWhitespace()
    {
        var version = "  1.0.0  ";

        var result = VersionNormalizer.TryNormalize(version);

        await Assert.That(result).IsEqualTo("0000000001.0000000000.0000000000.0000000000.1");
    }

    [Test]
    public async Task IsNewerThan_UnparseableVersionIsNotNewerThanARealVersion()
    {
        var result = VersionNormalizer.IsNewerThan("not-a-version", "2.0.0");

        await Assert.That(result).IsFalse().Because("a wrong yes would report the same version as new on every scan");
    }

    [Test]
    public async Task IsNewerThan_RealVersionIsNewerThanAnUnparseableOne()
    {
        var result = VersionNormalizer.IsNewerThan("2.0.0", "not-a-version");

        await Assert.That(result).IsTrue();
    }

    [Test]
    public async Task Sort_RanksUnparseableVersionsBelowEveryRealVersion()
    {
        var result = VersionNormalizer.Sort(["2.0.0", "not-a-version", "1.0.0"]);

        await Assert.That(result[0]).IsEqualTo("not-a-version");
        await Assert.That(result[1]).IsEqualTo("1.0.0");
        await Assert.That(result[2]).IsEqualTo("2.0.0");
    }

    [Test]
    public async Task Sort_IsATotalOrderIndependentOfInputOrder()
    {
        var ascending = VersionNormalizer.Sort(["1.0.0", "1.0.0+build"]);
        var descending = VersionNormalizer.Sort(["1.0.0+build", "1.0.0"]);

        await Assert.That(ascending).IsEquivalentTo(descending);
    }

    [Test]
    public async Task SortBy_OrdersProjectedVersionsLikeSort()
    {
        var items = new[] { ("c", "2.0.0"), ("a", "not-a-version"), ("b", "1.0.0") };

        var result = VersionNormalizer.SortBy(items, item => item.Item2);

        await Assert.That(result.Select(i => i.Item1)).IsEquivalentTo(new[] { "a", "b", "c" });
    }

    [Test]
    public async Task Compare_MajorVersionAboveThreeDigitsOrdersNumerically()
    {
        var result = VersionNormalizer.IsNewerThan("1000.0.0", "999.0.0");

        await Assert.That(result).IsTrue().Because("keys compare as text, so a part that overflowed its padded field would sort wrong");
    }

    [Test]
    public async Task Compare_NumericPrereleaseLabelAboveFourDigitsOrdersNumerically()
    {
        var result = VersionNormalizer.Compare("1.0.0-beta.10000", "1.0.0-beta.9999");

        await Assert.That(result).IsPositive();
    }

    [Test]
    public async Task Compare_DateVersionAndSemVersionRemainComparable()
    {
        var result = VersionNormalizer.IsNewerThan("2024-01-15", "1.0.0");

        await Assert.That(result).IsTrue().Because("\"2024-01-15\" keys as 2024.1.15, a padded NuGet-shaped key like the semver's");
    }

    [Test]
    [Arguments("1.0.0", true)]
    [Arguments("v2.0.0-beta", true)]
    [Arguments("2024-01-15", true)]
    [Arguments("legacy-tag", false)]
    [Arguments("latest", false)]
    [Arguments("", false)]
    [Arguments(null, false)]
    public async Task IsParsed_IsTrueOnlyForAVersionAParserUnderstood(string? version, bool expected)
    {
        await Assert.That(VersionNormalizer.IsParsed(version)).IsEqualTo(expected);
    }

    [Test]
    public async Task Compare_ABlankWithAVersion_RanksTheBlankLower()
    {
        await Assert.That(VersionNormalizer.Compare("", "1.0.0")).IsLessThan(0);
        await Assert.That(VersionNormalizer.Compare("1.0.0", "")).IsGreaterThan(0);
    }

    [Test]
    public async Task Compare_TwoBlanks_AreEqual()
    {
        await Assert.That(VersionNormalizer.Compare(null, " ")).IsEqualTo(0);
    }

    [Test]
    public async Task Sort_PutsABlankBeforeAVersion()
    {
        await Assert.That(VersionNormalizer.Sort(["1.0.0", ""]))
            .IsEquivalentTo(["", "1.0.0"], CollectionOrdering.Matching);
    }
}
