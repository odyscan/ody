using System.Collections.Concurrent;
using System.Diagnostics;
using Odyssey.Abstractions.Security.CredentialTrust;
using System.Net;
using RichardSzalay.MockHttp;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherCandidateTests
{
    /// <summary>
    /// No changelog is one fact about the repository, so it is warned where the fetch learns it, not once
    /// per version.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_NoCandidateFile_WarnsOncePerRepository()
    {
        var (enricher, _, logger) = CreateEnricherWithLogger();

        var first = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(MakeSource(), "2.0.0", null, CancellationToken.None);

        await Assert.That(first).IsNull();
        await Assert.That(logger.Warnings.SingleOrDefault()).IsNotNull().And.Contains("owner/repo");
    }

    /// <summary>A 200 with an empty body is not a hit, so a stub file does not stop the candidates behind it.</summary>
    [Test]
    public async Task EnrichVersionAsync_EmptyCandidateFile_KeepsLookingAtTheRest()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/CHANGELOG.md", string.Empty);
        handler.AddResponse("/CHANGES.md", BuildChangelog("1.0.0", "- Initial release"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Url).EndsWith("/CHANGES.md");
    }

    [Test]
    public async Task EnrichVersionAsync_OnlyAnEmptyCandidateFile_IsAnAbsenceNotADenial()
    {
        var mock = CaseSensitiveRepoWithFiles(("CHANGELOG.md", string.Empty));

        var result = await CreateEnricherWith(mock).EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    /// <summary>The citation a reader follows must name the file that matched, or it 404s.</summary>
    [Test]
    public async Task EnrichVersionAsync_NonDefaultCandidateMatched_ReportsThatCandidatesUrl()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGES.md", BuildChangelog("1.0.0", "- Initial release"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Url).EndsWith("/CHANGES.md");
    }

    /// <summary>GitHub paths are case-sensitive, so each name is tried in more than one spelling.</summary>
    [Test]
    [Arguments("changelog.md")]
    [Arguments("Changelog.md")]
    [Arguments("Changelog.txt")]
    [Arguments("RELEASENOTES.md")]
    [Arguments("HISTORY")]
    public async Task EnrichVersionAsync_OnlyThisSpellingExists_ReadsIt(string filename)
    {
        var mock = CaseSensitiveRepoWithFiles((filename, BuildChangelog("1.0.0", "- Initial release")));

        var result = await CreateEnricherWith(mock).EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Url).IsEqualTo($"https://raw.githubusercontent.com/owner/repo/HEAD/{filename}");
    }

    [Test]
    public async Task EnrichVersionAsync_UpperAndLowerCaseSpellingsExist_ReadsUpperCase()
    {
        var mock = CaseSensitiveRepoWithFiles(
            ("changelog.md", BuildChangelog("1.0.0", "- Lower")),
            ("CHANGELOG.md", BuildChangelog("1.0.0", "- Upper")));

        var result = await CreateEnricherWith(mock).EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).Contains("- Upper");
    }

    [Test]
    public async Task EnrichVersionAsync_EarlierNameInLowerCaseAndLaterNameInUpperCase_ReadsEarlierName()
    {
        var mock = CaseSensitiveRepoWithFiles(
            ("changelog.md", BuildChangelog("1.0.0", "- Changelog")),
            ("CHANGES.md", BuildChangelog("1.0.0", "- Changes")));

        var result = await CreateEnricherWith(mock).EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).Contains("- Changelog");
    }

    [Test]
    public async Task EnrichVersionAsync_UpperCaseSpellingForbidden_StillReadsLowerCase()
    {
        var mock = CaseSensitiveRepoWithFiles(("changelog.md", BuildChangelog("1.0.0", "- Lower")));
        mock.When("https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md").Respond(HttpStatusCode.Forbidden);

        var result = await CreateEnricherWith(mock).EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).Contains("- Lower");
    }

    [Test]
    public async Task EnrichVersionAsync_TwoCandidatesForbidden_Throws()
    {
        var mock = CaseSensitiveRepoWithFiles();
        mock.When("https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md").Respond(HttpStatusCode.Forbidden);
        mock.When("https://raw.githubusercontent.com/owner/repo/HEAD/HISTORY.md").Respond(HttpStatusCode.Forbidden);

        await Assert.That(async () => await CreateEnricherWith(mock)
                .EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();
    }

    private static MockHttpMessageHandler CaseSensitiveRepoWithFiles(params (string Filename, string Content)[] files)
    {
        var mock = new MockHttpMessageHandler();
        foreach (var (filename, content) in files)
            mock.When($"https://raw.githubusercontent.com/owner/repo/HEAD/{filename}").Respond("text/plain", content);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        return mock;
    }

    /// <summary>
    /// The branch fallback builds its own URL, so it is the other place the citation can come out wrong.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_OnlyTheBranchFallbackAnswers_ReportsThatBranchsUrl()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/main/CHANGELOG.md", ReadableChangelog);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Url).Contains("/main/");
    }

    /// <summary>
    /// The source exists and cannot be read, so it throws naming the credential, and the scan counts it
    /// against the source's health.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_CredentialCannotReadTheCandidate_ThrowsAndTagsTheSpanUnreachable()
    {
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == OrchestrationTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Add
        };
        ActivitySource.AddActivityListener(listener);
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", HttpStatusCode.Unauthorized, string.Empty);

        var failure = await Assert.That(async () => await enricher.EnrichVersionAsync(
                MakeSource(credential: new AuthCredential("token", CredentialScheme.BearerToken)),
                "4.4.4",
                null,
                CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();

        await Assert.That(failure!.Message).Contains("credential");
        var endings = activities
            .Where(activity => activity.GetTagItem("version")?.ToString() == "4.4.4")
            .Select(activity => activity.GetTagItem("enrichment.miss")?.ToString());
        await Assert.That(endings).Contains("unreachable");
    }

    /// <summary>
    /// A forbidden candidate does not end the walk: a repository can hold a readable CHANGELOG.md next to
    /// a path this credential cannot see, and abandoning the rest would report "no changelog" for it.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_OneCandidateForbidden_StillReadsALaterOne()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/CHANGELOG.md", HttpStatusCode.Forbidden, string.Empty);
        handler.AddResponse("HISTORY.md", BuildChangelog("1.0.0", "- Initial release"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
    }
}
