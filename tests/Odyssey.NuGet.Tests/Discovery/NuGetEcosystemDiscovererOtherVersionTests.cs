namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEcosystemDiscovererOtherVersionTests
{
    private static string Project(string reference, string properties = "") =>
        $"<Project><PropertyGroup>{properties}</PropertyGroup><ItemGroup>{reference}</ItemGroup></Project>";

    private static string Reference(string version) =>
        $"""<PackageReference Include="Newtonsoft.Json" Version="{version}" />""";

    private static async Task<IReadOnlyList<string>> OtherVersionsAsync(Dictionary<string, string> files) =>
        [.. (await NuGetEcosystemDiscovererSetup.DiscoverAllAsync(files)).TransitivePackages
            .Select(p => $"{p.Version} in {string.Join(", ", p.Files)}")];

    [Test]
    public async Task DiscoverAsync_ASecondVersionKeptInAProperty_IsAnotherDeclaredVersion()
    {
        var others = await OtherVersionsAsync(new()
        {
            ["a/a.csproj"] = Project(Reference("13.0.3")),
            ["b/b.csproj"] = Project(Reference("$(JsonVersion)"), "<JsonVersion>12.0.3</JsonVersion>"),
        });

        await Assert.That(others).IsEquivalentTo(["12.0.3 in b/b.csproj"]);
    }

    [Test]
    public async Task DiscoverAsync_AnUnreadableLockFile_LeavesOnlyExactPins()
    {
        var others = await OtherVersionsAsync(new()
        {
            ["a/a.csproj"] = Project(Reference("[13.0.3]")),
            ["b/b.csproj"] = Project(Reference("12.0.3")),
            ["b/packages.lock.json"] = "{ not json",
            ["c/c.csproj"] = Project(Reference("[12.0.1]")),
        });

        await Assert.That(others).IsEquivalentTo(["12.0.1 in c/c.csproj"])
            .Because("the lock file that can't be read may resolve a higher version than the minimum");
    }
}
