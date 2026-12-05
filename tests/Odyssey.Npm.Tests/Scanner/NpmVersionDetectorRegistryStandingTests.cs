using Odyssey.Npm.Scanner.Tests.Fakes;
using static Odyssey.Npm.Scanner.Tests.NpmVersionDetectorSetup;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmVersionDetectorRegistryStandingTests
{
    [Test]
    public async Task DetectVersionsAsync_WhenPackageNotFound_DoesNotClaimToHaveEnumerated()
    {
        var detector = CreateDetector(new FakeNpmHttpHandler());

        var detection = await detector.DetectVersionsAsync(
            MakeSource("nonexistent"), MakeContext(), CancellationToken.None);

        await Assert.That(detection.Enumerated).IsFalse().Because("reading a missing package as 'the registry offers nothing' would mark every held version removed");
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalScanWhenPackageNotFound_ReturnsNothing()
    {
        var detector = CreateDetector(new FakeNpmHttpHandler());

        var detection = await detector.DetectVersionsAsync(
            MakeSource("nonexistent"), MakeContext("1.0.0"), CancellationToken.None);

        await Assert.That(detection.Versions).IsEmpty();
        await Assert.That(detection.Enumerated).IsFalse();
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalScanWhereEveryDocumentAnswers_ClaimsToHaveEnumerated()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "3.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"));
        var detector = CreateDetector(handler);

        var detection = await detector.DetectVersionsAsync(
            MakeSource(), MakeContext("1.0.0", includePrerelease: true), CancellationToken.None);

        await Assert.That(detection.Enumerated).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_WritesOfferedOnEveryVersionItReturns()
    {
        var json = MakePackumentJson(
            ("1.0.0", null, null, null),
            ("2.0.0", null, null, null));
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var detection = await detector.DetectVersionsAsync(
            MakeSource(), MakeContext(includePrerelease: true), CancellationToken.None);

        await Assert.That(detection.Enumerated).IsTrue();
        foreach (var version in detection.Versions)
        {
            await Assert.That(RegistryStandingBag.Of(Bag(version))).IsEqualTo(RegistryStanding.Offered).Because("npm has no unlisted state, and writing it on every scan stops a version back from an unpublish staying removed");
        }
    }

    [Test]
    public async Task DetectVersionsAsync_WritesOfferedOnRestatementCandidatesToo()
    {
        var json = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var detector = CreateDetector(new FakeNpmHttpHandler()
            .AddResponse("lodash", json, acceptContains: "vnd.npm.install-v1+json"));

        var detection = await detector.DetectVersionsAsync(
            MakeSource(), MakeContext("2.0.0", includePrerelease: true), CancellationToken.None);

        var candidate = detection.Versions.Single(v => v.Version == "1.0.0");
        await Assert.That(candidate.IsRestatementCandidate).IsTrue().Because("candidates are the only versions an incremental scan speaks for, so their bag needs standing too");
        await Assert.That(RegistryStandingBag.Of(Bag(candidate))).IsEqualTo(RegistryStanding.Offered);
    }

    [Test]
    public async Task DetectVersionsAsync_WhenPrereleasesAreExcluded_DoesNotClaimToHaveEnumerated()
    {
        var json = MakePackumentJson(
            ("1.0.0", null, null, null),
            ("2.0.0", null, null, null));
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var detection = await detector.DetectVersionsAsync(
            MakeSource(), MakeContext(includePrerelease: false), CancellationToken.None);

        await Assert.That(detection.Enumerated).IsFalse().Because("a held prerelease would otherwise read as removed");
    }

    [Test]
    public async Task DetectVersionsAsync_WhenAVersionDocumentCannotBeFetched_DoesNotClaimToHaveEnumerated()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "3.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);

        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);

        var detection = await detector.DetectVersionsAsync(
            MakeSource(), MakeContext("2.0.0", includePrerelease: true), CancellationToken.None);

        await Assert.That(detection.Versions.Any(v => v.Version == "3.0.0")).IsFalse();
        await Assert.That(detection.Enumerated).IsFalse().Because("the failed version is in neither half, so trusting the list would call a listed version removed");
    }

    private const string UnreadableVersionFields = "\"types\":[\"index.d.ts\"]";

    [Test]
    public async Task DetectVersionsAsync_InitialScanWithAnUnreadableVersion_SkipsOnlyThatVersion()
    {
        var json = "{\"name\":\"lodash\",\"time\":{},\"versions\":{"
            + "\"1.0.0\":{\"name\":\"lodash\",\"version\":\"1.0.0\"," + UnreadableVersionFields + "},"
            + "\"2.0.0\":{\"name\":\"lodash\",\"version\":\"2.0.0\"}}}";
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var detection = await detector.DetectVersionsAsync(
            MakeSource(), MakeContext(includePrerelease: true), CancellationToken.None);

        await Assert.That(detection.Versions.Select(v => v.Version)).IsEquivalentTo(["2.0.0"]);
        await Assert.That(detection.Enumerated).IsFalse();
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalScanWithAnUnreadableVersion_SkipsOnlyThatVersion()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "3.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", "{\"name\":\"lodash\",\"version\":\"2.0.0\"," + UnreadableVersionFields + "}")
            .AddResponse("lodash/3.0.0", "{\"name\":\"lodash\",\"version\":\"3.0.0\"}");
        var detector = CreateDetector(handler);

        var detection = await detector.DetectVersionsAsync(
            MakeSource(), MakeContext("1.0.0", includePrerelease: true), CancellationToken.None);

        var fetched = detection.Versions.Where(v => !v.IsRestatementCandidate).Select(v => v.Version);
        await Assert.That(fetched).IsEquivalentTo(["3.0.0"]);
        await Assert.That(detection.Enumerated).IsFalse();
    }
}
