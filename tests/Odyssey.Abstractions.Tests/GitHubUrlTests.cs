namespace Odyssey.Abstractions.Tests;

public sealed class GitHubUrlTests
{
    [Test]
    [Arguments("https://github.com/dotnet/runtime/blob/main/CHANGELOG.md", "https://raw.githubusercontent.com/dotnet/runtime/main/CHANGELOG.md")]
    [Arguments("https://github.com/dotnet/runtime/BLOB/v1.0/docs/notes/CHANGELOG.md", "https://raw.githubusercontent.com/dotnet/runtime/v1.0/docs/notes/CHANGELOG.md")]
    [Arguments("https://github.com/dotnet/runtime/raw/main/CHANGELOG.md", "https://raw.githubusercontent.com/dotnet/runtime/main/CHANGELOG.md")]
    [Arguments("https://github.com/dotnet/runtime/releases/download/v1.0/notes.md", "https://github.com/dotnet/runtime/releases/download/v1.0/notes.md")]
    [Arguments("https://example.com/dotnet/runtime/blob/main/CHANGELOG.md", "https://example.com/dotnet/runtime/blob/main/CHANGELOG.md")]
    public async Task ToGitHubFileUrl_ReturnsTheUrlThatServesTheFile(string url, string expected)
    {
        await Assert.That(new Uri(url).ToGitHubFileUrl()).IsEqualTo(expected);
    }

    [Test]
    [Arguments("https://github.com/dotnet/runtime")]
    [Arguments("https://github.com/dotnet/runtime/releases")]
    [Arguments("https://github.com/dotnet/runtime/releases/tag/v1.0")]
    [Arguments("https://github.com/dotnet/runtime/tree/main/docs")]
    [Arguments("https://github.com/dotnet/runtime/blob/main")]
    [Arguments("https://github.com/dotnet/run%2fexploit/blob/main/CHANGELOG.md")]
    public async Task ToGitHubFileUrl_ReturnsNull_ForAGitHubPage(string url)
    {
        await Assert.That(new Uri(url).ToGitHubFileUrl()).IsNull();
    }

    [Test]
    [Arguments("https://github.com/dotnet/runtime/blob/main/../../victim/repo/CHANGELOG.md")]
    [Arguments("https://github.com/dotnet/runtime/blob/main/%2e%2e/%2e%2e/victim/repo/CHANGELOG.md")]
    [Arguments("https://github.com/dotnet/runtime/blob/main\\..\\..\\victim\\repo/CHANGELOG.md")]
    [Arguments("https://github.com/dotnet/runtime/blob/main/docs/..%2f..%2f..%2fvictim/CHANGELOG.md")]
    public async Task ToGitHubFileUrl_NeverLeavesTheRepository(string url)
    {
        var fileUrl = new Uri(url).ToGitHubFileUrl();

        if (fileUrl is not null)
        {
            await Assert.That(fileUrl).StartsWith("https://raw.githubusercontent.com/dotnet/runtime/")
            .Because("a changelog source may carry a credential, so its path must not climb out of the repository");
            await Assert.That(new Uri(fileUrl).AbsolutePath.Split('/')).DoesNotContain("..");
        }
    }

    [Test]
    [Arguments("packages/cli")]
    [Arguments("./packages/cli")]
    [Arguments("packages/cli/")]
    [Arguments("./packages/cli/")]
    public async Task FolderUrl_BuildsTheTreeHeadForm(string folder)
    {
        await Assert.That(GitHubUrl.FolderUrl("git+https://github.com/changesets/changesets.git", folder))
            .IsEqualTo("https://github.com/changesets/changesets/tree/HEAD/packages/cli")
            .Because("npm writes the same folder several ways");
    }

    [Test]
    [Arguments("https://gitlab.com/owner/repo", "packages/cli")]
    [Arguments("https://github.com/owner/repo", "")]
    [Arguments("https://github.com/owner/repo", ".")]
    [Arguments("https://github.com/owner/repo", "./")]
    [Arguments("https://github.com/owner/repo", "../other")]
    [Arguments("https://github.com/owner/repo", "/packages/cli")]
    [Arguments("https://github.com/owner/repo", "packages//cli")]
    [Arguments("https://github.com/owner/repo", "packages%2F..%2Fother")]
    [Arguments("https://github.com/owner/repo", "packages\\cli")]
    public async Task FolderUrl_ReturnsNull_ForAFolderOutsideTheRepository(string repositoryUrl, string folder)
    {
        await Assert.That(GitHubUrl.FolderUrl(repositoryUrl, folder)).IsNull();
    }

