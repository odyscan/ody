using System.Net;
using Odyssey.Abstractions.Scanner;
using RichardSzalay.MockHttp;
using TUnit.Assertions.Enums;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class EnrichmentSourceProberFolderTests
{
    [Test]
    public async Task ProbeAsync_FolderAndRootHoldAChangelog_ReturnsBothFolderFirst()
    {
        var prober = CreateProber(CaseSensitiveRepoWithFiles("CHANGELOG.md", "packages/cli/changes"));

        var results = await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo(
            [
                "https://github.com/owner/repo/blob/HEAD/packages/cli/changes",
                "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md",
            ],
            CollectionOrdering.Matching)
            .Because("a monorepo package keeps its own changelog in its folder and many keep the root's too; the folder's is passed on as its page, so the enricher reads that one file");
    }

    [Test]
    public async Task ProbeAsync_OnlyTheFolderHoldsAChangelog_ReturnsIt()
    {
        var prober = CreateProber(CaseSensitiveRepoWithFiles("packages/cli/CHANGELOG.md"));

        var results = await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo(
            ["https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md"]);
    }

    [Test]
    public async Task ProbeAsync_OnlyTheRootHoldsAChangelog_ReturnsIt()
    {
        var prober = CreateProber(CaseSensitiveRepoWithFiles("CHANGELOG.md"));

        var results = await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo(
            ["https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md"]);
    }

    private const string RootChangelog = "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md";

    private static MockHttpMessageHandler RepoWithRootChangelog(string text)
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md", "packages/cli/CHANGELOG.md");
        mock.When(HttpMethod.Get, RootChangelog).Respond("text/plain", text);
        return mock;
    }

    [Test]
    [Arguments("For API changes, see the [API CHANGELOG](packages/cli/CHANGELOG.md).")]
    [Arguments("See [the CLI's](./packages/cli/CHANGELOG.md).")]
    [Arguments("See [the CLI's](https://github.com/Owner/Repo/blob/main/packages/cli/CHANGELOG.md).")]
    [Arguments("See [the CLI's](packages/cli/CHANGELOG.md#unreleased).")]
    [Arguments("See [the CLI's](packages/cli/CHANGELOG.md?plain=1).")]
    [Arguments("See [the CLI's](/packages/cli/CHANGELOG.md).")]
    [Arguments("See [the CLI's](<packages/cli/CHANGELOG.md>).")]
    [Arguments("See [the CLI's](https://github.com/owner/repo/blob/v1.2.0/packages/cli/CHANGELOG.md).")]
    public async Task ProbeAsync_RootChangelogOpensWithALinkToTheFolders_ReturnsOnlyTheFolders(string intro)
    {
        var prober = CreateProber(RepoWithRootChangelog($"# CHANGELOG\n\n{intro}\n\n## Unreleased\n\n## 1.0.0\n"));

        var results = await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo(
            ["https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md"])
            .Because("a root changelog such as opentelemetry-js's is the SDK's, and opens by sending readers to the package's own");
    }

    [Test]
    [Arguments("# OpenTelemetry JS 2 Changelog\n\nSee [the CLI's](packages/cli/CHANGELOG.md).\n\n## 2.0.0\n")]
    [Arguments("# Changelog (2024)\n\nSee [the CLI's](packages/cli/CHANGELOG.md).\n\n## 2.0.0\n")]
    [Arguments("# CHANGELOG\n\nSee [the CLI's](packages/cli/CHANGELOG.md).\n")]
    public async Task ProbeAsync_RootChangelogLinksToTheFoldersBeforeAnyVersionHeading_ReturnsOnlyTheFolders(string text)
    {
        var prober = CreateProber(RepoWithRootChangelog(text));

        var results = await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo(
            ["https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md"]);
    }

    [Test]
    [Arguments("# Change Log\n\nSee [Conventional Commits](https://conventionalcommits.org).\n\n# [3.0.0](https://github.com/owner/repo/compare/v2...v3)\n")]
    [Arguments("# CHANGELOG\n\nSee [the other package's](packages/other/CHANGELOG.md).\n\n## 1.0.0\n")]
    [Arguments("# CHANGELOG\n\nSee [the other package's](https://github.com/owner/repo/blob/main/packages/other/CHANGELOG.md).\n\n## 1.0.0\n")]
    [Arguments("# CHANGELOG\n\nSee [a fork's](https://github.com/someone/repo/blob/main/packages/cli/CHANGELOG.md).\n\n## 1.0.0\n")]
    [Arguments("# CHANGELOG\n\n## 1.0.0\n\n* moved [the CLI's](packages/cli/CHANGELOG.md)\n")]
    [Arguments("# CHANGELOG\n\n## 2024-05-01\n\n* moved [the CLI's](packages/cli/CHANGELOG.md)\n")]
    public async Task ProbeAsync_RootChangelogOpensWithNoLinkToTheFolders_ReturnsBoth(string text)
    {
        var prober = CreateProber(RepoWithRootChangelog(text));

        var results = await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo(
            ["https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md", RootChangelog],
            CollectionOrdering.Matching)
            .Because("a root changelog such as @aws-sdk/client-s3's has a section for every version, and is kept");
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound)]
    [Arguments(HttpStatusCode.Forbidden)]
    public async Task ProbeAsync_RootChangelogReadIsRefused_ReturnsBoth(HttpStatusCode status)
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md", "packages/cli/CHANGELOG.md");
        mock.When(HttpMethod.Get, RootChangelog).Respond(status);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo(
            ["https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md", RootChangelog],
            CollectionOrdering.Matching)
            .Because("the HEAD probe found the file, so a read refused for good still keeps the root changelog");
    }

    [Test]
    public async Task ProbeAsync_RootChangelogReadThrowsANonTransportError_ReturnsBoth()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md", "packages/cli/CHANGELOG.md");
        mock.When(HttpMethod.Get, RootChangelog).Throw(new InvalidOperationException("bad content"));
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo(
            ["https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md", RootChangelog],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task ProbeAsync_RootChangelogCannotBeRead_Throws()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md", "packages/cli/CHANGELOG.md");
        mock.When(HttpMethod.Get, RootChangelog).Respond(HttpStatusCode.ServiceUnavailable);
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    [Arguments("https://github.com/owner/repo")]
    [Arguments(FolderUrl)]
    public async Task ProbeAsync_NoFolderChangelogBesideTheRoots_ReadsNoChangelog(string url)
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        var read = mock.When(HttpMethod.Get, RootChangelog).Respond("text/plain", "See [the CLI's](packages/cli/CHANGELOG.md).");
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(url)), CancellationToken.None);

        await Assert.That(mock.GetMatchCount(read)).IsEqualTo(0);
        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo([RootChangelog]);
    }

    [Test]
    public async Task ProbeAsync_FolderProbeFails_Throws()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/packages/cli/CHANGELOG.md")
            .Respond(HttpStatusCode.ServiceUnavailable);
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task ProbeAsync_FolderAndRepositoryUrlsForOneRepository_GiveOneReleasesSource()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(
            Hint(Repo(FolderUrl), Page("https://github.com/owner/repo#readme")), CancellationToken.None);

        var releases = results.Where(s => s.Type == ScanSourceType.GitHubReleases).Select(s => s.Url);
        await Assert.That(releases).IsEquivalentTo(["https://api.github.com/repos/owner/repo/releases"]);
    }

    [Test]
    [Arguments("https://github.com/owner/repo/tree/HEAD/packages/../../other")]
    [Arguments("https://github.com/owner/repo/tree/HEAD/packages%2F..%2F..%2Fother")]
    [Arguments("https://github.com/owner/repo/tree/HEAD//packages/cli")]
    public async Task ProbeAsync_FolderThatLeavesTheRepository_SearchesTheRoot(string url)
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md").Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(url)), CancellationToken.None);

        var changelog = results.FirstOrDefault(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog?.Url).IsEqualTo("https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md");
    }
}
