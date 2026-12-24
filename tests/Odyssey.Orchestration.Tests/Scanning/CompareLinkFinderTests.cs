using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Orchestration.ReleasePages;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed partial class CompareLinkFinderTests
{
    private const string TagsUrl = "github.com/owner/repo.git/git-upload-pack";
    private const string SecondPageUrl = "releases?page=2&per_page=100";
    private const string Compare = "https://github.com/owner/repo/compare/";
    private const string OldCommit = "1111111111111111111111111111111111111111";
    private const string NewCommit = "2222222222222222222222222222222222222222";

    private readonly FakeHttpMessageHandler _http = new();
    private readonly FakeCommits _commits = new();

    [Test]
    [Arguments("pkg", "1.0.0", "2.0.0", "v1.0.0 v2.0.0", "v1.0.0...v2.0.0")]
    [Arguments("pkg", "1.0.0", "2.0.0", "1.0.0 v2.0.0", "1.0.0...v2.0.0")]
    [Arguments("Pkg", "13.0.0", "13.0.4", "13.0 13.0.4", "13.0...13.0.4")]
    [Arguments("@scope/pkg", "1.0.0", "1.1.0", "@scope/pkg@1.0.0 @scope/pkg@1.1.0 v1.0.0 v1.1.0", "%40scope/pkg%401.0.0...%40scope/pkg%401.1.0")]
    public async Task FindAsync_BothVersionsTagged_LinksTheRealTags(
        string package, string from, string to, string tags, string expected)
    {
        ServeTags(tags.Split(' '));

        var link = await FindAsync(package, from, to);

        await Assert.That(link).IsEqualTo(new CompareLink(Compare + expected, CouldNotLook: false));
        await Assert.That(_commits.Asked).IsEmpty();
        await Assert.That(_http.SentRequests.Count(r => r.RequestUri!.Host == "github.com")).IsEqualTo(1)
            .Because("one listing has the tags of every version");
    }

    [Test]
    public async Task FindAsync_TagListing_CarriesNoCredential()
    {
        ServeTags("v1.0.0", "v2.0.0");

        await FindAsync("pkg", "1.0.0", "2.0.0", new AuthCredential("token", CredentialScheme.BearerToken));

        var listing = _http.SentRequests.Single(r => r.Method == HttpMethod.Post);
        await Assert.That(listing.Headers.Authorization).IsNull();
        await Assert.That(listing.Headers.GetValues("Git-Protocol")).IsEquivalentTo(["version=2"]);
    }

    [Test]
    public async Task FindAsync_TagsDropTheZeroMajor_LinksThem()
    {
        ServeTags("r180", "r186.1", "dev");

        await Assert.That((await FindAsync("three", "0.180.0", "0.186.1")).Url).IsEqualTo($"{Compare}r180...r186.1");
    }

    [Test]
    public async Task FindAsync_TagsDropTheZeroMajorAndCommitsAreRecorded_LinksTheCommits()
    {
        ServeTags("r180", "r186");
        (_commits.ByVersion["0.180.0"], _commits.ByVersion["0.186.0"]) = (OldCommit, NewCommit);
        _http.AddResponse("/compare/", string.Empty);

        await Assert.That((await FindAsync("three", "0.180.0", "0.186.0")).Url).IsEqualTo($"{Compare}{OldCommit}...{NewCommit}")
            .Because("the registry's record is certain, and a shortened tag is a guess");
    }

    [Test]
    [Arguments("1.0.0", "1.2.0", "v0.1.0 v0.2 v1.0.0")]
    [Arguments("1.2.3", "1.2.4", "v2.3 v2.4")]
    [Arguments("0.2.3", "0.2.4", "other-v2.3 other-v2.4")]
    public async Task FindAsync_TagOfAnotherVersionThatLooksShortened_IsNotUsed(string from, string to, string tags)
    {
        ServeTags(tags.Split(' '));

        await Assert.That(await FindAsync("pkg", from, to)).IsEqualTo(CompareLink.None);
    }

    [Test]
    [Arguments(HttpStatusCode.OK)]
    [Arguments(HttpStatusCode.InternalServerError)]
    [Arguments(HttpStatusCode.BadGateway)]
    public async Task FindAsync_VersionWithoutATag_UsesTheCommitTheRegistryRecords(HttpStatusCode page)
    {
        ServeTags("v2.0.0");
        _commits.ByVersion["1.0.0"] = OldCommit;
        _http.AddResponse("/compare/", page, string.Empty);

        var link = await FindAsync("pkg", "1.0.0", "2.0.0");

        await Assert.That(link.Url).IsEqualTo($"{Compare}{OldCommit}...v2.0.0");
        await Assert.That(_http.SentRequests[^1].Method).IsEqualTo(HttpMethod.Head);
    }

    [Test]
    public async Task FindAsync_CommitGitHubDoesNotHave_GivesNoLink()
    {
        ServeTags();
        (_commits.ByVersion["1.0.0"], _commits.ByVersion["2.0.0"]) = (OldCommit, NewCommit);
        _http.AddResponse("/compare/", HttpStatusCode.NotFound, string.Empty);

        await Assert.That(await FindAsync("pkg", "1.0.0", "2.0.0")).IsEqualTo(CompareLink.None);
    }

    [Test]
    [Arguments(null)]
    [Arguments("main")]
    [Arguments("../../../other/repo")]
    public async Task FindAsync_NoTagAndNoCommit_GivesNoLink(string? recorded)
    {
        ServeTags("v2.0.0", "nightly");
        _commits.ByVersion["1.0.0"] = recorded;

        await Assert.That(await FindAsync("pkg", "1.0.0", "2.0.0")).IsEqualTo(CompareLink.None);
        await Assert.That(_http.SentRequests.Any(r => r.Method == HttpMethod.Head)).IsFalse();
    }

    [Test]
    public async Task FindAsync_BothVersionsFromOneCommit_GivesNoLink()
    {
        ServeTags();
        (_commits.ByVersion["1.0.0"], _commits.ByVersion["1.0.1"]) = (OldCommit, OldCommit);

        await Assert.That(await FindAsync("pkg", "1.0.0", "1.0.1")).IsEqualTo(CompareLink.None);
    }

    [Test]
    public async Task FindAsync_PackageReleasedUnderOtherVersions_LinksTheReleasesThatNameIt()
    {
        ServeTags("4.1.20.0", "4.1.27.0", "4.1.100.2");
        _http.AddResponse(ListUrl, JsonSerializer.Serialize(new[]
        {
            MakeRelease("4.1.27.0", "* S3 (4.1.100.2)\n\t* Fixed uploads."),
            MakeRelease("4.1.20.0", "* S3 (4.1.99.0)\n\t* Fixed downloads."),
        }));

        var link = await FindAsync("AWSSDK.S3", "4.1.99.0", "4.1.100.2");

        await Assert.That(link.Url).IsEqualTo($"{Compare}4.1.20.0...4.1.27.0")
            .Because("the bare tag 4.1.100.2 is another release of the whole SDK");
    }

    [Test]
    public async Task FindAsync_SharedReleaseOnTheSecondPage_IsFound()
    {
        ServeTags("4.1.20.0", "4.1.27.0");
        ServeSharedReleases();
        _http.AddResponse(SecondPageUrl, JsonSerializer.Serialize(new[] { MakeRelease("4.1.20.0", "* S3 (4.1.99.0)\n\t* Fixed downloads.") }));

        await Assert.That((await FindAsync("AWSSDK.S3", "4.1.99.0", "4.1.100.2")).Url).IsEqualTo($"{Compare}4.1.20.0...4.1.27.0");
    }

    [Test]
    [Arguments(HttpStatusCode.Unauthorized, "v")]
    [Arguments(HttpStatusCode.Forbidden, "v")]
    [Arguments(HttpStatusCode.UnavailableForLegalReasons, "v")]
    [Arguments(HttpStatusCode.Unauthorized, "pkg-v")]
    public async Task FindAsync_TagsNotReadable_ReadsTheTagsOfTheReleases(HttpStatusCode status, string prefix)
    {
        _http.AddResponse(TagsUrl, status, string.Empty);
        _http.AddResponse(ListUrl, MakeReleaseListJson($"{prefix}2.0.0", $"{prefix}1.0.0"));

        await Assert.That((await FindAsync("pkg", "1.0.0", "2.0.0")).Url).IsEqualTo($"{Compare}{prefix}1.0.0...{prefix}2.0.0");
    }

    [Test]
    public async Task FindAsync_OnlyAChangelogSource_LinksItsRepository()
    {
        ServeTags("v1.0.0", "v2.0.0");

        var link = await Finder().FindAsync(
            [Source(ScanSourceType.Changelog, "https://github.com/owner/repo/blob/main/CHANGELOG.md")],
            "1.0.0", "2.0.0", CancellationToken.None);

        await Assert.That(link.Url).IsEqualTo($"{Compare}v1.0.0...v2.0.0");
        await Assert.That(_http.SentRequests).HasSingleItem();
    }

    [Test]
    public async Task FindAsync_OnlyDotnetReleaseNotes_GivesNoLink()
    {
        var notes = new ConfiguredSource(ScanSourceType.GitHubReleases, "https://github.com/dotnet/core", "System.Text.Json")
        {
            Credential = AuthCredential.None,
        };

        var link = await Finder().FindAsync([notes], "9.0.0", "10.0.0", CancellationToken.None);

        await Assert.That(link).IsEqualTo(CompareLink.None);
        await Assert.That(_http.SentRequests).IsEmpty().Because("its tags compare release notes, not the package");
    }

    /// <summary>A full first page: one release names the package's newer version, so the older one is further back.</summary>
    private void ServeSharedReleases() =>
        _http.AddResponse(ListUrl, JsonSerializer.Serialize(Enumerable.Range(0, 100)
            .Select(i => i == 0 ? MakeRelease("4.1.27.0", "* S3 (4.1.100.2)\n\t* Fixed uploads.") : MakeRelease($"4.0.{i}.0"))));

    private Task<CompareLink> FindInAsync(params string[] repositories) =>
        Finder().FindAsync(
            [
                Source(ScanSourceType.Npm, "https://registry.npmjs.org"),
                .. repositories.Select(repo => Source(ScanSourceType.GitHubReleases, $"https://github.com/{repo}")),
            ],
            "1.0.0", "2.0.0", CancellationToken.None);

    private static ConfiguredSource Source(ScanSourceType type, string url) =>
        new(type, url, "pkg", Ecosystem: type == ScanSourceType.Npm ? "npm" : string.Empty) { Credential = AuthCredential.None };

    private void ServeTags(params string[] tags) => ServeTagsOf("owner/repo", tags);

    private void ServeTagsOf(string repo, params string[] tags) =>
        _http.AddResponse($"github.com/{repo}.git/git-upload-pack", string.Concat(tags.Select(tag => $"003d{NewCommit} refs/tags/{tag}\n")) + "0000");

    private Task<CompareLink> FindAsync(string package, string from, string to, AuthCredential? credential = null) =>
        Finder().FindAsync(
            [
                new ConfiguredSource(ScanSourceType.Npm, "https://registry.npmjs.org", package, Ecosystem: "npm") { Credential = AuthCredential.None },
                new ConfiguredSource(ScanSourceType.GitHubReleases, "https://github.com/owner/repo", package) { Credential = credential ?? AuthCredential.None },
            ],
            from, to, CancellationToken.None);

    private CompareLinkFinder Finder()
    {
        var clients = new SingleClientHttpClientFactory(new HttpClient(_http) { BaseAddress = new Uri("https://api.github.com/") });
        var releases = new GitHubReleasesEnricher(
            clients,
            new ReleasePageReader(clients, NullLogger<ReleasePageReader>.Instance, TimeProvider.System),
            NullLogger<GitHubReleasesEnricher>.Instance,
            TimeProvider.System);
        var registrations = new FakeScannerRegistrations();
        registrations.AddCommitReader(ScanSourceType.Npm, _commits);
        return new CompareLinkFinder(
            releases,
            new VersionSourceFactory(registrations, NullLogger<VersionSourceFactory>.Instance),
            clients,
            NullLogger<CompareLinkFinder>.Instance);
    }

    private sealed class FakeCommits : IPublishedCommitReader
    {
        public Dictionary<string, string?> ByVersion { get; } = [];

        public List<string> Asked { get; } = [];

        public Task<string?> ReadCommitAsync(SourceDescriptor registrySource, string version, CancellationToken cancellationToken)
        {
            Asked.Add(version);
            return Task.FromResult(ByVersion.GetValueOrDefault(version));
        }
    }
}