    [Test]
    [Arguments("https://github.com/owner/repo/tree/HEAD/packages/cli")]
    [Arguments("https://github.com/owner/repo/tree/HEAD/packages/cli#readme")]
    public async Task TreeFolder_ReturnsTheFolderOfATreeHeadUrl(string url)
    {
        await Assert.That(GitHubUrl.TreeFolder(url)).IsEqualTo("packages/cli");
    }

    [Test]
    [Arguments("https://github.com/owner/repo/tree/main/packages/cli")]
    [Arguments("https://github.com/owner/repo/tree/release/v1/packages/cli")]
    [Arguments("https://github.com/owner/repo/tree/HEAD")]
    [Arguments("https://github.com/owner/repo/blob/HEAD/packages/cli")]
    [Arguments("https://github.com/owner/repo")]
    [Arguments("https://gitlab.com/owner/repo/tree/HEAD/packages/cli")]
    [Arguments("https://github.com/owner/repo/tree/HEAD/packages%2F..%2Fother")]
    [Arguments("not a url")]
    public async Task TreeFolder_ReturnsEmpty_ForAnyOtherUrl(string url)
    {
        await Assert.That(GitHubUrl.TreeFolder(url)).IsEmpty()
            .Because("the prober reads folders at HEAD, so another ref would read the wrong branch");
    }

    private const string OpenTelemetryNotes =
        "For highlights and announcements see: https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.16.0/RELEASENOTES.md.\n"
        + "For detailed changes see: https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.16.0/src/OpenTelemetry.Extensions.Hosting/CHANGELOG.md.";

    [Test]
    public async Task FindLinkedChangelog_PrefersTheChangelogLink()
    {
        await Assert.That(GitHubUrl.FindLinkedChangelog(OpenTelemetryNotes)).IsEqualTo(
            "https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.16.0/src/OpenTelemetry.Extensions.Hosting/CHANGELOG.md");
    }

    [Test]
    public async Task FindLinkedChangelog_WithoutAChangelogLink_TakesTheFirstMarkdownLink()
    {
        const string notes = "See (https://github.com/o/r/blob/v2/docs/RELEASENOTES.md) and https://github.com/o/r/blob/v2/NEWS.md";

        await Assert.That(GitHubUrl.FindLinkedChangelog(notes)).IsEqualTo("https://github.com/o/r/blob/v2/docs/RELEASENOTES.md");
    }

    [Test]
    [Arguments("No links here.")]
    [Arguments("https://github.com/o/r/blob/main/src/Program.cs")]
    [Arguments("https://gitlab.com/o/r/-/blob/main/CHANGELOG.md")]
    [Arguments("https://github.com/o/r/tree/main/CHANGELOG.md")]
    [Arguments("https://github.com/o/r\\..\\x/blob/main/CHANGELOG.md")]
    [Arguments("https://user:secret@github.com/o/r/blob/main/CHANGELOG.md")]
    [Arguments("https://github.com/o/r/blob/main/CHANGELOG.mdx")]
    [Arguments("https://github.com/o/r/blob/main/CHANGELOG.md5")]
    [Arguments("https://github.com/o/r/blob/main/CHANGELOG.md/raw")]
    public async Task FindLinkedChangelog_ReturnsEmpty_WithoutAGitHubMarkdownFileLink(string notes)
    {
        await Assert.That(GitHubUrl.FindLinkedChangelog(notes)).IsEmpty();
    }

    [Test]
    [Arguments("https://api.github.com/repos/o/r/releases", "https://github.com/o/r/releases")]
    [Arguments("https://raw.githubusercontent.com/o/r/HEAD/docs/CHANGELOG.md", "https://github.com/o/r/blob/HEAD/docs/CHANGELOG.md")]
    [Arguments("https://github.com/o/r/blob/HEAD/api/CHANGELOG.md", "https://github.com/o/r/blob/HEAD/api/CHANGELOG.md")]
    [Arguments("https://example.test/changelog", "https://example.test/changelog")]
    [Arguments("not a link", "not a link")]
    public async Task SourcePage_IsThePageAPersonOpens(string url, string expected)
    {
        await Assert.That(GitHubUrl.SourcePage(url)).IsEqualTo(expected);
    }

    [Test]
    public async Task FindLinkedChangelog_IgnoresALinkPastTheUrlLengthCap()
    {
        var notes = $"https://github.com/o/r/blob/main/{new string('a', 2100)}/CHANGELOG.md";

        await Assert.That(GitHubUrl.FindLinkedChangelog(notes)).IsEmpty();
    }
}
