namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetSourceMapTests
{
    private const string InternalUrl = "https://nuget.corp.example/v3/index.json";
    private const string NuGetOrgUrl = "https://api.nuget.org/v3/index.json";
    private const string DefaultUrl = "https://default.example/v3/index.json";

    private static NuGetSourceMap MapWithTwoSources(params (string Pattern, string Url)[] mappings) => new()
    {
        Sources = new Dictionary<string, string> { ["internal"] = InternalUrl, ["nuget.org"] = NuGetOrgUrl },
        PackageMappings = mappings.ToDictionary(m => m.Pattern, m => m.Url),
        DefaultSourceUrl = DefaultUrl,
    };

    [Test]
    [Arguments("Company.Lib", InternalUrl)]
    [Arguments("Other", NuGetOrgUrl)]
    public async Task ResolveUrl_SeveralPatternsMatch_TheLongestWins(string packageId, string expected)
    {
        var map = MapWithTwoSources(("*", NuGetOrgUrl), ("Company.*", InternalUrl));

        await Assert.That(map.ResolveUrl(packageId)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("Company", InternalUrl)]
    [Arguments("Company.Lib", InternalUrl)]
    [Arguments("company.lib", InternalUrl)]
    [Arguments("CompanyLib", DefaultUrl)]
    public async Task ResolveUrl_PrefixPattern_MatchesThePrefixAndItsDottedNames(string packageId, string expected)
    {
        var map = MapWithTwoSources(("Company.*", InternalUrl));

        await Assert.That(map.ResolveUrl(packageId)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(0)]
    [Arguments(2)]
    public async Task ResolveUrl_NoMappingAndNotOneSource_FallsBackToNuGetOrg(int sourceCount)
    {
        var map = new NuGetSourceMap
        {
            Sources = Enumerable.Range(0, sourceCount)
                .ToDictionary(i => $"feed{i}", i => $"https://feed{i}.example/v3/index.json"),
        };

        await Assert.That(map.ResolveUrl("Any.Package")).IsEqualTo(NuGetOrgUrl);
    }

    [Test]
    [Arguments("Foo", InternalUrl)]
    [Arguments("foo", InternalUrl)]
    [Arguments("Foo.Bar", DefaultUrl)]
    public async Task ResolveUrl_ExactPattern_MatchesOnlyThatIdInAnyCase(string packageId, string expected)
    {
        var map = MapWithTwoSources(("Foo", InternalUrl));

        await Assert.That(map.ResolveUrl(packageId)).IsEqualTo(expected);
    }
}
