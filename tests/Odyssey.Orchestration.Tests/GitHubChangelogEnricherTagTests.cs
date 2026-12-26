using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherTagTests
{
    private const string DefaultBranch = "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md";

    private const string NewerOnly = "# Changelog\n\n## [2.0.0] - 2025-01-01\n- Newer change\n";

    private static IEnumerable<string> RequestedUrls(FakeHttpMessageHandler handler) =>
        handler.SentRequests.Select(r => r.RequestUri!.AbsoluteUri);

    private static string AtTag(string tag) => $"https://raw.githubusercontent.com/owner/repo/{tag}/CHANGELOG.md";

    [Test]
    public async Task EnrichVersionAsync_VersionNewerThanTheFile_DoesNotReadTheTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, "# Change Log\n\n# [3.1150.0](https://x)\n\n- Minor release\n\n## [3.731.1](https://x)\n\n- Patch\n");

        await enricher.EnrichVersionAsync(MakeSource(), "3.1150.0", null, CancellationToken.None);

        await Assert.That(RequestedUrls(handler)).IsEquivalentTo([DefaultBranch])
            .Because("aws-sdk's minor releases use headings this enricher cannot read, and are as unreadable at the tag");
    }

    [Test]
    public async Task EnrichVersionAsync_FileNamingNoVersion_DoesNotReadTheTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, HeaderlessChangelog);

        await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(RequestedUrls(handler)).IsEquivalentTo([DefaultBranch])
            .Because("headings this enricher cannot read would be as unreadable at every tag, and a big file would be fetched per version");
    }

    [Test]
    public async Task EnrichVersionAsync_VersionBetweenTwoSections_DoesNotReadTheTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, BuildChangelog("2.0.0", "- Newer change"));

        await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(RequestedUrls(handler)).IsEquivalentTo([DefaultBranch])
            .Because("a monorepo changelog skips versions that changed nothing in its package, and the tag would not have them either");
    }

    [Test]
    public async Task EnrichVersionAsync_VersionThatDoesNotParse_DoesNotReadTheTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, NewerOnly);

        await enricher.EnrichVersionAsync(MakeSource(), "nightly", null, CancellationToken.None);

        await Assert.That(RequestedUrls(handler)).IsEquivalentTo([DefaultBranch])
            .Because("a version that cannot be ranked is not known to be older than the file");
    }

    [Test]
    [Arguments("v1.0.0")]
    [Arguments("1.0.0")]
    public async Task EnrichVersionAsync_SectionOnlyAtTheTag_ReadsTheFileAtTheTag(string tag)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, NewerOnly);
        handler.AddResponse(AtTag(tag), BuildChangelog("1.0.0", "- Change dropped from the default branch"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result!.Text).Contains("Change dropped from the default branch")
            .Because($"the file at tag {tag} still has the section the default branch dropped");
        await Assert.That(result.Url).IsEqualTo(AtTag(tag));
    }

    [Test]
    public async Task EnrichVersionAsync_FirstTagSpellingWithoutTheSection_ReadsTheSecond()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, NewerOnly);
        handler.AddResponse(AtTag("v1.0.0"), NewerOnly);
        handler.AddResponse(AtTag("1.0.0"), BuildChangelog("1.0.0", "- Change at the bare tag"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result!.Url).IsEqualTo(AtTag("1.0.0"));
    }

    [Test]
    public async Task EnrichVersionAsync_TransientAnswerAtTheTag_IsAMiss()
    {
        var gaps = ReadGaps.Track();
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, NewerOnly);
        handler.AddResponse(AtTag("v1.0.0"), HttpStatusCode.TooManyRequests, string.Empty);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull()
            .Because("a rate-limited tag read must not fail the source, whose default-branch file still serves other versions");
        await Assert.That(gaps.Any).IsTrue();
    }

    [Test]
    public async Task EnrichVersionAsync_SectionOnTheDefaultBranch_DoesNotReadTheTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, BuildChangelog("1.0.0", "- Initial release"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result!.Url).IsEqualTo(DefaultBranch);
        await Assert.That(RequestedUrls(handler)).IsEquivalentTo([DefaultBranch]);
    }

    [Test]
    public async Task EnrichVersionAsync_SourceNamingAFile_ReadsThatPathAtTheTag()
    {
        var (enricher, handler) = CreateEnricher();
        const string atTag = "https://raw.githubusercontent.com/owner/repo/v1.0.0/packages/cli/CHANGELOG.md";
        handler.AddResponse(
            "https://raw.githubusercontent.com/owner/repo/HEAD/packages/cli/CHANGELOG.md", NewerOnly);
        handler.AddResponse(atTag, BuildChangelog("1.0.0", "- Per-package change"));
        var source = MakeSource(url: "https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md");

        var result = await enricher.EnrichVersionAsync(source, "v1.0.0", null, CancellationToken.None);

        await Assert.That(result!.Url).IsEqualTo(atTag);
    }

    [Test]
    public async Task EnrichVersionAsync_SourceOnAnotherBranch_DoesNotReadTheTag()
    {
        var (enricher, handler) = CreateEnricher();
        const string onBranch = "https://raw.githubusercontent.com/owner/repo/release/7.x/packages/cli/CHANGELOG.md";
        handler.AddResponse(onBranch, NewerOnly);
        var source = MakeSource(url: "https://github.com/owner/repo/blob/release/7.x/packages/cli/CHANGELOG.md");

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(RequestedUrls(handler)).IsEquivalentTo([onBranch])
            .Because("a branch name may hold a slash, so the file's path in the repository is not known");
    }

    [Test]
    public async Task EnrichVersionAsync_PackageFile_DoesNotReadTheTag()
    {
        var (enricher, handler) = CreateEnricher();
        const string packageFile = "https://cdn.jsdelivr.net/npm/pkg@1.0.0/CHANGELOG.md";
        handler.AddResponse(packageFile, NewerOnly);

        await enricher.EnrichVersionAsync(MakeSource(url: packageFile), "1.0.0", null, CancellationToken.None);

        await Assert.That(RequestedUrls(handler)).IsEquivalentTo([packageFile])
            .Because("a published package's file has no repository tags to read");
    }

    [Test]
    [Arguments("1.0.0/../../other")]
    [Arguments(".hidden")]
    public async Task EnrichVersionAsync_VersionThatIsNotOnePathSegment_DoesNotReadAtTheTag(string version)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, NewerOnly);

        await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        await Assert.That(RequestedUrls(handler)).IsEquivalentTo([DefaultBranch])
            .Because("the version comes from registry metadata and must not change the URL's path");
    }

    [Test]
    public async Task EnrichVersionAsync_NoSectionAtEitherTag_ReturnsNull()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(DefaultBranch, NewerOnly);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(RequestedUrls(handler)).IsEquivalentTo([DefaultBranch, AtTag("v1.0.0"), AtTag("1.0.0")]);
    }
}
