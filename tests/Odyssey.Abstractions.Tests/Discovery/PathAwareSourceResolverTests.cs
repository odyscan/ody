namespace Odyssey.Abstractions.Discovery.Tests;

public sealed class PathAwareSourceResolverTests
{
    private const string Default = "https://registry.npmjs.org";
    private const string Private = "https://npm.acme.internal";

    private static bool IsDefault(string url) => string.Equals(url, Default, StringComparison.OrdinalIgnoreCase);

    /// <summary>Routes to the private feed only under packages/web, on any OS path separator.</summary>
    private static string ResolveWebPrivate(string directory, string identifier) =>
        directory.Replace('\\', '/').Contains("packages/web") ? Private : Default;

    [Test]
    public async Task Build_OccurrenceInNestedWorkspace_ResolvesToWorkspacePrivateFeed()
    {
        var resolve = PathAwareSourceResolver.Build("/repo", Default, IsDefault, ResolveWebPrivate);

        var url = resolve("@acme/widget", ["packages/web/package.json"]);

        await Assert.That(url).IsEqualTo(Private);
    }

    [Test]
    public async Task Build_OccurrencesSplitAcrossDefaultAndPrivate_NonDefaultWins()
    {
        var resolve = PathAwareSourceResolver.Build("/repo", Default, IsDefault, ResolveWebPrivate);

        var url = resolve("@acme/widget", ["package.json", "packages/web/package.json"]);

        await Assert.That(url).IsEqualTo(Private);
    }

    [Test]
    public async Task Build_AllOccurrencesResolveToDefault_ReturnsDefault()
    {
        var resolve = PathAwareSourceResolver.Build("/repo", Default, IsDefault, (_, _) => Default);

        var url = resolve("lodash", ["package.json", "packages/api/package.json"]);

        await Assert.That(url).IsEqualTo(Default);
    }

    [Test]
    public async Task Build_NoManifestPaths_ResolvesAtScanRoot()
    {
        string? seenDirectory = null;
        var resolve = PathAwareSourceResolver.Build("/repo", Default, IsDefault, (directory, _) =>
        {
            seenDirectory = directory;
            return Default;
        });

        var url = resolve("lodash", []);

        await Assert.That(url).IsEqualTo(Default);
        await Assert.That(seenDirectory).IsEqualTo("/repo");
    }
}
