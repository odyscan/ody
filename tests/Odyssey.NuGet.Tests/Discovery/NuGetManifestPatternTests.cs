using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery.Tests;

/// <summary>The manifest patterns the nuget discoverers declare, which the discovery walk lists.</summary>
public sealed class NuGetManifestPatternTests
{
    private static readonly IProjectFileDiscoverer[] Discoverers =
    [
        new SdkProjectFileDiscoverer(NullLogger<SdkProjectFileDiscoverer>.Instance),
        new PackagesConfigDiscoverer(NullLogger<PackagesConfigDiscoverer>.Instance),
        new DirectoryPackagesPropsDiscoverer(NullLogger<DirectoryPackagesPropsDiscoverer>.Instance),
        new DotnetToolsManifestDiscoverer(NullLogger<DotnetToolsManifestDiscoverer>.Instance),
        new PackagesLockDiscoverer(NullLogger<PackagesLockDiscoverer>.Instance),
        new TargetFrameworkMonikerContextDiscoverer(NullLogger<TargetFrameworkMonikerContextDiscoverer>.Instance),
    ];

    private static readonly string[] FileNames = [.. Discoverers.SelectMany(d => d.FileNames)];

    private static readonly string[] Extensions = [.. Discoverers.SelectMany(d => d.Extensions)];

    private static readonly string[] AllowedDotDirectories = [.. Discoverers.SelectMany(d => d.AllowedDotDirectories)];

    [Test]
    public async Task FileNames_IncludeCpmPackagesConfigAndDotnetToolsManifest()
    {
        await Assert.That(FileNames).Contains("Directory.Packages.props");
        await Assert.That(FileNames).Contains("packages.config");
        await Assert.That(FileNames).Contains("packages.lock.json");
        await Assert.That(FileNames).Contains("dotnet-tools.json");
    }

    [Test]
    public async Task FileNames_IncludeDirectoryBuildProps()
    {
        await Assert.That(FileNames).Contains("Directory.Build.props");
    }

    [Test]
    public async Task AllowedDotDirectories_IncludeDotConfig()
    {
        await Assert.That(AllowedDotDirectories).Contains(".config");
    }

    [Test]
    public async Task Extensions_IncludeAllSdkProjectKinds()
    {
        await Assert.That(Extensions).Contains(".csproj");
        await Assert.That(Extensions).Contains(".vbproj");
        await Assert.That(Extensions).Contains(".fsproj");
    }

    [Test]
    public async Task EveryDeclaredPattern_IsClaimedByAtLeastOneDiscoverer()
    {
        foreach (var fileName in FileNames)
        {
            await Assert.That(Discoverers.Any(d => d.CanHandle(fileName))).IsTrue();
        }

        foreach (var extension in Extensions)
        {
            await Assert.That(Discoverers.Any(d => d.CanHandle("Sample" + extension))).IsTrue();
        }
    }
}
