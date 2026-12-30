using Odyssey.Tests.Common;
using static Odyssey.NuGet.Discovery.Tests.NuGetEcosystemDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEcosystemDiscovererPackageNameTests
{
    [Test]
    [Arguments("src/App.csproj", "PackageReference", "Include")]
    [Arguments("src/App.csproj", "PackageReference", "Update")]
    [Arguments("Directory.Packages.props", "PackageVersion", "Include")]
    public async Task DiscoverAsync_NameInAProperty_ListsThePackageItNames(string file, string element, string attribute)
    {
        var names = await DiscoverNamesAsync((file,
            $"""
             <PropertyGroup><Family>Serilog</Family><Sink>$(Family).Sinks</Sink></PropertyGroup>
             <ItemGroup><{element} {attribute}="$(Sink).File" Version="6.0.0" /></ItemGroup>
             """));

        await Assert.That(names).IsEquivalentTo(["Serilog.Sinks.File"]);
    }

    [Test]
    public async Task DiscoverAsync_NameAndVersionInProperties_MergesWithTheLiteralReference()
    {
        var result = await DiscoverAsync(new Dictionary<string, string>
        {
            ["Directory.Build.props"] =
                "<Project><PropertyGroup><JsonPackage>Newtonsoft.Json</JsonPackage><V>13.0.3</V></PropertyGroup></Project>",
            ["Directory.Packages.props"] =
                """<Project><ItemGroup><PackageVersion Include="$(JsonPackage)" Version="$(V)" /></ItemGroup></Project>""",
            ["src/App.csproj"] =
                """<Project><ItemGroup><PackageReference Include="Newtonsoft.Json" /></ItemGroup></Project>""",
        });

        var json = result.Single();
        await Assert.That(json.Identifier).IsEqualTo("Newtonsoft.Json");
        await Assert.That(json.ResolvedVersion).IsEqualTo("13.0.3");
        await Assert.That(json.Occurrences).Count().IsEqualTo(2);
    }

    [Test]
    [Arguments("$(Unset)")]
    [Arguments("$(Empty)")]
    [Arguments("$(Conditional)")]
    [Arguments("$(Several)")]
    [Arguments("$(FromItems)")]
    [Arguments("$([System.String]::Copy('Serilog'))")]
    [Arguments("@(_Shared)")]
    [Arguments("@(_Shared->Distinct())")]
    [Arguments("Serilog.%(_Shared.Identity)")]
    public async Task DiscoverAsync_NameCannotBeResolved_LeavesOnlyThatPackageOut(string name)
    {
        const string properties = """
            <PropertyGroup>
              <Empty></Empty>
              <Conditional Condition="'$(X)'=='y'">Serilog</Conditional>
              <Several>Serilog;Polly</Several>
              <FromItems>@(_Shared)</FromItems>
            </PropertyGroup>
            """;

        var names = await DiscoverNamesAsync(
            ("src/App.csproj",
                $"""{properties}<ItemGroup><PackageReference Include="{name}" Version="4.0.0" /><PackageReference Include="Dapper" Version="2.1.0" /></ItemGroup>"""),
            ("Directory.Packages.props",
                $"""{properties}<ItemGroup><PackageVersion Include="{name}" Version="4.0.0" /></ItemGroup>"""));

        await Assert.That(names).IsEquivalentTo(["Dapper"]);
    }

    [Test]
    public async Task DiscoverAsync_NameCannotBeResolved_LogsTheFileAndTheExpression()
    {
        var logger = new CapturingLogger<NuGetEcosystemDiscoverer>();
        var files = new Dictionary<string, string>
        {
            ["src/App.csproj"] =
                """<Project><ItemGroup><PackageReference Include="$(Imported)" Version="1.0.0" /></ItemGroup></Project>""",
        };

        await CreateDiscoverer(logger).DiscoverAsync(
            [.. files.Keys], new FakeDiscoveryFileProvider(files), CancellationToken.None);

        await Assert.That(logger.Infos.Single()).Contains("$(Imported)").And.Contains("src/App.csproj");
    }

    [Test]
    [Arguments("<<<<<<< HEAD", false)]
    [Arguments("", true)]
    public async Task DiscoverAsync_FileThatSetsTheNameIsBroken_SaysPackagesMayBeMissing(string content, bool unreadable)
    {
        const string props = "Directory.Build.props";
        var files = new Dictionary<string, string>
        {
            [props] = content,
            ["src/App.csproj"] =
                """<Project><ItemGroup><PackageReference Include="$(JsonPackage)" Version="13.0.3" /></ItemGroup></Project>""",
        };
        var provider = new FakeDiscoveryFileProvider(files, unreadableFile: unreadable ? props : null);

        var result = await CreateDiscoverer().DiscoverAsync([.. files.Keys], provider, CancellationToken.None);

        await Assert.That(result.ManifestFailed).IsTrue().Because("a prune would delete the package the file names");
    }

    [Test]
    public async Task DiscoverAsync_NamesThatDifferOnlyInLetterCase_AreOnePackageInTheFirstSpelling()
    {
        var files = new Dictionary<string, string>
        {
            ["a/a.csproj"] = """
                <Project><ItemGroup><PackageReference Include="newtonsoft.json" Version="13.0.3" /></ItemGroup></Project>
                """,
            ["b/b.csproj"] = """
                <Project><ItemGroup><PackageReference Include="Newtonsoft.Json" Version="13.0.1" /></ItemGroup></Project>
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result.Select(i => i.Identifier)).IsEquivalentTo(["newtonsoft.json"]);
        await Assert.That(result[0].Occurrences.Select(o => o.ManifestPath)).IsEquivalentTo(["a/a.csproj", "b/b.csproj"]);
    }

    [Test]
    public async Task DiscoverAsync_LockFileSpellsTheNameInAnotherLetterCase_TakesItsVersion()
    {
        var files = new Dictionary<string, string>
        {
            ["src/App.csproj"] = """
                <Project><ItemGroup><PackageReference Include="polly" Version="8.0.0" /></ItemGroup></Project>
                """,
            ["src/packages.lock.json"] = """
                {
                  "version": 1,
                  "dependencies": {
                    "net10.0": {
                      "Polly": { "type": "Direct", "requested": "[8.0.0, )", "resolved": "8.4.2" }
                    }
                  }
                }
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result.Single().ResolvedVersion).IsEqualTo("8.4.2");
    }

    private static async Task<IReadOnlyList<string>> DiscoverNamesAsync(params (string Path, string ProjectBody)[] files)
    {
        var result = await DiscoverAsync(files.ToDictionary(f => f.Path, f => $"<Project>{f.ProjectBody}</Project>"));
        return [.. result.Select(i => i.Identifier)];
    }
}
