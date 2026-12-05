using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class ConfigFileProvenanceTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "odyssey-repo"));

    [Test]
    public async Task IsInsideRepository_ForAConfigAtTheRepositoryRoot_IsTrue()
    {
        await Assert.That(Path.Combine(Root, ".npmrc").IsInsideRepository(Root)).IsTrue();
    }

    [Test]
    public async Task IsInsideRepository_ForAConfigInANestedDirectory_IsTrue()
    {
        await Assert.That(Path.Combine(Root, "src", "app", ".npmrc").IsInsideRepository(Root)).IsTrue();
    }

    [Test]
    public async Task IsInsideRepository_ForAConfigInAnAncestorDirectory_IsFalse()
    {
        var ancestor = Path.Combine(Path.GetFullPath(Path.GetTempPath()), ".npmrc");

        await Assert.That(ancestor.IsInsideRepository(Root)).IsFalse();
    }

    [Test]
    public async Task IsInsideRepository_ForASiblingDirectoryWithTheSamePrefix_IsFalse()
    {
        var sibling = Path.Combine(Root + "-evil", ".npmrc");

        await Assert.That(sibling.IsInsideRepository(Root)).IsFalse()
            .Because("it starts with the root's text but is not under it, which a naive StartsWith gets wrong");
    }

    [Test]
    public async Task IsInsideRepository_ForTheRepositoryRootItself_IsTrue()
    {
        await Assert.That(Root.IsInsideRepository(Root)).IsTrue();
    }

    [Test]
    public async Task IsInsideRepository_IgnoresATrailingSeparatorOnTheRoot()
    {
        await Assert.That(Path.Combine(Root, ".npmrc").IsInsideRepository(Root + Path.DirectorySeparatorChar))
            .IsTrue();
    }

    [Test]
    public async Task IsInsideRepository_ForAnUnresolvablePath_IsTrueSoTheCallerFailsClosed()
    {
        await Assert.That("\0".IsInsideRepository(Root)).IsTrue();
    }

    [Test]
    public async Task IsInsideRepository_ForAnEmptyRepositoryRoot_IsTrueSoTheCallerFailsClosed()
    {
        await Assert.That(Path.Combine(Root, ".npmrc").IsInsideRepository(string.Empty)).IsTrue()
            .Because("resolving empty against the working directory would make every config trusted");
    }

    [Test]
    public async Task IsInsideRepository_ForARelativePathUnderARelativeRoot_IsTrue()
    {
        await Assert.That("src/.npmrc".IsInsideRepository(".")).IsTrue();
    }

    [Test]
    public async Task IsInsideRepository_MatchesCaseInsensitivelyOnEveryPlatform()
    {
        var config = Path.Combine(Root.ToUpperInvariant(), ".npmrc");

        await Assert.That(config.IsInsideRepository(Root)).IsTrue()
            .Because("ignoring case errs toward \"inside\", the untrusted side; ordinal would look like a Linux fix but open the trusted side");
    }
}
