using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Orchestration.Discovery.Models;
using Odyssey.Orchestration.Discovery.Providers;

namespace Odyssey.Orchestration.Discovery.Tests;

/// <summary>
/// The local resolver walks the filesystem, so what it declines is a security rule: a host that names a
/// source kind cannot reach it at all.
/// </summary>
public sealed class LocalDiscoveryFileProviderResolverTests
{
    private static readonly ManifestFilter EmptyFilter = ManifestFilter.From([], []);

    private static LocalDiscoveryFileProviderResolver Resolver() =>
        new(EmptyFilter, NullLogger<LocalDiscoveryFileProvider>.Instance);

    [Test]
    [Arguments(".")]
    [Arguments("/home/user/project")]
    [Arguments(@"C:\src\project")]
    [Arguments("https://github.com/owner/repo")]
    public async Task CanResolve_SourceKindIsUnnamed_Claims(string source)
    {
        await Assert.That(Resolver().CanResolve(new DiscoveryRequest { Source = source })).IsTrue()
            .Because("the CLI sends an unnamed source: a path from the user's own command line");
    }

    [Test]
    [Arguments("github")]
    [Arguments("gitlab")]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("local")]
    public async Task CanResolve_SourceKindIsNamed_DoesNotClaim(string sourceKind)
    {
        var request = new DiscoveryRequest { Source = "/etc", SourceKind = sourceKind };

        await Assert.That(Resolver().CanResolve(request)).IsFalse()
            .Because("a named kind, even blank or unknown, must fail rather than land on the filesystem walker");
    }
}
