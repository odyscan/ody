using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEcosystemDiscovererTests
{
    private static NuGetEcosystemDiscoverer CreateDiscoverer()
    {
        IProjectFileDiscoverer[] discoverers =
        [
            new SdkProjectFileDiscoverer(NullLogger<SdkProjectFileDiscoverer>.Instance),
            new PackagesConfigDiscoverer(NullLogger<PackagesConfigDiscoverer>.Instance),
            new DirectoryPackagesPropsDiscoverer(NullLogger<DirectoryPackagesPropsDiscoverer>.Instance),
            new DotnetToolsManifestDiscoverer(NullLogger<DotnetToolsManifestDiscoverer>.Instance),
            new PackagesLockDiscoverer(NullLogger<PackagesLockDiscoverer>.Instance),
            new DirectoryBuildPropsDiscoverer(NullLogger<DirectoryBuildPropsDiscoverer>.Instance),
        ];
        return new NuGetEcosystemDiscoverer(discoverers, NullLogger<NuGetEcosystemDiscoverer>.Instance);
    }

    private static async Task<IReadOnlyList<ConsolidatedIntegration>> DiscoverAsync(
        IReadOnlyDictionary<string, string> files)
    {
        var provider = new FakeDiscoveryFileProvider(files);
        return (await CreateDiscoverer().DiscoverAsync([.. files.Keys], provider, CancellationToken.None)).Integrations;
    }

    [Test]
    public async Task DiscoverAsync_Csproj_ProducesConsolidatedIntegrationKeyedByEcosystemAndName()
    {
        var files = new Dictionary<string, string>
        {
            ["src/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <PackageReference Include="FluentValidation" Version="12.1.0" />
                  </ItemGroup>
                </Project>
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result).Count().IsEqualTo(1);
        var integration = result[0];
        await Assert.That(integration.Ecosystem).IsEqualTo("nuget");
        await Assert.That(integration.Identifier).IsEqualTo("FluentValidation");
        await Assert.That(integration.ResolvedVersion).IsEqualTo("12.1.0");
        await Assert.That(integration.Occurrences).Count().IsEqualTo(1);
        await Assert.That(integration.Occurrences[0].ManifestPath).IsEqualTo("src/App.csproj");
    }

    [Test]
    public async Task DiscoverAsync_CentralPackageManagement_RecoversFloorFromPropsOccurrence()
    {
        var files = new Dictionary<string, string>
        {
            ["Directory.Packages.props"] = """
                <Project>
                  <ItemGroup>
                    <PackageVersion Include="Serilog" Version="4.0.0" />
                  </ItemGroup>
                </Project>
                """,
            ["src/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <PackageReference Include="Serilog" />
                  </ItemGroup>
                </Project>
                """
        };

        var result = await DiscoverAsync(files);

        var serilog = result.Single(i => i.Identifier == "Serilog");
        await Assert.That(serilog.Ecosystem).IsEqualTo("nuget");
        await Assert.That(serilog.ResolvedVersion).IsEqualTo("4.0.0");
        await Assert.That(serilog.Occurrences).Count().IsEqualTo(2);
    }

    [Test]
    public async Task DiscoverAsync_LockSnapshotResolvesDeclaredFloor()
    {
        var files = new Dictionary<string, string>
        {
            ["src/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <PackageReference Include="Polly" Version="8.0.0" />
                  </ItemGroup>
                </Project>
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

        var polly = result.Single(i => i.Identifier == "Polly");
        await Assert.That(polly.ResolvedVersion).IsEqualTo("8.4.2");
    }

    [Test]
    public async Task DiscoverAsync_NoNuGetFiles_ReturnsEmpty()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """{ "dependencies": { "react": "18.0.0" } }"""
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_DiscoversProjectFilesUnderPackagesDirectory_ForPolyglotMonorepos()
    {
        var files = new Dictionary<string, string>
        {
            ["packages/backend/Backend.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><PackageReference Include="Dapper" Version="2.1.0" /></ItemGroup>
                </Project>
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Identifier).IsEqualTo("Dapper");
        await Assert.That(result[0].Occurrences[0].ManifestPath).IsEqualTo("packages/backend/Backend.csproj").Because("packages is often a monorepo workspace root, so a project under it is real source");
    }

    [Test]
    public async Task DiscoverAsync_OnlyReadsFilesItClaims()
    {
        var files = new Dictionary<string, string>
        {
            ["src/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><PackageReference Include="Dapper" Version="2.1.0" /></ItemGroup>
                </Project>
                """,
            ["README.md"] = "# not a manifest",
            ["package.json"] = """{ "dependencies": { "react": "18.0.0" } }"""
        };
        var provider = new FakeDiscoveryFileProvider(files);

        await CreateDiscoverer().DiscoverAsync([.. files.Keys], provider, CancellationToken.None);

        await Assert.That(provider.ReadCounts.ContainsKey("src/App.csproj")).IsTrue();
        await Assert.That(provider.ReadCounts.ContainsKey("README.md")).IsFalse();
        await Assert.That(provider.ReadCounts.ContainsKey("package.json")).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_ProjectInheritsTfm_BackfillsFromDirectoryBuildProps()
    {
        var files = new Dictionary<string, string>
        {
            ["Directory.Build.props"] = """
                <Project><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>
                """,
            ["src/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><PackageReference Include="Serilog" Version="3.1.1" /></ItemGroup>
                </Project>
                """
        };

        var result = await DiscoverAsync(files);

        var occurrence = result.Single(i => i.Identifier == "Serilog").Occurrences[0];
        await Assert.That(NuGetOccurrenceMetadata.AllTfms(occurrence.Metadata)).Contains("net8.0").Because("without it, filtering versions by target framework would silently turn off");
    }

    [Test]
    public async Task DiscoverAsync_ProjectDeclaresOwnTfm_IsNotOverriddenByDirectoryBuildProps()
    {
        var files = new Dictionary<string, string>
        {
            ["Directory.Build.props"] = """
                <Project><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>
                """,
            ["src/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>
                  <ItemGroup><PackageReference Include="Serilog" Version="3.1.1" /></ItemGroup>
                </Project>
                """
        };

        var result = await DiscoverAsync(files);

        var tfms = NuGetOccurrenceMetadata.AllTfms(result.Single(i => i.Identifier == "Serilog").Occurrences[0].Metadata);
        await Assert.That(tfms).Contains("net9.0");
        await Assert.That(tfms).DoesNotContain("net8.0");
    }

    [Test]
    public async Task DiscoverAsync_MultiTargetingDirectoryBuildProps_BackfillsAllMonikers()
    {
        var files = new Dictionary<string, string>
        {
            ["Directory.Build.props"] = """
                <Project><PropertyGroup><TargetFrameworks>net8.0;net9.0</TargetFrameworks></PropertyGroup></Project>
                """,
            ["src/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><PackageReference Include="Serilog" Version="3.1.1" /></ItemGroup>
                </Project>
                """
        };

        var result = await DiscoverAsync(files);

        var tfms = NuGetOccurrenceMetadata.AllTfms(result.Single(i => i.Identifier == "Serilog").Occurrences[0].Metadata);
        await Assert.That(tfms).Contains("net8.0");
        await Assert.That(tfms).Contains("net9.0");
    }

    [Test]
    public async Task DiscoverAsync_NearerPropsWithoutTfm_BlocksInheritanceFromFartherAncestor()
    {
        var files = new Dictionary<string, string>
        {
            ["Directory.Build.props"] = """
                <Project><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>
                """,
            ["src/Directory.Build.props"] = """
                <Project><PropertyGroup><Nullable>enable</Nullable></PropertyGroup></Project>
                """,
            ["src/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><PackageReference Include="Serilog" Version="3.1.1" /></ItemGroup>
                </Project>
                """
        };

        var result = await DiscoverAsync(files);

        var occurrence = result.Single(i => i.Identifier == "Serilog").Occurrences[0];
        await Assert.That(occurrence.Metadata?[NuGetEcosystem.Key]?["tfm"]).IsNull().Because("MSBuild imports only the nearest Directory.Build.props, so there is not even an empty tfm entry, which AllTfms would read as none");
    }

    [Test]
    public async Task DiscoverAsync_CentralPackageManagementOccurrence_IsNotBackfilled()
    {
        var files = new Dictionary<string, string>
        {
            ["Directory.Build.props"] = """
                <Project><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>
                """,
            ["Directory.Packages.props"] = """
                <Project>
                  <ItemGroup><PackageVersion Include="Serilog" Version="4.0.0" /></ItemGroup>
                </Project>
                """
        };

        var result = await DiscoverAsync(files);

        var occurrence = result.Single(i => i.Identifier == "Serilog").Occurrences
            .Single(o => o.ManifestPath == "Directory.Packages.props");
        await Assert.That(NuGetOccurrenceMetadata.AllTfms(occurrence.Metadata)).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_NonAncestorProps_DoesNotBackfill()
    {
        var files = new Dictionary<string, string>
        {
            ["api/Directory.Build.props"] = """
                <Project><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>
                """,
            ["web/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><PackageReference Include="Serilog" Version="3.1.1" /></ItemGroup>
                </Project>
                """
        };

        var result = await DiscoverAsync(files);

        var occurrence = result.Single(i => i.Identifier == "Serilog").Occurrences[0];
        await Assert.That(NuGetOccurrenceMetadata.AllTfms(occurrence.Metadata)).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_PackagesConfigOccurrence_IsNotBackfilled()
    {
        var files = new Dictionary<string, string>
        {
            ["Directory.Build.props"] = """
                <Project><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>
                """,
            ["legacy/packages.config"] = """
                <?xml version="1.0" encoding="utf-8"?>
                <packages><package id="Newtonsoft.Json" version="13.0.3" targetFramework="net48" /></packages>
                """
        };

        var result = await DiscoverAsync(files);

        var occurrence = result.Single(i => i.Identifier == "Newtonsoft.Json").Occurrences[0];
        await Assert.That(NuGetOccurrenceMetadata.AllTfms(occurrence.Metadata)).DoesNotContain("net8.0");
    }

    private const string PinnedByProperty =
        """<ItemGroup><PackageReference Include="Serilog" Version="$(SerilogVersion)" /></ItemGroup>""";

    [Test]
    [Arguments("<PropertyGroup><SerilogVersion>4.0.0</SerilogVersion></PropertyGroup>", "4.0.0", null)]
    [Arguments("<PropertyGroup><serilogversion> 4.0.0 </serilogversion></PropertyGroup>", "4.0.0", null)]
    [Arguments("<PropertyGroup><SerilogVersion>3.0.0</SerilogVersion><SerilogVersion>4.0.0</SerilogVersion></PropertyGroup>", "4.0.0", null)]
    [Arguments("<PropertyGroup><Major>4</Major><SerilogVersion>$(Major).1.0</SerilogVersion></PropertyGroup>", "4.1.0", null)]
    [Arguments("<PropertyGroup><SerilogVersion>[4.0.0,5.0.0)</SerilogVersion></PropertyGroup>", "4.0.0", "[4.0.0,5.0.0)")]
    [Arguments("<PropertyGroup><Major>3</Major><SerilogVersion>$(Major).1.0</SerilogVersion><Major>4</Major></PropertyGroup>", "3.1.0", null)]
    [Arguments("<PropertyGroup xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\"><SerilogVersion>4.0.0</SerilogVersion></PropertyGroup>", "4.0.0", null)]
    public async Task DiscoverAsync_VersionInAPropertyOfTheSameFile_ResolvesIt(
        string properties, string expectedVersion, string? expectedConstraint)
    {
        var occurrence = await DiscoverSerilogAsync(("src/App.csproj", properties + PinnedByProperty));

        await Assert.That(occurrence.ResolvedVersion).IsEqualTo(expectedVersion);
        await Assert.That(occurrence.Constraint).IsEqualTo(expectedConstraint);
    }

    [Test]
    [Arguments("")]
    [Arguments("<PropertyGroup><SerilogVersion Condition=\"'$(X)'=='y'\">4.0.0</SerilogVersion></PropertyGroup>")]
    [Arguments("<PropertyGroup><SerilogVersion>4.0.0</SerilogVersion></PropertyGroup><PropertyGroup Condition=\"'$(X)'=='y'\"><SerilogVersion>5.0.0</SerilogVersion></PropertyGroup>")]
    [Arguments("<Choose><When Condition=\"'$(X)'=='y'\" /><Otherwise><PropertyGroup><SerilogVersion>4.0.0</SerilogVersion></PropertyGroup></Otherwise></Choose>")]
    [Arguments("<PropertyGroup><SerilogVersion>4.0<Part>.0</Part></SerilogVersion></PropertyGroup>")]
    [Arguments("<Target Name=\"T\"><PropertyGroup><SerilogVersion>4.0.0</SerilogVersion></PropertyGroup></Target>")]
    [Arguments("<PropertyGroup><SerilogVersion>$([System.String]::Copy('4.0.0'))</SerilogVersion></PropertyGroup>")]
    [Arguments("<PropertyGroup><SerilogVersion>$(Other)</SerilogVersion><Other>$(SerilogVersion)$(SerilogVersion)</Other></PropertyGroup>")]
    public async Task DiscoverAsync_VersionPropertyCannotBeResolved_VersionIsUnknown(string properties)
    {
        var occurrence = await DiscoverSerilogAsync(("src/App.csproj", properties + PinnedByProperty));

        await Assert.That(occurrence.ResolvedVersion).IsNull();
        await Assert.That(occurrence.Constraint).IsNull();
    }

    [Test]
    [Arguments("src/Directory.Build.props", "Directory.Build.props", "2.0.0")]
    [Arguments("src/Directory.Packages.props", "Directory.Packages.props", "2.0.0")]
    [Arguments("Directory.Packages.props", "src/Directory.Build.props", "2.0.0")]
    [Arguments("Directory.Build.props", "tests/Directory.Build.props", "2.0.0")]
    [Arguments("tests/Directory.Build.props", "other/Directory.Packages.props", null)]
    public async Task DiscoverAsync_VersionPropertySetInAnotherFile_UsesTheNearestAncestor(
        string winner, string loser, string? expectedVersion)
    {
        var occurrence = await DiscoverSerilogAsync(
            ("src/App.csproj", PinnedByProperty),
            (loser, "<PropertyGroup><SerilogVersion>1.0.0</SerilogVersion></PropertyGroup>"),
            (winner, "<PropertyGroup><SerilogVersion>2.0.0</SerilogVersion></PropertyGroup>"));

        await Assert.That(occurrence.ResolvedVersion).IsEqualTo(expectedVersion);
    }

    [Test]
    public async Task DiscoverAsync_NearerPropsSetsThePropertyUnderACondition_VersionIsUnknown()
    {
        var occurrence = await DiscoverSerilogAsync(
            ("src/App.csproj", PinnedByProperty),
            ("Directory.Build.props", "<PropertyGroup><SerilogVersion>1.0.0</SerilogVersion></PropertyGroup>"),
            ("Directory.Packages.props", "<PropertyGroup><SerilogVersion Condition=\"'$(X)'=='y'\">2.0.0</SerilogVersion></PropertyGroup>"));

        await Assert.That(occurrence.ResolvedVersion).IsNull();
    }

    [Test]
    [Arguments("Directory.Packages.props")]
    [Arguments("Directory.Build.props")]
    public async Task DiscoverAsync_CentralVersionInAProperty_ResolvesIt(string propertyFile)
    {
        const string packageVersion =
            """<ItemGroup><PackageVersion Include="Serilog" Version="$(SerilogVersion)" /></ItemGroup>""";
        const string property = "<PropertyGroup><SerilogVersion>4.0.0</SerilogVersion></PropertyGroup>";
        var files = propertyFile == "Directory.Packages.props"
            ? [(propertyFile, property + packageVersion)]
            : new[] { (propertyFile, property), ("Directory.Packages.props", packageVersion) };

        var occurrence = await DiscoverSerilogAsync(files);

        await Assert.That(occurrence.ResolvedVersion).IsEqualTo("4.0.0");
    }

    [Test]
    [Arguments("<Base>2</Base>", "1.0.0")]
    [Arguments("<SerilogVersion>3.0.0</SerilogVersion>", "3.0.0")]
    [Arguments("<SerilogVersion>$(SerilogVersion)-rc.1</SerilogVersion>", "1.0.0-rc.1")]
    public async Task DiscoverAsync_ProjectSetsAPropertyAfterItsProps_UsesTheValueKnownAtEachPoint(
        string projectProperties, string expectedVersion)
    {
        var occurrence = await DiscoverSerilogAsync(
            ("Directory.Build.props", "<PropertyGroup><Base>1</Base><SerilogVersion>$(Base).0.0</SerilogVersion></PropertyGroup>"),
            ("src/App.csproj", $"<PropertyGroup>{projectProperties}</PropertyGroup>{PinnedByProperty}"));

        await Assert.That(occurrence.ResolvedVersion).IsEqualTo(expectedVersion);
    }

    [Test]
    public async Task DiscoverAsync_CentralPropsExtendsAnInheritedProperty_ExtendsItOnce()
    {
        var occurrence = await DiscoverSerilogAsync(
            ("Directory.Build.props", "<PropertyGroup><V>1.0</V></PropertyGroup>"),
            ("Directory.Packages.props",
                """<PropertyGroup><V>$(V).1</V></PropertyGroup><ItemGroup><PackageVersion Include="Serilog" Version="$(V)" /></ItemGroup>"""));

        await Assert.That(occurrence.ResolvedVersion).IsEqualTo("1.0.1");
    }

    [Test]
    public async Task DiscoverAsync_ExactVersionInAProperty_IsFrozen()
    {
        var occurrence = await DiscoverSerilogAsync(
            ("src/App.csproj", "<PropertyGroup><SerilogVersion>[4.0.0]</SerilogVersion></PropertyGroup>" + PinnedByProperty));

        await Assert.That(occurrence.IsFrozen).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_VersionPropertyIsTooLongForAVersion_VersionIsUnknown()
    {
        var tooLong = "4.0.0-" + new string('a', 300);

        var occurrence = await DiscoverSerilogAsync(
            ("src/App.csproj", $"<PropertyGroup><SerilogVersion>{tooLong}</SerilogVersion></PropertyGroup>{PinnedByProperty}"));

        await Assert.That(occurrence.ResolvedVersion).IsNull();
    }

    [Test]
    [Arguments("Directory.Build.props", "")]
    [Arguments("Directory.Build.props", "<Project><oops")]
    [Arguments("Directory.Build.props", null)]
    [Arguments("Directory.Packages.props", "")]
    [Arguments("Directory.Packages.props", "<Project><oops")]
    [Arguments("Directory.Packages.props", null)]
    public async Task DiscoverAsync_NearestPropsIsEmptyOrBroken_IgnoresTheFartherOne(string fileName, string? nearest)
    {
        var files = new Dictionary<string, string>
        {
            [fileName] = "<Project><PropertyGroup><SerilogVersion>1.0.0</SerilogVersion></PropertyGroup></Project>",
            [$"src/{fileName}"] = nearest ?? string.Empty,
            ["src/App.csproj"] = $"<Project>{PinnedByProperty}</Project>",
        };
        var provider = new FakeDiscoveryFileProvider(files, unreadableFile: nearest is null ? $"src/{fileName}" : null);

        var result = await CreateDiscoverer().DiscoverAsync([.. files.Keys], provider, CancellationToken.None);

        await Assert.That(result.Integrations.Single().ResolvedVersion).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_CentralPropsIsBroken_DoesNotTrustTheBuildPropsItMayOverride()
    {
        var occurrence = await DiscoverSerilogAsync(
            ("Directory.Build.props", "<PropertyGroup><SerilogVersion>1.0.0</SerilogVersion></PropertyGroup>"),
            ("Directory.Packages.props", "<oops"),
            ("src/App.csproj", PinnedByProperty));

        await Assert.That(occurrence.ResolvedVersion).IsNull();
    }

    private static async Task<IntegrationOccurrence> DiscoverSerilogAsync(
        params (string Path, string ProjectBody)[] files)
    {
        var result = await DiscoverAsync(files.ToDictionary(f => f.Path, f => $"<Project>{f.ProjectBody}</Project>"));
        return result.Single(i => i.Identifier == "Serilog").Occurrences.Single();
    }
}
