using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherSourceAndVersionTests
{
    [Test]
    public async Task EnrichVersionAsync_NonGitHubSource_ReturnsNull()
    {
        var (enricher, _) = CreateEnricher();
        var source = MakeSource(type: ScanSourceType.NuGet);

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_ShorthandOwnerRepoSource_FindsTheChangelog()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));

        var result = await enricher.EnrichVersionAsync(MakeSource(url: "owner/repo"), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).Contains("Initial release")
            .Because("GitHubRepo.Parse reads the shorthand, but it is no absolute URL, so it names no file of its own");
    }

    [Test]
    public async Task EnrichVersionAsync_GitHubReleasesSource_IsSupported()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));
        var source = MakeSource(type: ScanSourceType.GitHubReleases);

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
    }

    [Test]
    [Arguments(ScanSourceType.Changelog)]
    [Arguments(ScanSourceType.GitHubReleases)]
    public async Task EnrichVersionAsync_GitHubSourceType_IsSupported(ScanSourceType type)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));
        var source = MakeSource(type: type);

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
    }

    [Test]
    public async Task EnrichVersionAsync_InvalidGitHubUrl_ReturnsNull()
    {
        var (enricher, _) = CreateEnricher();
        var source = MakeSource(url: "not-a-url");

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_NonGitHubHostUrl_ReturnsNull()
    {
        var (enricher, _) = CreateEnricher();
        var source = MakeSource(url: "https://gitlab.com/owner/repo");

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_ChangelogFound_ReturnsVersionEnrichment()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.2.3", "- Added feature X\n- Fixed bug Y"));
        var source = MakeSource();

        var result = await enricher.EnrichVersionAsync(source, "1.2.3", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.SourceType.Word).IsEqualTo("changelog");
        await Assert.That(result.Kind).IsEqualTo(EnrichmentKind.ChangelogSection);
        await Assert.That(result.Text).Contains("Added feature X");
        await Assert.That(result.Text).Contains("Fixed bug Y");
        await Assert.That(result.Url).IsNotNull();
        await Assert.That(result.Url).Contains("raw.githubusercontent.com");
    }

    [Test]
    public async Task EnrichVersionAsync_VersionNotInChangelog_ReturnsNull()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("2.0.0", "- Breaking changes"));
        var source = MakeSource();

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_AllHttpAttemptsFail_ReturnsNull()
    {
        var (enricher, _) = CreateEnricher();
        var source = MakeSource();

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_BearerCredentialApplied_SetsAuthorizationHeader()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));
        var credential = new AuthCredential("my-token", CredentialScheme.BearerToken);
        var source = MakeSource(credential: credential);

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        var sentRequest = handler.SentRequests.FirstOrDefault(r => r.RequestUri!.ToString().Contains("CHANGELOG"));
        await Assert.That(sentRequest).IsNotNull();
        await Assert.That(sentRequest!.Headers.Authorization).IsNotNull();
        await Assert.That(sentRequest.Headers.Authorization!.Scheme).IsEqualTo("Bearer");
        await Assert.That(sentRequest.Headers.Authorization.Parameter).IsEqualTo("my-token");
    }

    [Test]
    public async Task EnrichVersionAsync_NoCredential_NoAuthorizationHeader()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));
        var source = MakeSource(credential: AuthCredential.None);

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        var sentRequest = handler.SentRequests.FirstOrDefault();
        await Assert.That(sentRequest).IsNotNull();
        await Assert.That(sentRequest!.Headers.Authorization).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_VersionWithVPrefix_NormalizedForMatching()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));
        var source = MakeSource();

        var result = await enricher.EnrichVersionAsync(source, "v1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
    }

    [Test]
    [Arguments("## [1.2.3] - 2024-01-01\n- Change A")]
    [Arguments("## 1.2.3\n- Change A")]
    [Arguments("## v1.2.3\n- Change A")]
    [Arguments("### 1.2.3\n- Change A")]
    [Arguments("## 1.2.3 (2024-01-01)\n- Change A")]
    [Arguments("## [1.2.3]\n- Change A")]
    [Arguments("## v1.2.3 (2026-01-01)\n- Change A")]
    public async Task EnrichVersionAsync_MultipleChangelogFormats_ExtractsSection(string changelogContent)
    {
        await AssertExtractsChangeA(changelogContent);
    }

    [Test]
    [Arguments("## 1.2.3: Highlights\n- Change A")]
    [Arguments("## 1.2.3(2024-01-01)\n- Change A")]
    [Arguments("## 1.2.3, 2024-01-01\n- Change A")]
    public async Task EnrichVersionAsync_PunctuationTouchingTheVersion_EndsTheCaptureBeforeIt(string changelogContent)
    {
        await AssertExtractsChangeA(changelogContent);
    }

    private static async Task AssertExtractsChangeA(string changelogContent)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", changelogContent);
        var source = MakeSource();

        var result = await enricher.EnrichVersionAsync(source, "1.2.3", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).Contains("Change A");
    }
}
