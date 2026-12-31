using static Odyssey.NuGet.Discovery.Tests.NuGetEcosystemDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEcosystemDiscovererTargetFrameworkTests
{
    private const string BuildProps = "Directory.Build.props";
    private const string PackagesProps = "Directory.Packages.props";
    private const string UsesProperty = "<TargetFramework>$(Tfm)</TargetFramework>";
    private const string UsesPropertyInList = "<TargetFrameworks>$(Tfm);net10.0</TargetFrameworks>";

    [Test]
    [Arguments("", "<Tfm>net8.0</Tfm>" + UsesProperty, "net8.0")]
    [Arguments("<Tfm>net8.0</Tfm>", UsesProperty, "net8.0")]
    [Arguments("<Tfm>net8.0</Tfm>" + UsesProperty, "", "net8.0")]
    [Arguments("", "<Tfm>net8.0</Tfm>" + UsesPropertyInList, "net8.0;net10.0")]
    [Arguments("<Tfm>net8.0</Tfm>", UsesPropertyInList, "net8.0;net10.0")]
    [Arguments("<Tfm>net8.0</Tfm>" + UsesPropertyInList, "", "net8.0;net10.0")]
    [Arguments("", "<Tfm>net8.0; net9.0</Tfm><TargetFrameworks>$(Tfm)</TargetFrameworks>", "net8.0;net9.0")]
    [Arguments("", "<Major>8</Major><TargetFramework>net$(Major).0</TargetFramework>", "net8.0")]
    [Arguments("<TargetFramework>net9.0</TargetFramework>", "<Tfm>net8.0</Tfm>" + UsesPropertyInList, "net8.0;net10.0")]
    [Arguments("<TargetFrameworks>net8.0</TargetFrameworks>", "<TargetFrameworks>$(TargetFrameworks);net10.0</TargetFrameworks>", "net8.0;net10.0")]
    [Arguments("", "<TargetFrameworks>net8.0</TargetFrameworks><TargetFrameworks>$(TargetFrameworks);net10.0</TargetFrameworks>", "net8.0;net10.0")]
    [Arguments("", "<Tfm>net8.0</Tfm><TargetFrameworks>net9.0;net10.0</TargetFrameworks>" + UsesProperty, "net8.0")]
    [Arguments("", "<Tfm></Tfm><TargetFrameworks>net9.0;net10.0</TargetFrameworks>" + UsesProperty, "net9.0;net10.0")]
    public async Task DiscoverAsync_FrameworkInAProperty_ResolvesIt(
        string buildProps, string project, string expected)
    {
        var tfms = await DiscoverTfmsAsync((BuildProps, buildProps), ("src/App.csproj", project));

        await Assert.That(tfms).IsEqualTo(expected);
    }

    [Test]
    [Arguments("", UsesProperty)]
    [Arguments("", UsesPropertyInList)]
    [Arguments(UsesProperty, "")]
    [Arguments(UsesPropertyInList, "")]
    [Arguments("<TargetFramework>net9.0</TargetFramework>", UsesProperty)]
    [Arguments("<TargetFramework>net9.0</TargetFramework>", UsesPropertyInList)]
    [Arguments("", "<Tfm Condition=\"'$(X)'=='y'\">net8.0</Tfm>" + UsesProperty)]
    [Arguments(UsesProperty, "<Tfm>net8.0</Tfm>")]
    [Arguments("", "<TargetFramework>net9.0</TargetFramework>" + UsesProperty)]
    [Arguments("", "<TargetFrameworks>net9.0</TargetFrameworks>" + UsesProperty)]
    public async Task DiscoverAsync_FrameworkPropertyCannotBeResolved_StoresNone(string buildProps, string project)
    {
        var tfms = await DiscoverTfmsAsync((BuildProps, buildProps), ("src/App.csproj", project));

        await Assert.That(tfms).IsEmpty()
            .Because("a guessed or partial list would hide versions the project can use");
    }

    [Test]
    [Arguments("<TargetFramework Condition=\"'$(X)'=='y'\">net9.0</TargetFramework>", "")]
    [Arguments("", "<TargetFramework Condition=\"'$(X)'=='y'\">net9.0</TargetFramework>")]
    public async Task DiscoverAsync_FrameworkAlsoSetUnderACondition_KeepsTheUnconditionedOne(
        string moreBuildProps, string project)
    {
        var tfms = await DiscoverTfmsAsync(
            (BuildProps, "<TargetFramework>net8.0</TargetFramework>" + moreBuildProps), ("src/App.csproj", project));

        await Assert.That(tfms).IsEqualTo("net8.0");
    }

    [Test]
    [Arguments("<TargetFramework Condition=\"'$(X)'=='y'\">net8.0</TargetFramework>")]
    [Arguments("<TargetFramework></TargetFramework>")]
    public async Task DiscoverAsync_InheritedFrameworkIsConditionedOrEmpty_StoresNone(string buildProps)
    {
        var tfms = await DiscoverTfmsAsync((BuildProps, buildProps), ("src/App.csproj", ""));

        await Assert.That(tfms).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_FrameworkPropertyInCentralProps_ResolvesIt()
    {
        var tfms = await DiscoverTfmsAsync((PackagesProps, "<Tfm>net8.0</Tfm>"), ("src/App.csproj", UsesProperty));

        await Assert.That(tfms).IsEqualTo("net8.0");
    }

    [Test]
    public async Task DiscoverAsync_PropsSetsBothFrameworkProperties_TakesTheSingleOne()
    {
        var tfms = await DiscoverTfmsAsync(
            (BuildProps, "<TargetFrameworks>net9.0;net10.0</TargetFrameworks><TargetFramework>net8.0</TargetFramework>"),
            ("src/App.csproj", ""));

        await Assert.That(tfms).IsEqualTo("net8.0");
    }

    [Test]
    public async Task DiscoverAsync_InheritedListIsLong_StoresAllOfIt()
    {
        var longList = string.Join(';', Enumerable.Range(1, 40).Select(minor => $"net8.0-android{minor}.0"));

        var tfms = await DiscoverTfmsAsync(
            (BuildProps, $"<TargetFrameworks>{longList}</TargetFrameworks>"), ("src/App.csproj", ""));

        await Assert.That(tfms).IsEqualTo(longList);
    }

    [Test]
    public async Task DiscoverAsync_CentralPropsIsBroken_StoresNoInheritedFramework()
    {
        var tfms = await DiscoverTfmsAsync(
            (BuildProps, "<TargetFramework>net8.0</TargetFramework>"), (PackagesProps, "<oops"), ("src/App.csproj", ""));

        await Assert.That(tfms).IsEmpty().Because("the broken file may have replaced the framework");
    }

    private static async Task<string> DiscoverTfmsAsync(params (string Path, string Properties)[] files)
    {
        const string reference =
            """<ItemGroup><PackageReference Include="Serilog" Version="4.0.0" /></ItemGroup>""";
        var result = await DiscoverAsync(files.ToDictionary(
            f => f.Path,
            f => $"<Project><PropertyGroup>{f.Properties}</PropertyGroup>{(f.Path.EndsWith("proj", StringComparison.Ordinal) ? reference : "")}</Project>"));

        return string.Join(';', NuGetOccurrenceMetadata.AllTfms(result.Single().Occurrences.Single().Metadata));
    }
}
