using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;
using TUnit.Assertions.Enums;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class CredentialConfigWalkTests
{
    private const string Repo = "repo";

    private static readonly string[] FileNames = [".npmrc"];

    private static CredentialConfigWalk<IReadOnlyList<CredentialConfigFile>> CreateWalk(FakeFileSystem fileSystem) =>
        new(fileSystem, FileNames, () => fileSystem.ExistingPathsUnder("home", FileNames), files => files, NullLogger.Instance);

    [Test]
    public async Task Collect_TagsEachFileByProvenance_NearestFirstThenTheUserLayer()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/src/.npmrc"] = "nested",
            [".npmrc"] = "ancestor",
            ["home/.npmrc"] = "user",
        });

        var files = CreateWalk(fileSystem).Collect("repo/src", RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(files.Select(file => (file.Content, file.RepositoryOwned)))
            .IsEquivalentTo([("nested", true), ("ancestor", false), ("user", false)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Collect_WithNoCheckoutToAnchorOn_TrustsOnlyTheUserLayer()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string>
        {
            [".npmrc"] = "ancestor",
            ["home/.npmrc"] = "user",
        });
        var unanchored = RepositoryTrustRoot.Resolve(Repo, markerExists: _ => false);

        var files = CreateWalk(fileSystem).Collect(Repo, unanchored);

        await Assert.That(files.Select(file => (file.Content, file.RepositoryOwned)))
            .IsEquivalentTo([("ancestor", true), ("user", false)], CollectionOrdering.Matching)
            .Because("a tree under no checkout fails closed, so an ancestor config counts as the repository's");
    }

    [Test]
    public async Task Collect_SkipsAnUnreadableFile_AndKeepsTheRest()
    {
        var fileSystem = new FakeFileSystem(
            new Dictionary<string, string> { ["repo/.npmrc"] = "denied", [".npmrc"] = "ancestor" },
            unreadable: new HashSet<string> { "repo/.npmrc" });

        var files = CreateWalk(fileSystem).Collect(Repo, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(files.Select(file => file.Content)).IsEquivalentTo(["ancestor"]);
    }

    [Test]
    public async Task Collect_ForTheSameStartAndBoundary_ReadsTheFilesOnce()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string> { ["repo/.npmrc"] = "x" });
        var walk = CreateWalk(fileSystem);

        walk.Collect(Repo, RepositoryTrustRoot.AnchoredAt(Repo));
        walk.Collect(Repo, RepositoryTrustRoot.AnchoredAt(Repo));

        await Assert.That(fileSystem.Reads).IsEqualTo(1);
    }

    [Test]
    public async Task Collect_FromADifferentStartDirectory_DoesNotReuseTheFirstDirectorysFiles()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/a/.npmrc"] = "a",
            ["repo/b/.npmrc"] = "b",
        });
        var walk = CreateWalk(fileSystem);
        var trustRoot = RepositoryTrustRoot.AnchoredAt(Repo);

        var fromA = walk.Collect("repo/a", trustRoot);
        var fromB = walk.Collect("repo/b", trustRoot);

        await Assert.That(fromA.Select(file => file.Content)).IsEquivalentTo(["a"]);
        await Assert.That(fromB.Select(file => file.Content)).IsEquivalentTo(["b"]);
    }

    [Test]
    public async Task Collect_WhenTheBuildThrows_RetriesOnTheNextCall()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string> { ["repo/.npmrc"] = "x" });
        var attempts = 0;
        var walk = new CredentialConfigWalk<int>(
            fileSystem,
            FileNames,
            () => [],
            _ => ++attempts == 1 ? throw new InvalidOperationException("first build fails") : attempts, NullLogger.Instance);
        var trustRoot = RepositoryTrustRoot.AnchoredAt(Repo);

        await Assert.That(() => walk.Collect(Repo, trustRoot)).Throws<InvalidOperationException>();

        await Assert.That(walk.Collect(Repo, trustRoot)).IsEqualTo(2);
    }

    [Test]
    public async Task Constructor_WithoutABuildStep_Throws()
    {
        await Assert.That(() => new CredentialConfigWalk<int>(new FakeFileSystem(new Dictionary<string, string>()), FileNames, () => [], null!, NullLogger.Instance))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Collect_WithoutATrustRoot_Throws()
    {
        var walk = CreateWalk(new FakeFileSystem(new Dictionary<string, string>()));

        await Assert.That(() => walk.Collect(Repo, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ToString_LeavesTheFileContentOut()
    {
        var file = new CredentialConfigFile("repo/.npmrc", "_authToken=secret", RepositoryOwned: true);

        await Assert.That(file.ToString()).DoesNotContain("secret");
    }
}
