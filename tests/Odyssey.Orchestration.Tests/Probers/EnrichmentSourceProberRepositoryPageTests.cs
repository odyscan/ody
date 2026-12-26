using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Scanning.Probers;
using RichardSzalay.MockHttp;
using TUnit.Assertions.Enums;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class EnrichmentSourceProberRepositoryPageTests
{
    private const string OldName = "https://github.com/old-owner/old-repo";

    [Test]
    public async Task ProbeAsync_RepositoryRenamed_EverySourceUsesTheNewName()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md", "packages/cli/CHANGELOG.md");
        mock.When(HttpMethod.Head, OldName).Respond(_ => Redirect(GitHubProjectUrl));
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo($"{OldName}/tree/HEAD/packages/cli")), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo(
            [
                "https://api.github.com/repos/owner/repo/releases",
                "https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md",
                "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md",
            ],
            CollectionOrdering.Matching)
            .Because("a renamed repository is stored by its new name, so a stranger who takes the old name later is never read");
    }

    [Test]
    public async Task ProbeAsync_RepositoryHasAStart_ItsSourcesCarryTheFirstVersion()
    {
        const string previous = "https://github.com/other-owner/other-repo";
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(HttpStatusCode.OK);
        mock.When(HttpMethod.Head, previous).Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(
            Hint(Repo(GitHubProjectUrl) with { Start = new SourceStart("2.47.0-pre1", previous) }), CancellationToken.None);

        await Assert.That(results.Where(s => s.Url.Contains("owner/repo/")).Select(s => s.FirstVersion))
            .IsEquivalentTo(new string?[] { "2.47.0-pre1", "2.47.0-pre1" })
            .Because("Grpc.Core.Api, for one, moved from grpc/grpc to grpc/grpc-dotnet at 2.47.0-pre1");
    }

    [Test]
    public async Task ProbeAsync_AFolderRepositoryHasAStart_EverySourceCarriesTheFirstVersion()
    {
        var prober = CreateProber(CaseSensitiveRepoWithFiles("CHANGELOG.md", "packages/cli/changes"));

        var results = await prober.ProbeAsync(
            Hint(Repo(FolderUrl) with { Start = new SourceStart("2.0.0", "https://github.com/other-owner/other-repo") }),
            CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(3);
        await Assert.That(results.All(s => s.FirstVersion == "2.0.0")).IsTrue();
    }

    [Test]
    public async Task ProbeAsync_PreviousRepositoryIsTheSameUnderAnOlderName_TheSourcesApplyToEveryVersion()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, OldName).Respond(_ => Redirect(GitHubProjectUrl));
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(
            Hint(Repo(GitHubProjectUrl) with { Start = new SourceStart("8.0.0", OldName) }), CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(2);
        await Assert.That(results.All(s => s.FirstVersion is null)).IsTrue()
            .Because("a repository GitHub moved, such as JeremySkinner/FluentValidation, is one repository, so its releases cover every version");
    }

    [Test]
    public async Task ProbeAsync_PreviousRepositoryPageFails_Throws()
    {
        const string previous = "https://github.com/other-owner/other-repo";
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(HttpStatusCode.OK);
        mock.When(HttpMethod.Head, previous).Respond(HttpStatusCode.ServiceUnavailable);
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(
                Hint(Repo(GitHubProjectUrl) with { Start = new SourceStart("2.0.0", previous) }), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task ProbeAsync_RepositoryPageAnswersWithoutRedirect_KeepsTheName()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo(
            [
                "https://api.github.com/repos/owner/repo/releases",
                "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md",
            ]);
    }

    [Test]
    [Arguments("https://github.com/login?return_to=%2Fowner%2Frepo")]
    [Arguments("https://github.com/other-owner/other-repo/tree/main")]
    [Arguments("https://gitlab.com/other-owner/other-repo")]
    public async Task ProbeAsync_RepositoryRedirectsOffARepository_KeepsTheName(string target)
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(_ => Redirect(target));
        mock.When(HttpMethod.Head, target).Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var releases = results.First(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases.Url).IsEqualTo("https://api.github.com/repos/owner/repo/releases");
    }

    [Test]
    public async Task ProbeAsync_TwoNamesForOneRepository_GiveOneSetOfSources()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, OldName).Respond(_ => Redirect(GitHubProjectUrl));
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(OldName), Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo(
            [
                "https://api.github.com/repos/owner/repo/releases",
                "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md",
            ]);
    }

    [Test]
    [Arguments(OldName)]
    [Arguments(GitHubProjectUrl)]
    public async Task ProbeAsync_RootAndFolderUrlsForOneRepository_SearchesTheFolder(string rootUrl)
    {
        var mock = CaseSensitiveRepoWithFiles("packages/cli/CHANGELOG.md");
        mock.When(HttpMethod.Head, OldName).Respond(_ => Redirect(GitHubProjectUrl));
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(rootUrl), Page(FolderUrl)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url)).IsEquivalentTo(
            ["https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md"])
            .Because("whichever URL names the package folder, under either name, the folder is still searched");
    }

    [Test]
    [Arguments(HttpStatusCode.TooManyRequests)]
    [Arguments(HttpStatusCode.ServiceUnavailable)]
    [Arguments(HttpStatusCode.Forbidden)]
    public async Task ProbeAsync_RepositoryPageFails_Throws(HttpStatusCode status)
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(status);
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>()
                .Because("a name stored unchecked is the stale name the lookup exists to catch, and a 403 may hide a rename");
    }

    [Test]
    public async Task ProbeAsync_RepositoryPageNeverStopsRedirecting_Throws()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(_ => Redirect(GitHubProjectUrl));
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>()
                .Because("a page that still redirects at the hop limit has not named the repository");
    }

    [Test]
    public async Task ProbeAsync_RepositoryPageNetworkError_Throws()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Throw(new HttpRequestException("Network error"));
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task ProbeAsync_RepositoryPageTimesOut_Throws()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Throw(new TaskCanceledException("timed out"));
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task ProbeAsync_CallerCancelsDuringTheRepositoryPage_Cancels()
    {
        using var caller = new CancellationTokenSource();
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(_ =>
        {
            caller.Cancel();
            throw new TaskCanceledException("cancelled");
        });
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), caller.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task ProbeAsync_RepositoryPageNotFound_KeepsTheName()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var releases = results.First(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases.Url).IsEqualTo("https://api.github.com/repos/owner/repo/releases");
    }

    [Test]
    public async Task ProbeAsync_RepositoryPageThrowsANonTransportError_KeepsTheName()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Throw(new InvalidOperationException("bad request"));
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo(
            [
                "https://api.github.com/repos/owner/repo/releases",
                "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md",
            ],
            CollectionOrdering.Matching)
            .Because("a retry would get the same answer, so the name is kept as written rather than failing the probe");
    }

    [Test]
    public async Task ProbeAsync_RepositoryPageRefusedByScreening_KeepsTheNameAndWarns()
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md");
        mock.When(HttpMethod.Head, GitHubProjectUrl).Throw(new PublicAddressBlockedException("github.com"));
        var logger = new CapturingLogger<EnrichmentSourceProber>();
        var prober = CreateProber(mock, logger: logger);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var releases = results.First(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases.Url).IsEqualTo("https://api.github.com/repos/owner/repo/releases");
        await Assert.That(logger.Messages(LogLevel.Warning).Any(m => m.Contains("Refusing repository page probe"))).IsTrue();
    }

    [Test]
    public async Task ProbeAsync_BlankPreviousRepositoryUrl_IsNotProbed()
    {
        var pages = new ConcurrentQueue<string>();
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md").Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(request =>
        {
            if (request.RequestUri!.Host == "github.com")
                pages.Enqueue(request.RequestUri.AbsoluteUri);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(
            Hint(Repo(GitHubProjectUrl) with { Start = new SourceStart("2.0.0", "") }), CancellationToken.None);

        await Assert.That(pages).IsEquivalentTo([GitHubProjectUrl]);
        await Assert.That(results.All(s => s.FirstVersion == "2.0.0")).IsTrue();
    }
}
