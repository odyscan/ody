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
            new TargetFrameworkMonikerContextDiscoverer(NullLogger<TargetFrameworkMonikerContextDiscoverer>.Instance),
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
}
