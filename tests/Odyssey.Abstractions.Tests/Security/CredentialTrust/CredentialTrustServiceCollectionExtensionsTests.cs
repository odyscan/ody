using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class CredentialTrustServiceCollectionExtensionsTests
{
    [Test]
    public async Task AddCredentialTrustPolicy_Alone_ResolvesAPolicyThatTrustsNoRepoNamedHost()
    {
        using var provider = new ServiceCollection().AddCredentialTrustPolicy().BuildServiceProvider();

        var policy = provider.GetRequiredService<CredentialTrustPolicy>();

        await Assert.That(policy.Evaluate(new Uri("https://nexus.corp/"), declaredOutOfRepo: false))
            .IsEqualTo(CredentialTrustDenial.UntrustedHost);
    }

    [Test]
    public async Task AddCredentialTrustPolicy_AfterAnAllowlistWasRegistered_KeepsThatAllowlist()
    {
        var allowlist = CredentialHostAllowlist.Parse(["nexus.corp"]);
        using var provider = new ServiceCollection()
            .AddSingleton(allowlist)
            .AddCredentialTrustPolicy()
            .BuildServiceProvider();

        await Assert.That(provider.GetServices<CredentialHostAllowlist>().Single()).IsSameReferenceAs(allowlist);
        await Assert.That(provider.GetRequiredService<CredentialTrustPolicy>()
                .Evaluate(new Uri("https://nexus.corp/"), declaredOutOfRepo: false))
            .IsEqualTo(CredentialTrustDenial.None);
    }
}
