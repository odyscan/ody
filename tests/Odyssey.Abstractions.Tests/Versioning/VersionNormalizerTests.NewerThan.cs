using Odyssey.Abstractions.Telemetry;
using Odyssey.Abstractions.Versioning;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Versioning;

public sealed partial class VersionNormalizerTests
{
    private static bool IncludesVersionAfter(string version, string baseline) =>
        VersionNormalizer.NewerThan([version], v => v, baseline).Count == 1;

    [Test]
    public async Task NewerThan_WithMultiDigitMinor_ComparesNumerically()
    {
        var result = IncludesVersionAfter("9.10.0", "9.9.0");

        await Assert.That(result).IsTrue()
            .Because("9.10.0 is newer by number, though \"9.10.0\" sorts before \"9.9.0\" as text");
    }

    [Test]
    public async Task NewerThan_WithMultiDigitPatch_ComparesNumerically()
    {
        var result = IncludesVersionAfter("1.0.10", "1.0.9");

        await Assert.That(result).IsTrue()
            .Because("1.0.10 is newer by number, though \"1.0.10\" sorts before \"1.0.9\" as text");
    }

    [Test]
    public async Task NewerThan_WithHigherMajor_ReturnsTrue()
    {
        var result = IncludesVersionAfter("2.0.0", "1.9.9");

        await Assert.That(result).IsTrue();
    }

    [Test]
    public async Task NewerThan_WithLowerVersion_ReturnsFalse()
    {
        var result = IncludesVersionAfter("1.0.0", "2.0.0");

        await Assert.That(result).IsFalse();
    }

    [Test]
    public async Task NewerThan_WithEqualVersions_ReturnsFalse()
    {
        var result = IncludesVersionAfter("1.2.3", "1.2.3");

        await Assert.That(result).IsFalse();
    }

    [Test]
    public async Task NewerThan_WithPrerelease_ReturnsFalseWhenBaselineIsRelease()
    {
        var result = IncludesVersionAfter("1.0.0-beta", "1.0.0");

        await Assert.That(result).IsFalse();
    }

    [Test]
    public async Task NewerThan_WithReleaseAfterPrerelease_ReturnsTrue()
    {
        var result = IncludesVersionAfter("1.0.0", "1.0.0-beta");

        await Assert.That(result).IsTrue();
    }

    [Test]
    public async Task NewerThan_WithVPrefix_StripsAndCompares()
    {
        var result = IncludesVersionAfter("v2.0.0", "v1.0.0");

        await Assert.That(result).IsTrue();
    }

    [Test]
    public async Task NewerThan_WithFourPartVersion_ComparesNumerically()
    {
        var result = IncludesVersionAfter("1.0.0.10", "1.0.0.9");

        await Assert.That(result).IsTrue();
    }

    [Test]
    public async Task NewerThan_WithUnparseableVersion_ReturnsFalse()
    {
        var result = IncludesVersionAfter("not-a-version", "2.0.0");

        await Assert.That(result).IsFalse()
            .Because("ranked above real versions, such a string would be reported as new on every scan");
    }

    [Test]
    public async Task NewerThan_WithNonVPrefix_StripsAndCompares()
    {
        var result = IncludesVersionAfter("release-2.0.0", "1.0.0");

        await Assert.That(result).IsTrue();
    }

    [Test]
    public async Task Between_KeepsVersionsAboveTheLowerBoundUpToTheUpperBound_InTheirOriginalOrder()
    {
        string[] versions = ["3.1.0", "1.0.0", "3.0.0", "not-a-version", "", "2.0.0"];

        var kept = VersionNormalizer.Between(versions, v => v, after: "1.0.0", upTo: "3.0.0");

        await Assert.That(kept).IsEquivalentTo(["3.0.0", "2.0.0"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task Between_WithNoUpperBound_KeepsEverythingAboveTheLowerBound(string? upTo)
    {
        string[] versions = ["1.0.0", "2.0.0", "9.0.0"];

        var kept = VersionNormalizer.Between(versions, v => v, after: "1.0.0", upTo);

        await Assert.That(kept).IsEquivalentTo(["2.0.0", "9.0.0"]);
    }

    [Test]
    public async Task Between_WithABlankLowerBound_KeepsNothing()
    {
        await Assert.That(VersionNormalizer.Between(["1.0.0"], v => v, after: " ")).IsEmpty()
            .Because("IsNewerThan gives the same answer one candidate at a time: nothing is newer than a blank");
    }

    [Test]
    public async Task NewerThan_WithABlankBaseline_KeepsEveryItemEvenABlankOne()
    {
        var kept = VersionNormalizer.NewerThan(["1.0.0", "x", ""], v => v, " ");

        await Assert.That(kept).IsEquivalentTo(["1.0.0", "x", ""], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task NewerThan_SkipsAnItemWithABlankVersion()
    {
        var kept = VersionNormalizer.NewerThan(["", "2.0.0"], v => v, "1.0.0");

        await Assert.That(kept).IsEquivalentTo(["2.0.0"]);
    }

    [Test]
    public async Task NewerThan_AnUnparseableItemBelowAParsedBaseline_IsCountedAsRejected()
    {
        using var rejections = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.VersionsRejectedAsUnparseable);

        VersionNormalizer.NewerThan(["not-a-version", "0.5.0"], v => v, "1.0.0");

        await Assert.That(rejections.Sum(m => m.Value)).IsEqualTo(1)
            .Because("such a string may be a release under a scheme no parser reads, dropped on every scan");
    }

    [Test]
    public async Task NewerThan_AParsedItemBelowTheBaseline_IsNotCounted()
    {
        using var rejections = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.VersionsRejectedAsUnparseable);

        VersionNormalizer.NewerThan(["0.5.0"], v => v, "1.0.0");

        await Assert.That(rejections).IsEmpty();
    }

    [Test]
    public async Task NewerThan_ADashDateWithANewerBuild_IsKeptAndNotCounted()
    {
        using var rejections = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.VersionsRejectedAsUnparseable);

        var kept = VersionNormalizer.NewerThan(["2020-09-14_1.822.10"], v => v, "2020-09-14_1.822.9");

        await Assert.That(kept).IsEquivalentTo(["2020-09-14_1.822.10"]);
        await Assert.That(rejections).IsEmpty();
    }
}
