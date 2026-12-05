using Odyssey.Npm.Scanner.Tests.Fakes;
using static Odyssey.Npm.Scanner.Tests.NpmVersionDetectorSetup;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmVersionDetectorPrereleaseTests
{
    [Test]
    public async Task DetectVersionsAsync_InitialByDefault_ExcludesPrereleases()
    {
        var json = MakePackumentJson(
            ("1.0.0", null, null, null),
            ("1.1.0-beta.1", null, null, null),
            ("2.0.0", null, null, null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version).ToArray())
            .IsEquivalentTo(["1.0.0", "2.0.0"]);
    }

    [Test]
    public async Task DetectVersionsAsync_InitialWithIncludePrerelease_ReturnsPrereleases()
    {
        var json = MakePackumentJson(
            ("1.0.0", null, null, null),
            ("1.1.0-beta.1", null, null, null),
            ("2.0.0", null, null, null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(
            MakeSource(), MakeContext(includePrerelease: true), CancellationToken.None)).Versions;

        await Assert.That(result.Count).IsEqualTo(3);
        await Assert.That(result.Select(v => v.Version).ToArray())
            .IsEquivalentTo(["1.0.0", "1.1.0-beta.1", "2.0.0"]);
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalStableOnly_ExcludesPrereleasesAndAppliesBaseline()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "1.1.0-beta.1", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["2.0.0", "1.0.0"]).Because("1.1.0-beta.1 is above the floor, so it is dropped, not carried as a thin candidate that would look new");
        await Assert.That(handler.RequestLog.Any(r => r.Url.Contains("lodash/1.1.0-beta.1"))).IsFalse();
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalWithIncludePrerelease_ReturnsPrereleases()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "1.1.0-beta.1", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/1.1.0-beta.1", MakeVersionDocumentJson("1.1.0-beta.1"))
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(
            MakeSource(), MakeContext("1.0.0", includePrerelease: true), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version).ToArray())
            .IsEquivalentTo(["1.1.0-beta.1", "2.0.0", "1.0.0"]);
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalStableOnlyWhenAllNewerArePrereleases_ReturnsOnlyTheBaseline()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0-beta.1",
            versions: ["1.0.0", "2.0.0-beta.1"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0-beta.1", MakeVersionDocumentJson("2.0.0-beta.1"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["1.0.0"]).Because("stable-only drops the prerelease and the per-version endpoint is never hit, leaving the baseline to restate");
        await Assert.That(handler.RequestLog.Any(r => r.Url.Contains("lodash/2.0.0-beta.1"))).IsFalse();
    }
}
