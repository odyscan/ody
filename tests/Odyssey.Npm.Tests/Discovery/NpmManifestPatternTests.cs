using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery.Tests;

/// <summary>The manifest patterns the npm discoverers declare, which the discovery walk lists.</summary>
public sealed class NpmManifestPatternTests
{
    private static readonly IProjectFileDiscoverer[] Discoverers =
    [
        new PackageJsonDiscoverer(NullLogger<PackageJsonDiscoverer>.Instance),
        new PackageLockDiscoverer(NullLogger<PackageLockDiscoverer>.Instance),
        new YarnLockDiscoverer(NullLogger<YarnLockDiscoverer>.Instance),
        new PnpmLockDiscoverer(NullLogger<PnpmLockDiscoverer>.Instance),
        new NodeVersionContextDiscoverer(),
    ];

    private static readonly string[] FileNames = [.. Discoverers.SelectMany(d => d.FileNames)];

    private static readonly string[] Extensions = [.. Discoverers.SelectMany(d => d.Extensions)];

    private static readonly string[] AllowedDotDirectories = [.. Discoverers.SelectMany(d => d.AllowedDotDirectories)];

    [Test]
    public async Task FileNames_IncludeManifestAndAllSupportedLockfiles()
    {
        await Assert.That(FileNames).Contains("package.json");
        await Assert.That(FileNames).Contains("package-lock.json");
        await Assert.That(FileNames).Contains("yarn.lock");
        await Assert.That(FileNames).Contains("pnpm-lock.yaml");
    }

    [Test]
    public async Task FileNames_IncludeNodeVersionContextFiles()
    {
        await Assert.That(FileNames).Contains(".nvmrc");
        await Assert.That(FileNames).Contains(".node-version");
    }

    [Test]
    public async Task Extensions_IsEmpty()
    {
        await Assert.That(Extensions).IsEmpty();
    }

    [Test]
    public async Task AllowedDotDirectories_IsEmpty()
    {
        await Assert.That(AllowedDotDirectories).IsEmpty();
    }

    [Test]
    public async Task EveryDeclaredPattern_IsClaimedByAtLeastOneDiscoverer()
    {
        foreach (var fileName in FileNames)
        {
            await Assert.That(Discoverers.Any(d => d.CanHandle(fileName))).IsTrue();
        }
    }
}
