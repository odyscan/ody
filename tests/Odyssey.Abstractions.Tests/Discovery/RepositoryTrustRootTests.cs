using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class RepositoryTrustRootTests
{
    private static readonly string Checkout =
        Path.GetFullPath(Path.Combine(Path.GetTempPath(), "odyssey-trustroot"));

    private static readonly string Nested = Path.Combine(Checkout, "src", "app");

    /// <summary>The walk only reads path text, so no directory has to exist.</summary>
    private static Func<string, bool> MarkersAt(params string[] directories) =>
        path => directories.Any(directory =>
            string.Equals(path, Path.Combine(directory, ".git"), StringComparison.OrdinalIgnoreCase));

    [Test]
    public async Task Resolve_FromANestedScanPath_AnchorsOnTheEnclosingCheckout()
    {
        var resolved = RepositoryTrustRoot.Resolve(Nested, MarkersAt(Checkout));

        await Assert.That(resolved.Root).IsEqualTo(Checkout);
        await Assert.That(resolved.IsAnchored).IsTrue();
    }

    [Test]
    public async Task Resolve_InANestedCheckout_AnchorsOnTheOutermostOne()
    {
        var submodule = Path.Combine(Checkout, "vendor", "sub");

        var resolved = RepositoryTrustRoot.Resolve(
            Path.Combine(submodule, "src"), MarkersAt(Checkout, submodule));

        await Assert.That(resolved.Root).IsEqualTo(Checkout)
            .Because("stopping at the submodule's marker would put the superproject's config on the trusted side");
    }

    [Test]
    public async Task Resolve_AtTheCheckoutRootItself_AnchorsOnThatRoot()
    {
        var resolved = RepositoryTrustRoot.Resolve(Checkout, MarkersAt(Checkout));

        await Assert.That(resolved.Root).IsEqualTo(Checkout);
    }

    /// <summary>A linked worktree or submodule writes .git as a file.</summary>
    [Test]
    public async Task Resolve_WhenTheMarkerIsAFile_AnchorsOnThatCheckout()
    {
        var checkout = Path.Combine(Path.GetTempPath(), "odyssey-trustroot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(checkout, "src"));
        await File.WriteAllTextAsync(Path.Combine(checkout, ".git"), "gitdir: ../.git/worktrees/x");

        try
        {
            var resolved = RepositoryTrustRoot.Resolve(Path.Combine(checkout, "src"));

            await Assert.That(resolved.Root).IsEqualTo(Path.GetFullPath(checkout));
            await Assert.That(resolved.IsAnchored).IsTrue();
        }
        finally
        {
            Directory.Delete(checkout, recursive: true);
        }
    }

    [Test]
    public async Task Resolve_WithNoMarkerAnywhere_IsUnanchored()
    {
        var resolved = RepositoryTrustRoot.Resolve(Nested, markerExists: _ => false);

        await Assert.That(resolved.Root).IsEqualTo(Nested);
        await Assert.That(resolved.IsAnchored).IsFalse();
    }

    [Test]
    public async Task IsRepositoryOwned_WithoutAnAnchor_ClaimsEveryWalkedConfig()
    {
        var unanchored = RepositoryTrustRoot.Resolve(Nested, markerExists: _ => false);

        var ancestorConfig = Path.Combine(Checkout, ".npmrc");

        await Assert.That(unanchored.IsRepositoryOwned(ancestorConfig, fromUserConfigLayer: false)).IsTrue()
            .Because("an unpacked archive's parent folder is as much the attacker's as the archive");
    }

    [Test]
    public async Task IsRepositoryOwned_WithoutAnAnchor_StillTrustsTheUserConfigLayer()
    {
        var unanchored = RepositoryTrustRoot.Resolve(Nested, markerExists: _ => false);

        var userConfig = Path.Combine(Checkout, ".npmrc");

        await Assert.That(unanchored.IsRepositoryOwned(userConfig, fromUserConfigLayer: true)).IsFalse();
    }

    [Test]
    public async Task IsRepositoryOwned_WhenAnchored_LeavesAnAncestorConfigTheUsers()
    {
        var anchored = RepositoryTrustRoot.Resolve(Nested, MarkersAt(Checkout));

        var aboveTheCheckout = Path.Combine(Path.GetDirectoryName(Checkout)!, ".npmrc");
        var insideTheCheckout = Path.Combine(Checkout, ".npmrc");

        await Assert.That(anchored.IsRepositoryOwned(aboveTheCheckout, fromUserConfigLayer: false)).IsFalse();
        await Assert.That(anchored.IsRepositoryOwned(insideTheCheckout, fromUserConfigLayer: false)).IsTrue();
    }

    [Test]
    public async Task AnchoredAt_WithAnEmptyRoot_Throws()
    {
        await Assert.That(() => RepositoryTrustRoot.AnchoredAt(string.Empty)).Throws<ArgumentException>();
    }
}
