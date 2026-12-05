using Odyssey.Abstractions.Scanner;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherSourceFileTests
{
    /// <summary>
    /// A monorepo keeps one changelog per package, so a source that names the file is read at that ref
    /// and path, and only there.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_SourceNamingAFile_ReadsOnlyThatFile()
    {
        var (enricher, handler) = CreateEnricher();
        const string raw = "https://raw.githubusercontent.com/owner/repo/core-1.0.0/src/Pkg/CHANGELOG.md";
        handler.AddResponse(raw, BuildChangelog("1.0.0", "- Per-package change"));
        var source = MakeSource(type: ScanSourceType.Changelog, url: "https://github.com/owner/repo/blob/core-1.0.0/src/Pkg/CHANGELOG.md");

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result!.Text).Contains("Per-package change");
        await Assert.That(result.Url).IsEqualTo(raw);
        await Assert.That(handler.SentRequests.Select(r => r.RequestUri!.AbsoluteUri)).IsEquivalentTo([raw]);
    }

    [Test]
    public async Task EnrichVersionAsync_SourceNamingAMissingFile_ReportsThatFileWithoutSearchingTheRoot()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        const string raw = "https://raw.githubusercontent.com/owner/repo/core-1.0.0/src/Pkg/CHANGELOG.md";
        var source = MakeSource(type: ScanSourceType.Changelog, url: "https://github.com/owner/repo/blob/core-1.0.0/src/Pkg/CHANGELOG.md");

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests.Select(r => r.RequestUri!.AbsoluteUri)).IsEquivalentTo([raw]);
        await Assert.That(logger.Warnings.Any(w => w.Contains(raw) && !w.Contains("any path"))).IsTrue();
    }

    [Test]
    [Arguments("CHANGES")]
    [Arguments("history")]
    [Arguments("Changelog.txt")]
    public async Task EnrichVersionAsync_SourceNamingAChangelogWithoutMdExtension_ReadsOnlyThatFile(string file)
    {
        var (enricher, handler) = CreateEnricher();
        var raw = $"https://raw.githubusercontent.com/owner/repo/HEAD/packages/cli/{file}";
        handler.AddResponse(raw, BuildChangelog("1.0.0", "- Per-package change"));
        var source = MakeSource(type: ScanSourceType.Changelog, url: $"https://github.com/owner/repo/blob/HEAD/packages/cli/{file}");

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result!.Text).Contains("Per-package change")
            .Because("the prober finds a monorepo package's changelog under any of the changelog names, not only .md");
        await Assert.That(handler.SentRequests.Select(r => r.RequestUri!.AbsoluteUri)).IsEquivalentTo([raw]);
    }

    [Test]
    public async Task EnrichVersionAsync_TwoFilesInOneRepository_AreCachedApart()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("https://raw.githubusercontent.com/owner/repo/v1/a/CHANGELOG.md", BuildChangelog("1.0.0", "- Change in A"));
        handler.AddResponse("https://raw.githubusercontent.com/owner/repo/v1/b/CHANGELOG.md", BuildChangelog("1.0.0", "- Change in B"));

        var a = await enricher.EnrichVersionAsync(
            MakeSource(type: ScanSourceType.Changelog, url: "https://github.com/owner/repo/blob/v1/a/CHANGELOG.md"), "1.0.0", null, CancellationToken.None);
        var b = await enricher.EnrichVersionAsync(
            MakeSource(type: ScanSourceType.Changelog, url: "https://github.com/owner/repo/blob/v1/b/CHANGELOG.md"), "1.0.0", null, CancellationToken.None);

        await Assert.That(a!.Text).Contains("Change in A");
        await Assert.That(b!.Text).Contains("Change in B")
            .Because("the cache key carries the named file, so two packages' changelogs in one monorepo are not mixed up");
    }

    [Test]
    public async Task EnrichVersionAsync_SourceNamingAFileThatIsNotAChangelog_SearchesTheRepositoryInstead()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));
        var source = MakeSource(url: "https://github.com/owner/repo/blob/main/src/index.ts");

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).Contains("Initial release");
        await Assert.That(handler.SentRequests.Select(r => r.RequestUri!.AbsoluteUri))
            .DoesNotContain(url => url.Contains("index.ts"));
    }
}
