using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Tests.Common;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class MigrationGuideLookupTests : IDisposable
{
    private const string Tree = "https://api.github.com/repos/owner/repo/git/trees/HEAD";
    private const string Blob = "https://github.com/owner/repo/blob/HEAD/";

    private readonly LocalReportWriterFixture _fixture = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
    private string[] _paths = ["UPGRADING-16.md", "UPGRADING-17.md", "UPGRADING.md"];
    private bool _down;
    private readonly StubHandler _github;

    public MigrationGuideLookupTests() => _github = new StubHandler(Answer);

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (_down)
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        return request.RequestUri!.AbsoluteUri == Tree
            ? new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"tree":[""" + string.Join(',', _paths.Select(p => $$"""{"path":"{{p}}","type":"blob","sha":"0"}""")) + "]}"),
            }
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    public void Dispose()
    {
        _github.Dispose();
        _fixture.Dispose();
    }

    private MigrationGuideLookup Lookup()
    {
        var token = new AmbientGitHubTokenReader(
            NullLogger.Instance, name => name == "GITHUB_TOKEN" ? "tok" : null, _ => Task.FromResult<string?>(null));
        var finder = new MigrationGuideFinder(
            new SingleClientHttpClientFactory(new HttpClient(_github)), NullLogger<MigrationGuideFinder>.Instance,
            Tenancy.SingleTenant, token);
        return new MigrationGuideLookup(_fixture.LocalStore, new MigrationGuideStore(_fixture.Connection), finder, _clock);
    }

    private async Task<InventoryEntry> PackageAsync(string? releasesUrl = "https://api.github.com/repos/owner/repo/releases")
    {
        var entry = await _fixture.SeedAsync("npm", "next", "15.0.0", "package.json");
        if (releasesUrl is not null)
        {
            await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
                entry.Id, [new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases, releasesUrl, "GitHub Releases", "", false)],
                _clock.GetUtcNow().UtcDateTime, CancellationToken.None);
        }

        return entry;
    }

    [Test]
    [Arguments("15.4.0", "17.1.0", new[] { 16, 17 })]
    [Arguments("v16.0.0", "17.0.0", new[] { 17 })]
    [Arguments("17.0.0", "17.2.0", new int[0])]
    [Arguments("1.0.0", "20261221.0.0", new int[0])]
    public async Task ForAsync_ShowsTheGuideOfEachMajorCrossed(string from, string to, int[] majors)
    {
        var package = await PackageAsync();

        var guides = await Lookup().ForAsync(package, from, to, online: true, CancellationToken.None);

        await Assert.That(guides.Select(g => g.Major)).IsEquivalentTo(majors.Select(m => (int?)m));
        await Assert.That(_github.SendCount).IsEqualTo(majors.Length == 0 ? 0 : 1)
            .Because("a report that crosses no major looks up no guide");
    }

    [Test]
    public async Task ForAsync_NoGuideNamesACrossedMajor_ShowsTheOneThatNamesNone()
    {
        var package = await PackageAsync();

        var guides = await Lookup().ForAsync(package, "17.0.0", "18.0.0", online: true, CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(null, Blob + "UPGRADING.md")]);
    }

    [Test]
    public async Task ForAsync_KeptListing_IsListedAgainOnlyForAMissingMajorADayLater()
    {
        var package = await PackageAsync();
        await Lookup().ForAsync(package, "15.0.0", "17.0.0", online: true, CancellationToken.None);

        await Lookup().ForAsync(package, "16.0.0", "17.0.0", online: true, CancellationToken.None);
        await Lookup().ForAsync(package, "17.0.0", "18.0.0", online: true, CancellationToken.None);
        await Assert.That(_github.SendCount).IsEqualTo(1)
            .Because("the stored listing names 17's guide, and was taken less than a day ago");

        _paths = [.. _paths, "UPGRADING-18.md"];
        _clock.Advance(TimeSpan.FromDays(1));
        var guides = await Lookup().ForAsync(package, "17.0.0", "18.0.0", online: true, CancellationToken.None);

        await Assert.That(_github.SendCount).IsEqualTo(2);
        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(18, Blob + "UPGRADING-18.md")]);
    }

    [Test]
    public async Task ForAsync_GitHubFails_KeepsNothingAndWaitsBeforeAskingAgain()
    {
        var package = await PackageAsync();
        var lookup = Lookup();
        _down = true;

        await lookup.ForAsync(package, "15.0.0", "17.0.0", online: true, CancellationToken.None);
        var failedSends = _github.SendCount;
        await lookup.ForAsync(package, "16.0.0", "17.0.0", online: true, CancellationToken.None);
        await Assert.That(_github.SendCount).IsEqualTo(failedSends)
            .Because("other packages from a rate-limited repository must not ask it again in the same run");

        _down = false;
        _clock.Advance(TimeSpan.FromMinutes(10));
        var guides = await lookup.ForAsync(package, "16.0.0", "17.0.0", online: true, CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(17, Blob + "UPGRADING-17.md")])
            .Because("a failed lookup is not kept as finding none");
    }

    [Test]
    [Arguments(true, null)]
    [Arguments(false, "https://api.github.com/repos/owner/repo/releases")]
    public async Task ForAsync_NoRepositoryOrOffline_SendsNothing(bool online, string? releasesUrl)
    {
        var package = await PackageAsync(releasesUrl);

        var guides = await Lookup().ForAsync(package, "15.0.0", "17.0.0", online, CancellationToken.None);

        await Assert.That(guides).IsEmpty();
        await Assert.That(_github.SendCount).IsEqualTo(0);
    }
}
