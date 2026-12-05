using Odyssey.Abstractions.Discovery;
using Odyssey.Orchestration.Scanning.GitHubTokens;

namespace Odyssey.Orchestration.Tests.Scanning.GitHubTokens;

public sealed class GhCliTokenTests
{
    private const string OsIndependentFileName = "gh";
    private static readonly string ScannedRepository = Absolute("repo");

    [Test]
    public async Task ResolveAll_ExecutableOnThePath_ReturnsTheAbsolutePath()
    {
        var expected = Path.Combine(Absolute("usr", "bin"), OsIndependentFileName);

        var resolved = Resolve(Exists(expected), Absolute("usr", "bin"));

        await Assert.That(resolved).IsEqualTo(expected);
    }

    [Test]
    public async Task ResolveAll_FirstEntryWithoutIt_TakesTheNextOne()
    {
        var expected = Path.Combine(Absolute("usr", "bin"), OsIndependentFileName);

        var resolved = Resolve(Exists(expected), Absolute("empty"), Absolute("usr", "bin"));

        await Assert.That(resolved).IsEqualTo(expected);
    }

    [Test]
    [Arguments(".")]
    [Arguments("tools")]
    [Arguments("../tools")]
    public async Task ResolveAll_RelativeEntry_IsRefused(string entry)
    {
        var resolved = Resolve(_ => true, entry);

        await Assert.That(resolved).IsNull()
            .Because("a scanned repository must not choose what runs, so a gh it ships is never the one run");
    }

    [Test]
    public async Task ResolveAll_EntryIsTheScannedRepository_IsRefused()
    {
        var resolved = Resolve(_ => true, ScannedRepository);

        await Assert.That(resolved).IsNull();
    }

    [Test]
    [Arguments("tools")]
    [Arguments("node_modules", ".bin")]
    public async Task ResolveAll_EntryInsideTheScannedRepository_IsRefused(params string[] segments)
    {
        var inside = Path.Combine([ScannedRepository, .. segments]);

        var resolved = Resolve(_ => true, inside);

        await Assert.That(resolved).IsNull()
            .Because("the boundary is the whole checkout: <repo>/tools belongs to the repository as much as its root");
    }

    [Test]
    public async Task ResolveAll_RefusedEntryDoesNotHideALaterOne()
    {
        var expected = Path.Combine(Absolute("usr", "bin"), OsIndependentFileName);

        var resolved = Resolve(_ => true, Path.Combine(ScannedRepository, "tools"), Absolute("usr", "bin"));

        await Assert.That(resolved).IsEqualTo(expected);
    }

    [Test]
    public async Task ResolveAll_EntrySharingTheRepositoryNamePrefix_IsKept()
    {
        var sibling = Absolute("repo-tools");
        var expected = Path.Combine(sibling, OsIndependentFileName);

        var resolved = Resolve(Exists(expected), sibling);

        await Assert.That(resolved).IsEqualTo(expected);
    }

    [Test]
    public async Task ResolveAll_NoScannedRepository_StillRefusesTheCurrentDirectory()
    {
        var inside = Path.Combine(Environment.CurrentDirectory, "tools");

        var resolved = GhCliToken
            .ResolveAll(inside, scannedRepository: null, _ => true, OsIndependentFileName)
            .FirstOrDefault();

        await Assert.That(resolved).IsNull();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task ResolveAll_NoSearchPath_IsEmpty(string? searchPath)
    {
        var resolved = GhCliToken
            .ResolveAll(searchPath, Scanned(), _ => true, OsIndependentFileName)
            .FirstOrDefault();

        await Assert.That(resolved).IsNull();
    }

    [Test]
    public async Task ResolveAll_NowhereOnThePath_IsEmpty()
    {
        var resolved = Resolve(_ => false, Absolute("usr", "bin"), Absolute("usr", "local", "bin"));

        await Assert.That(resolved).IsNull();
    }

    [Test]
    public async Task ResolveAll_BlankAndUnparsableEntries_AreSkippedWithoutThrowing()
    {
        var expected = Path.Combine(Absolute("usr", "bin"), OsIndependentFileName);

        var unparsableButRooted = Absolute("a") + '\0' + "b";

        var resolved = Resolve(Exists(expected), "", "  ", unparsableButRooted, Absolute("usr", "bin"));

        await Assert.That(resolved).IsEqualTo(expected);
    }

    [Test]
    public async Task ResolveAll_QuotedEntry_IsStillSearched()
    {
        var directory = Absolute("Program Files", "GitHub CLI");
        var expected = Path.Combine(directory, OsIndependentFileName);

        var resolved = Resolve(Exists(expected), $"\"{directory}\"");

        await Assert.That(resolved).IsEqualTo(expected)
            .Because("cmd strips the quotes a PATH entry may carry but .NET does not, so a quoted entry looks relative");
    }

    [Test]
    public async Task ResolveAll_SeveralMatches_YieldsThemInPathOrder()
    {
        var first = Path.Combine(Absolute("usr", "bin"), OsIndependentFileName);
        var second = Path.Combine(Absolute("usr", "local", "bin"), OsIndependentFileName);

        var resolved = GhCliToken.ResolveAll(
            string.Join(Path.PathSeparator, Absolute("usr", "bin"), Absolute("usr", "local", "bin")),
            Scanned(),
            _ => true,
            OsIndependentFileName);

        await Assert.That(resolved).IsEquivalentTo(new[] { first, second });
    }

    private static string? Resolve(Func<string, bool> fileExists, params string?[] searchPathEntries) =>
        GhCliToken
            .ResolveAll(
                string.Join(Path.PathSeparator, searchPathEntries),
                Scanned(),
                fileExists,
                OsIndependentFileName)
            .FirstOrDefault();

    private static RepositoryTrustRoot Scanned() => RepositoryTrustRoot.AnchoredAt(ScannedRepository);

    private static Func<string, bool> Exists(string path) =>
        candidate => candidate == path;

    private static string Absolute(params string[] segments) =>
        Path.Combine([OperatingSystem.IsWindows() ? @"C:\" : "/", .. segments]);
}
