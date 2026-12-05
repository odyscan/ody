using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security.NetworkTrust;

public sealed class PublicAddressGuardTests
{
    private const string CachedHost = "cache.example.com";

    private static PublicAddressGuard CreateGuard() =>
        new(NullLogger<PublicAddressGuard>.Instance, TimeProvider.System);

    private static PublicAddressGuard CountingGuard(
        Action onLookup,
        IPAddress? address = null,
        TimeProvider? time = null) =>
        new(
            NullLogger<PublicAddressGuard>.Instance,
            time ?? TimeProvider.System,
            (_, _) =>
            {
                onLookup();
                return Task.FromResult<IPAddress[]>([address ?? IPAddress.Parse("8.8.8.8")]);
            });

    [Test]
    [Arguments("ftp://example.com/x")]
    [Arguments("file:///etc/passwd")]
    [Arguments("gopher://example.com/")]
    [Arguments("not-a-url")]
    [Arguments("/relative/path")]
    public async Task SurvivesScreeningAsync_NonHttpScheme_IsRefused(string url)
    {
        var routable = await CreateGuard().SurvivesScreeningAsync(url, ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(routable).IsFalse();
    }

    [Test]
    [Arguments("http://127.0.0.1/admin")]
    [Arguments("http://169.254.169.254/latest/meta-data/")]
    [Arguments("http://10.0.0.5/internal")]
    [Arguments("http://192.168.1.1/")]
    [Arguments("http://172.16.0.1/")]
    [Arguments("http://[::1]/")]
    [Arguments("http://0.0.0.0/")]
    [Arguments("http://100.64.0.1/")]
    public async Task SurvivesScreeningAsync_InternalLiteralAddress_IsRefused(string url)
    {
        var routable = await CreateGuard().SurvivesScreeningAsync(url, ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(routable).IsFalse();
    }

    [Test]
    [Arguments("http://8.8.8.8/")]
    [Arguments("https://1.1.1.1/")]
    [Arguments("http://[2001:4860:4860::8888]/")]
    [Arguments("https://[2606:4700:4700::1111]/")]
    public async Task SurvivesScreeningAsync_PublicLiteralAddress_IsAllowed(string url)
    {
        var routable = await CreateGuard().SurvivesScreeningAsync(url, ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(routable).IsTrue()
            .Because("Uri.Host keeps an IPv6 literal's brackets, which would send it to the resolver and fail");
    }

    [Test]
    public async Task SurvivesScreeningAsync_UnresolvableHost_IsRefused()
    {
        var routable = await CreateGuard()
            .SurvivesScreeningAsync("https://odyssey-does-not-exist.invalid/x", ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(routable).IsFalse()
            .Because("the .invalid TLD never resolves (RFC 2606)");
    }

    [Test]
    public async Task ScreenAsync_HostThatResolvesToNoAddresses_IsBlocked()
    {
        var guard = new PublicAddressGuard(
            NullLogger<PublicAddressGuard>.Instance, TimeProvider.System,
            resolver: (_, _) => Task.FromResult<IPAddress[]>([]));

        var verdict = await guard.ScreenAsync(CachedHost, ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked);
    }

    [Test]
    public async Task ScreenAsync_RepeatedHost_IsAnsweredFromCache()
    {
        var lookups = 0;
        var guard = CountingGuard(() => lookups++);

        await guard.ScreenAsync(CachedHost, ScreeningLevel.PublicOnly, CancellationToken.None);
        await guard.ScreenAsync(CachedHost, ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(lookups).IsEqualTo(1)
            .Because("the host is a name, since a literal is screened without a lookup");
    }

    [Test]
    public async Task ScreenAsync_RepeatedInternalHost_StaysRefused()
    {
        var lookups = 0;
        var guard = CountingGuard(() => lookups++, IPAddress.Loopback);

        await guard.ScreenAsync(CachedHost, ScreeningLevel.PublicOnly, CancellationToken.None);
        var second = await guard.ScreenAsync(CachedHost, ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(second.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked);
        await Assert.That(lookups).IsEqualTo(1);
    }

    [Test]
    public async Task ScreenAsync_SameHostAtTwoLevels_SharesOneLookupAndStillDisagrees()
    {
        var lookups = 0;
        var guard = new PublicAddressGuard(
            NullLogger<PublicAddressGuard>.Instance, TimeProvider.System,
            resolver: (_, _) =>
            {
                lookups++;
                return Task.FromResult<IPAddress[]>([IPAddress.Parse("10.20.0.5")]);
            },
            internalScanTargets: InternalScanTargets.Parse(["10.20.0.0/16"]));

        var listed = await guard.ScreenAsync(CachedHost, ScreeningLevel.PublicOrListed, CancellationToken.None);
        var feed = await guard.ScreenAsync(CachedHost, ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(listed.Outcome).IsEqualTo(AddressScreeningOutcome.Allowed);
        await Assert.That(feed.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked)
            .Because("the lookup is cached, not the verdict, so a listed range opens for one level and not another");
        await Assert.That(lookups).IsEqualTo(1);
    }

    [Test]
    public async Task ScreenAsync_AfterTheCacheWindow_ResolvesAgain()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var lookups = 0;
        var guard = CountingGuard(() => lookups++, time: time);

        await guard.ScreenAsync(CachedHost, ScreeningLevel.PublicOnly, CancellationToken.None);
        time.Advance(TimeSpan.FromMinutes(5));
        var second = await guard.ScreenAsync(CachedHost, ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(lookups).IsEqualTo(2);
        await Assert.That(second.Outcome).IsEqualTo(AddressScreeningOutcome.Allowed);
    }

    [Test]
    public async Task PublicAddressBlockedException_NamesTheRefusedHost()
    {
        var exception = new PublicAddressBlockedException("metadata.internal");

        await Assert.That(exception.Host).IsEqualTo("metadata.internal");
        await Assert.That(exception.Message).Contains("metadata.internal");
    }

    [Test]
    public async Task ScreenAsync_HostResolvingToAnInternalAddress_IsBlocked()
    {
        var verdict = await CreateGuard().ScreenAsync("127.0.0.1", ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked)
            .Because("an internal address and a failed lookup must stay apart, so a DNS blip is retried");
        await Assert.That(verdict.Addresses).IsEmpty();
    }

    [Test]
    public async Task ScreenAsync_PublicHost_IsAllowedAndCarriesTheVettedAddresses()
    {
        var verdict = await CreateGuard().ScreenAsync("8.8.8.8", ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Allowed);
        await Assert.That(verdict.Addresses).IsNotEmpty();
        await Assert.That(verdict.Addresses.All(ip => !ip.IsInternalAddress())).IsTrue();
    }

    [Test]
    public async Task ScreenAsync_LookupFailure_IsReportedAsResolutionFailedNotBlocked()
    {
        var guard = new PublicAddressGuard(
            NullLogger<PublicAddressGuard>.Instance, TimeProvider.System,
            resolver: (_, _) => throw new SocketException((int)SocketError.TryAgain));

        var verdict = await guard.ScreenAsync("flaky.example.com", ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.ResolutionFailed);
    }

    [Test]
    public async Task ScreenAsync_BlankHost_IsBlockedRatherThanAResolutionFailure()
    {
        var verdict = await CreateGuard().ScreenAsync("   ", ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked);
    }

    [Test]
    public async Task ScreenAsync_LookupFailure_IsNotCachedSoRecoveryIsImmediate()
    {
        var failing = true;
        var lookups = 0;
        var guard = new PublicAddressGuard(
            NullLogger<PublicAddressGuard>.Instance, TimeProvider.System,
            resolver: (_, _) =>
            {
                lookups++;
                return failing
                    ? throw new SocketException((int)SocketError.TryAgain)
                    : Task.FromResult<IPAddress[]>([IPAddress.Parse("8.8.8.8")]);
            });

        var first = await guard.ScreenAsync("flaky.example.com", ScreeningLevel.PublicOnly, CancellationToken.None);
        failing = false;
        var second = await guard.ScreenAsync("flaky.example.com", ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(first.Outcome).IsEqualTo(AddressScreeningOutcome.ResolutionFailed);
        await Assert.That(second.Outcome).IsEqualTo(AddressScreeningOutcome.Allowed)
            .Because("on this shared singleton, a cached failure would refuse the host for every scan");
        await Assert.That(lookups).IsEqualTo(2);
    }

    [Test]
    public async Task ScreenAsync_MoreHostsThanTheCacheHolds_DoesNotGrowWithoutBound()
    {
        var lookups = 0;
        var guard = new PublicAddressGuard(
            NullLogger<PublicAddressGuard>.Instance, TimeProvider.System,
            resolver: (_, _) =>
            {
                lookups++;
                return Task.FromResult<IPAddress[]>([IPAddress.Parse("8.8.8.8")]);
            });

        for (var i = 0; i <= PublicAddressGuard.MaxCacheEntries; i++)
            await guard.ScreenAsync($"host-{i}.example.com", ScreeningLevel.PublicOnly, CancellationToken.None);

        var lookupsBeforeReQuery = lookups;
        await guard.ScreenAsync("host-0.example.com", ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(lookups).IsEqualTo(lookupsBeforeReQuery + 1)
            .Because("hosts come from untrusted input, so an unbounded cache would leak memory");
    }
}
