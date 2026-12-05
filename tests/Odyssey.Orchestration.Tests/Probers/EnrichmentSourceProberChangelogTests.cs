using System.Collections.Concurrent;
using System.Net;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using RichardSzalay.MockHttp;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class EnrichmentSourceProberChangelogTests
{
    [Test]
    public async Task ProbeAsync_ChangelogMdExists_ReturnsVerifiedChangelogSource()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md")
            .Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var changelog = results.FirstOrDefault(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog).IsNotNull();
        await Assert.That(changelog!.Url).IsEqualTo(
            "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md");
        await Assert.That(changelog.IsVerified).IsTrue();
    }

    [Test]
    public async Task ProbeAsync_ChangelogMdMissing_FallsBackToChangesmd()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md")
            .Respond(HttpStatusCode.NotFound);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG")
            .Respond(HttpStatusCode.NotFound);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/Changelog.txt")
            .Respond(HttpStatusCode.NotFound);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGES.md")
            .Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var changelog = results.FirstOrDefault(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog).IsNotNull();
        await Assert.That(changelog!.Url).IsEqualTo(
            "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGES.md");
    }

    [Test]
    [Arguments("changelog.md")]
    [Arguments("Changelog.md")]
    [Arguments("RELEASENOTES.md")]
    [Arguments("HISTORY.md")]
    [Arguments("HISTORY")]
    public async Task ProbeAsync_OnlyThisSpellingExists_FindsIt(string filename)
    {
        var prober = CreateProber(CaseSensitiveRepoWithFiles(filename));

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var changelog = results.FirstOrDefault(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog?.Url).IsEqualTo($"https://raw.githubusercontent.com/owner/repo/HEAD/{filename}")
            .Because("GitHub paths are case-sensitive, so each name is tried in more than one spelling");
    }

    [Test]
    public async Task ProbeAsync_UpperAndLowerCaseSpellingsExist_ReturnsUpperCase()
    {
        var prober = CreateProber(CaseSensitiveRepoWithFiles("changelog.md", "CHANGELOG.md"));

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var changelog = results.FirstOrDefault(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog?.Url).IsEqualTo("https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md");
    }

    [Test]
    public async Task ProbeAsync_EarlierNameInLowerCaseAndLaterNameInUpperCase_ReturnsEarlierName()
    {
        var prober = CreateProber(CaseSensitiveRepoWithFiles("changelog.md", "CHANGES.md"));

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var changelog = results.FirstOrDefault(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog?.Url).IsEqualTo("https://raw.githubusercontent.com/owner/repo/HEAD/changelog.md");
    }

    [Test]
    public async Task ProbeAsync_HistoryWithAndWithoutExtensionExist_ReturnsTheOneWithExtension()
    {
        var prober = CreateProber(CaseSensitiveRepoWithFiles("HISTORY", "HISTORY.md"));

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var changelog = results.FirstOrDefault(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog?.Url).IsEqualTo("https://raw.githubusercontent.com/owner/repo/HEAD/HISTORY.md");
    }

    [Test]
    public async Task ProbeAsync_ChangelogFileProbes_AreSpeculativeAndTheRepositoryPageIsNot()
    {
        var sent = new ConcurrentQueue<(string Host, bool Speculative)>();
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(request =>
        {
            sent.Enqueue((request.RequestUri!.Host, request.IsSpeculative));
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var prober = CreateProber(mock);

        await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(sent.Where(r => r.Host == "raw.githubusercontent.com").Select(r => r.Speculative).Distinct()).IsEquivalentTo([true])
            .Because("a hit cancels the spellings behind it, so a caller must be able to tell those cancels from a real one");
        await Assert.That(sent.Single(r => r.Host == "github.com").Speculative).IsFalse();
    }

    [Test]
    public async Task ProbeAsync_NoChangelogFileExists_ReturnsNoChangelogSource()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(results.Any(s => s.Type == ScanSourceType.Changelog)).IsFalse();
    }
}
