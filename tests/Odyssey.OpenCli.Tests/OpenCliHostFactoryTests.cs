using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.OpenCli.Commands.Details;
using Odyssey.OpenCli.Commands.Discover;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Commands.Search;
using Odyssey.Tests.Common;

namespace Odyssey.OpenCli.Tests;

public sealed class OpenCliHostFactoryTests
{
    private const int Https = 443;

    [Test]
    public async Task BuildEngines_RegistersRegistryHandlers()
    {
        await using var provider = OpenCliHostFactory.BuildEngines();

        await Assert.That(provider.GetService<SearchNuGetCommandHandler>()).IsNotNull();
        await Assert.That(provider.GetService<SearchNpmCommandHandler>()).IsNotNull();
        await Assert.That(provider.GetService<DetailsNuGetCommandHandler>()).IsNotNull();
        await Assert.That(provider.GetService<DetailsNpmCommandHandler>()).IsNotNull();
    }

    [Test]
    public async Task BuildEngines_DoesNotRegisterWorkspaceHandlers()
    {
        await using var provider = OpenCliHostFactory.BuildEngines();

        await Assert.That(provider.GetService<ScanCommandHandler>()).IsNull()
            .Because("BuildEngines has no store, so a workspace handler would fail deep in its dependency chain");
        await Assert.That(provider.GetService<DiscoverCommandHandler>()).IsNull();
        await Assert.That(provider.GetService<ReportListCommandHandler>()).IsNull();
        await Assert.That(provider.GetService<ReportShowCommandHandler>()).IsNull();
    }

    [Test]
    [Arguments("GitHub")]
    [Arguments("NpmRegistry")]
    [Arguments("IOsvAdvisoryClient")]
    public async Task BuildEngines_EveryClient_LimitsItsConnectionsToOneHost(string client)
    {
        await using var provider = OpenCliHostFactory.BuildEngines();

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(
            provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(client));

        await Assert.That(primary.MaxConnectionsPerServer)
            .IsEqualTo(OpenCliServiceCollectionExtensions.MaxConnectionsPerHost)
            .Because("packages and versions are read at once, and one registry or GitHub must not get all of it");
    }

    /// <summary>
    /// Each flow's hook captures a marker, since a capture-free lambda is cached and shared. Both flows set their
    /// hook before either reads, or a read could pass even against a shared hook.
    /// </summary>
    [Test]
    public async Task HostConfigurationHook_SetInParallelFlows_EachSeesOnlyItsOwn()
    {
        using var bothSet = new Barrier(2);
        Task<bool> SetThenRead() => Task.Run(() =>
        {
            var marker = new object();
            Action<IServiceCollection> own = services => services.AddSingleton(marker);
            OpenCliHostFactory.HostConfigurationHook = own;
            if (!bothSet.SignalAndWait(TimeSpan.FromSeconds(10)))
            {
                throw new TimeoutException("The other flow never set its hook.");
            }

            return ReferenceEquals(OpenCliHostFactory.HostConfigurationHook, own);
        });

        var sawOwn = await Task.WhenAll(SetThenRead(), SetThenRead());

        await Assert.That(sawOwn).DoesNotContain(false)
            .Because("parallel tests each install a hook, and one visible across flows would send one test's fakes to another");
        await Assert.That(OpenCliHostFactory.HostConfigurationHook).IsNull();
    }

    [Test]
    public async Task BuildEngines_InvokesHostConfigurationHook()
    {
        var marker = new object();
        var invoked = false;
        OpenCliHostFactory.HostConfigurationHook = services =>
        {
            invoked = true;
            services.AddSingleton(marker);
        };
        try
        {
            await using var provider = OpenCliHostFactory.BuildEngines();

            await Assert.That(invoked).IsTrue();
            await Assert.That(provider.GetRequiredService<object>()).IsSameReferenceAs(marker);
        }
        finally
        {
            OpenCliHostFactory.HostConfigurationHook = null;
        }
    }

    [Test]
    public async Task Build_RegistersBothWorkspaceAndRegistryHandlers()
    {
        var repoRoot = Path.Combine(Path.GetTempPath(), "odyssey-host-factory-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(repoRoot);
        try
        {
            await using var provider = OpenCliHostFactory.Build(repoRoot);

            await Assert.That(provider.GetService<ScanCommandHandler>()).IsNotNull();
            await Assert.That(provider.GetService<DiscoverCommandHandler>()).IsNotNull();
            await Assert.That(provider.GetService<ReportListCommandHandler>()).IsNotNull();
            await Assert.That(provider.GetService<ReportShowCommandHandler>()).IsNotNull();
            await Assert.That(provider.GetService<SearchNuGetCommandHandler>()).IsNotNull();
            await Assert.That(provider.GetService<DetailsNpmCommandHandler>()).IsNotNull();
        }
        finally
        {
            if (Directory.Exists(repoRoot))
            {
                Directory.Delete(repoRoot, recursive: true);
            }
        }
    }

    [Test]
    public async Task Build_AllowedCredentialHosts_ReachTheTrustPolicy()
    {
        var repoRoot = Path.Combine(Path.GetTempPath(), "odyssey-host-factory-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(repoRoot);
        try
        {
            await using var provider = OpenCliHostFactory.Build(
                repoRoot, allowedCredentialHosts: ["artifactory.corp"]);

            var allowlist = provider.GetRequiredService<CredentialHostAllowlist>();

            await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue()
                .Because("the engines register an empty allowlist of their own; if it won, --allow-credential-host would "
                    + "change nothing and every private feed would scan anonymously");
        }
        finally
        {
            if (Directory.Exists(repoRoot))
            {
                Directory.Delete(repoRoot, recursive: true);
            }
        }
    }
}
