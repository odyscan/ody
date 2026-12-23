namespace Odyssey.Abstractions.Tests;

public sealed class GitHubRepoTests
{
    [Test]
    [Arguments("https://github.com/dotnet/runtime")]
    [Arguments("https://github.com/dotnet/runtime/")]
    [Arguments("https://github.com/dotnet/runtime/tree/main")]
    [Arguments("https://github.com/dotnet/runtime.git")]
    [Arguments("http://github.com/dotnet/runtime")]
    [Arguments("git://github.com/dotnet/runtime.git")]
    [Arguments("git+https://github.com/dotnet/runtime.git")]
    [Arguments("git@github.com:dotnet/runtime.git")]
    [Arguments("git@github.com:dotnet/runtime")]
    [Arguments("git@github.com:dotnet/runtime/")]
    [Arguments("https://api.github.com/repos/dotnet/runtime/releases")]
    [Arguments("https://api.github.com/repos/dotnet/runtime")]
    [Arguments("https://raw.githubusercontent.com/dotnet/runtime/main/README.md")]
    [Arguments("dotnet/runtime")]
    [Arguments("dotnet/runtime/")]
    [Arguments("/dotnet/runtime")]
    [Arguments("dotnet/runtime.git")]
    public async Task Parse_ResolvesOwnerAndRepo(string url)
    {
        var result = GitHubRepo.Parse(url);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Owner).IsEqualTo("dotnet");
        await Assert.That(result.Name).IsEqualTo("runtime");
    }

    [Test]
    [Arguments("")]
    [Arguments("dotnet")]
    [Arguments("dotnet/runtime/extra")]
    [Arguments("https://")]
    [Arguments("https://example.com/dotnet/runtime")]
    [Arguments("https://gitlab.com/dotnet/runtime")]
    [Arguments("https://api.github.com/repos/dotnet")]
    [Arguments("https://github.com/dotnet")]
    [Arguments("https://github.com/topics/dotnet")]
    [Arguments("https://github.com/Marketplace/actions")]
    [Arguments("https://api.github.com/orgs/dotnet/runtime")]
    [Arguments("file:///dotnet/runtime")]
    [Arguments("/dotnet/runtime/extra")]
    public async Task Parse_ReturnsNull_WhenUrlDoesNotResolveToRepository(string url)
    {
        await Assert.That(GitHubRepo.Parse(url)).IsNull()
            .Because("unlike a bare \"/dotnet/runtime\", these give the same answer on every OS");
    }

    [Test]
    [Arguments("git+https://github.com/dotnet/runtime.git", "dotnet/runtime")]
    [Arguments("https://gitlab.com/dotnet/runtime", null)]
    public async Task FullName_IsOwnerSlashRepo_OrNullWhenNoGitHubRepository(string url, string? expected)
    {
        await Assert.That(GitHubRepo.Parse(url)?.FullName).IsEqualTo(expected);
    }

    [Test]
    [Arguments("../runtime")]
    [Arguments("dotnet/..")]
    [Arguments("./runtime")]
    [Arguments("dotnet/runtime?x=1")]
    [Arguments("dotnet/runtime#frag")]
    [Arguments("dotnet/run time")]
    [Arguments("dotnet/run%2fexploit")]
    public async Task Parse_ReturnsNull_WhenSegmentsAreUnsafe(string url)
    {
        await Assert.That(GitHubRepo.Parse(url)).IsNull();
    }

    [Test]
    [Arguments("dotnet/run\\exploit")]
    [Arguments("owner/x\\..\\..\\..\\victim")]
    [Arguments("x\\..\\..\\victim/repo")]
    [Arguments("dotnet/run\tning")]
    [Arguments("dotnet/run\nning")]
    public async Task Parse_ReturnsNull_WhenSegmentsContainASeparatorInDisguise(string url)
    {
        await Assert.That(GitHubRepo.Parse(url)).IsNull()
            .Because(".NET turns '\\' into '/' before removing dot segments, so one would rewrite a credentialed API path");
    }

    [Test]
    [Arguments("dotnet/runtime", "dotnet", "runtime")]
    [Arguments("My-Org/My_Repo.js", "My-Org", "My_Repo.js")]
    [Arguments("a/b", "a", "b")]
    [Arguments("0x/1.2.3", "0x", "1.2.3")]
    public async Task Parse_AcceptsOrdinaryOwnerAndRepositoryNames(
        string url, string expectedOwner, string expectedRepo)
    {
        var parsed = GitHubRepo.Parse(url);

        await Assert.That(parsed).IsNotNull();
        await Assert.That(parsed!.Owner).IsEqualTo(expectedOwner);
        await Assert.That(parsed.Name).IsEqualTo(expectedRepo);
    }

    [Test]
    [Arguments("owner/x\\..\\..\\..\\victim")]
    [Arguments("../victim")]
    [Arguments("owner/repo%2f..%2f..%2fvictim")]
    public async Task Parse_RejectsEverythingThatWouldRewriteTheApiPath(string url)
    {
        await Assert.That(GitHubRepo.Parse(url)).IsNull();
    }

    [Test]
    [Arguments("dotnet/runtime")]
    [Arguments("My-Org/My_Repo.js")]
    [Arguments("0x/1.2.3")]
    public async Task Parse_AcceptedValue_CannotRewriteTheApiPath(string url)
    {
        var parsed = GitHubRepo.Parse(url);
        await Assert.That(parsed).IsNotNull();

        var uri = new Uri($"https://api.github.com/repos/{parsed!.Owner}/{parsed.Name}/releases");

        await Assert.That(uri.AbsoluteUri).StartsWith("https://api.github.com/repos/");
        await Assert.That(uri.AbsoluteUri).EndsWith("/releases");
        await Assert.That(uri.Segments.Length).IsEqualTo(5);
    }

    [Test]
    public async Task Parse_KeepsDotsWithinRepositoryName()
    {
        var result = GitHubRepo.Parse("dotnet/aspnetcore.docs");

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Name).IsEqualTo("aspnetcore.docs");
    }

    [Test]
    public async Task FullNameUrlAndReleasesPageUrl_NameTheRepositorysPages()
    {
        var repo = new GitHubRepo("dotnet", "runtime");

        await Assert.That(repo.FullName).IsEqualTo("dotnet/runtime");
        await Assert.That(repo.Url).IsEqualTo("https://github.com/dotnet/runtime");
        await Assert.That(repo.ReleasesPageUrl).IsEqualTo("https://github.com/dotnet/runtime/releases");
    }

    [Test]
    public async Task RawContentUrl_BuildsTheRawHostForm()
    {
        await Assert.That(new GitHubRepo("dotnet", "runtime").RawContentUrl("HEAD/CHANGELOG.md"))
            .IsEqualTo("https://raw.githubusercontent.com/dotnet/runtime/HEAD/CHANGELOG.md");
    }

    [Test]
    public async Task BlobUrl_BuildsTheFilePageForm()
    {
        await Assert.That(new GitHubRepo("dotnet", "runtime").BlobUrl("HEAD/src/CHANGES"))
            .IsEqualTo("https://github.com/dotnet/runtime/blob/HEAD/src/CHANGES");
    }
}
