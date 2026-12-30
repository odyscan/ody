using Odyssey.Abstractions.Discovery;
using TUnit.Assertions.Enums;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class UnreadSourcesTests
{
    private static TransitivePackage Json(string version, params string[] files) =>
        new("nuget", "Newtonsoft.Json", version, files);

    private static IEnumerable<string> Merge(
        UnreadSources unread, IReadOnlyList<TransitivePackage> found, params IReadOnlyList<TransitivePackage> stored) =>
        unread.MergeStored(found, stored, _ => StringComparer.OrdinalIgnoreCase)
            .Select(p => $"{p.Version} in {string.Join(", ", p.Files)}");

    private static UnreadSources Manifest(string path) => new([], [path]);

    [Test]
    [Arguments("b/b.csproj", "b/b.csproj", true)]
    [Arguments("b/b.csproj", "a/a.csproj", false)]
    [Arguments("src/b/b.csproj", "src/Directory.Build.props", true)]
    [Arguments("src/b/b.csproj", "Directory.Build.props", true)]
    [Arguments(@"src\b\b.csproj", @"src\Directory.Build.props", true)]
    [Arguments("src/b/b.csproj", "tests/Directory.Build.props", false)]
    [Arguments("b/packages.lock.json", "Directory.Build.props", false)]
    [Arguments("web/package.json", "Directory.Packages.props", false)]
    public async Task MergeStored_KeepsAVersionAnUnreadManifestMayDeclare(string file, string unread, bool isKept)
    {
        var merged = Merge(Manifest(unread), [], Json("12.0.3", file));

        await Assert.That(merged.Any()).IsEqualTo(isKept);
    }

    [Test]
    public async Task MergeStored_AVersionAnotherFileStillDeclares_AlsoKeepsTheUnreadFile()
    {
        var merged = Merge(Manifest("b/b.csproj"), [Json("12.0.3", "a/a.csproj")], Json("12.0.3", "a/a.csproj", "b/b.csproj"));

        await Assert.That(merged).IsEquivalentTo(["12.0.3 in a/a.csproj, b/b.csproj"])
            .Because("once a is upgraded, b is the only sign that the version is still declared");
    }

    [Test]
    public async Task MergeStored_AKeptVersion_DropsTheFilesThatWereRead()
    {
        var merged = Merge(Manifest("b/b.csproj"), [], Json("12.0.3", "a/packages.lock.json", "b/b.csproj"));

        await Assert.That(merged).IsEquivalentTo(["12.0.3 in b/b.csproj"]);
    }

    [Test]
    public async Task MergeStored_AFailedLockFile_KeepsItsEcosystemAndAddsWhatWasFound()
    {
        var merged = Merge(
            new UnreadSources(["NuGet"], []), [Json("11.0.1", "c/c.csproj")], Json("12.0.3", "a/packages.lock.json"));

        await Assert.That(merged)
            .IsEquivalentTo(["11.0.1 in c/c.csproj", "12.0.3 in a/packages.lock.json"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task MergeStored_EverythingRead_KeepsNothing()
    {
        await Assert.That(Merge(UnreadSources.None, [], Json("12.0.3", "b/b.csproj"))).IsEmpty();
    }

    [Test]
    [Arguments("nuget", 1)]
    [Arguments("npm", 2)]
    public async Task MergeStored_NamesThatDifferInLetterCase_AreOnePackageWhereTheEcosystemSaysSo(string ecosystem, int expected)
    {
        var found = new TransitivePackage(ecosystem, "jsonstream", "1.0.0", ["a/file"]);
        var stored = new TransitivePackage(ecosystem, "JSONStream", "1.0.0", ["b/file"]);

        var merged = Manifest("b/file").MergeStored(
            [found], [stored], e => e == "npm" ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);

        await Assert.That(merged.Count).IsEqualTo(expected);
        await Assert.That(merged[0].Identifier).IsEqualTo("jsonstream");
    }
}
