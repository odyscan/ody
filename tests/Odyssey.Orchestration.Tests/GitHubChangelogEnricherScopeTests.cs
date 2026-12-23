using Odyssey.Abstractions.Scanner;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

/// <summary>Whether a changelog section is about the package alone or about every package in the repository.</summary>
public sealed class GitHubChangelogEnricherScopeTests
{
    private const string Blob = "https://github.com/owner/repo/blob/";
    private const string Folder = "HEAD/packages/cli/CHANGELOG.md";

    [Test]
    [Arguments("@org/cli", Folder)]
    [Arguments("@gitlab/ui", "main/packages/gitlab-ui/CHANGELOG.md")]
    [Arguments("OpenTelemetry.Api", "HEAD/src/OpenTelemetry.Api/CHANGELOG.md")]
    [Arguments("Azure.Storage.Blobs", "core-1.16.0/sdk/storage.blobs/CHANGELOG.md")]
    public async Task EnrichVersionAsync_FolderIsNamedAfterThePackage_IsAboutThePackageOnly(string package, string file)
    {
        var result = await Enrich(package, Blob + file, file, "**Note:** Version bump only for package cli");

        await Assert.That(result?.Scope).IsEqualTo(NotesScope.PackageOnly);
    }

    [Test]
    [Arguments("@org/cli", "HEAD/docs/CHANGELOG.md")]
    [Arguments("@org/cli", "HEAD/packages/cli/docs/CHANGELOG.md")]
    [Arguments("@org/cli", "feature/x/CHANGELOG.md")]
    [Arguments(null, Folder)]
    public async Task EnrichVersionAsync_FolderIsNotNamedAfterThePackage_IsNotKnown(string? package, string file)
    {
        var result = await Enrich(package, Blob + file, file, "- Fixed x");

        await Assert.That(result?.Scope).IsEqualTo(NotesScope.Unspecified);
    }

    [Test]
    [Arguments(Blob + "HEAD/ChangeLog.markdown.md", "ChangeLog.markdown.md")]
    [Arguments(RepoUrl, "CHANGELOG.md")]
    public async Task EnrichVersionAsync_RootFile_IsAboutTheWholeRepository(string source, string file)
    {
        var result = await Enrich("@org/cli", source, file, "- Fixed x");

        await Assert.That(result?.Scope).IsEqualTo(NotesScope.WholeRepository);
    }

    [Test]
    [Arguments("")]
    [Arguments("See the [release notes](https://github.com/owner/repo/releases/tag/v1.0.0).")]
    public async Task EnrichVersionAsync_FolderSectionThatOnlySaysWhereToLook_DoesNotCountAsThePackagesOwn(string content)
    {
        var result = await Enrich("@org/cli", Blob + Folder, Folder, content);

        await Assert.That(result?.Scope).IsEqualTo(NotesScope.Unspecified);
    }

    [Test]
    public async Task EnrichVersionAsync_FolderSectionReadAtItsTag_IsAboutThePackageOnly()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(Folder, BuildChangelog("2.0.0", "- Newer").Replace("0.9.0", "1.9.0", StringComparison.Ordinal));
        handler.AddResponse("v1.0.0/packages/cli/CHANGELOG.md", BuildChangelog("1.0.0", "- Dropped later"));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(url: Blob + Folder, packageId: "@org/cli"), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).Contains("Dropped later");
        await Assert.That(result?.Scope).IsEqualTo(NotesScope.PackageOnly);
    }

    private static Task<VersionEnrichment?> Enrich(string? package, string source, string file, string content)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(file, BuildChangelog("1.0.0", content));
        return enricher.EnrichVersionAsync(MakeSource(url: source, packageId: package), "1.0.0", null, CancellationToken.None);
    }
}
