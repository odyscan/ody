using Odyssey.NuGet.Scanner.Tests.Fakes;
using static Odyssey.NuGet.Scanner.Tests.NuGetVersionDetectorTests;

namespace Odyssey.NuGet.Scanner.Tests;

/// <summary>Stable versions only by default: prereleases are noise and each costs an enrichment call.</summary>
public sealed class NuGetVersionDetectorPrereleaseTests
{
    [Test]
    public async Task DetectVersionsAsync_ByDefault_ExcludesPrereleases()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("11.0.0"),
            MakeVersion("11.1.0-beta.1"),
            MakeVersion("12.0.0"),
        ]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version).ToArray())
            .IsEquivalentTo(["11.0.0", "12.0.0"]);
    }

    [Test]
    public async Task DetectVersionsAsync_WithIncludePrerelease_ReturnsPrereleases()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("11.0.0"),
            MakeVersion("11.1.0-beta.1"),
            MakeVersion("12.0.0"),
        ]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(
            MakeSource(), MakeContext(includePrerelease: true), CancellationToken.None)).Versions;

        await Assert.That(result.Count).IsEqualTo(3);
        await Assert.That(result.Select(v => v.Version).ToArray())
            .IsEquivalentTo(["11.0.0", "11.1.0-beta.1", "12.0.0"]);
    }

    [Test]
    public async Task DetectVersionsAsync_StableOnly_DropsPrereleasesAboveTheBaselineOnly()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("9.0.0"),
            MakeVersion("10.0.0"),
            MakeVersion("10.1.0-beta.1"),
            MakeVersion("11.0.0"),
        ]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("10.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["9.0.0", "10.0.0", "11.0.0"]).Because("a restatement candidate is never enriched, so the prerelease rule saves nothing there");
    }

    [Test]
    public async Task DetectVersionsAsync_StableOnly_CarriesPrereleasesBelowTheBaseline()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("9.0.0-beta.1"),
            MakeVersion("10.0.0"),
        ]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("10.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["9.0.0-beta.1", "10.0.0"]).Because("a prerelease seen earlier must keep being restated, or its deprecation freezes");
    }

    [Test]
    public async Task DetectVersionsAsync_StableOnlyWhenEveryNewerVersionIsAPrerelease_ReturnsOnlyTheBaseline()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("10.0.0"),
            MakeVersion("10.1.0-beta.1"),
            MakeVersion("11.0.0-rc.1"),
        ]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("10.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["10.0.0"]);
    }
}
