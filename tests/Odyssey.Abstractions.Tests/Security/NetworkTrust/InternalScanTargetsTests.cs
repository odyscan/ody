using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;

namespace Odyssey.Abstractions.Tests.Security.NetworkTrust;

/// <summary>
/// What may be listed, what a listed range opens, and what it never opens: a floor address inside it, a
/// feed-named host, or a second address the host also resolves to.
/// </summary>
public sealed class InternalScanTargetsTests
{
    [Test]
    [Arguments("10.20.0.5/32")]
    [Arguments("10.0.0.0/8")]
    [Arguments("172.16.0.0/12")]
    [Arguments("192.168.40.0/24")]
    [Arguments("100.64.0.0/10")]
    [Arguments("fd12:3456::/32")]
    public async Task Parse_AcceptsARangeInsideTheListableSet(string entry)
    {
        await Assert.That(InternalScanTargets.Parse([entry]).Count).IsEqualTo(1);
    }

    [Test]
    [Arguments("0.0.0.0/0")]
    [Arguments("::/0")]
    [Arguments("127.0.0.0/8")]
    [Arguments("169.254.0.0/16")]
    [Arguments("fe80::/10")]
    [Arguments("8.8.8.8/32")]
    [Arguments("10.0.0.0/7", "it starts inside 10.0.0.0/8 but reaches past it")]
    public async Task Parse_RefusesARangeOutsideTheListableSet(string entry, string because = "")
    {
        var refusal = await Assert
            .That(() => InternalScanTargets.Parse([entry]))
            .Throws<ArgumentException>();

        await Assert.That(refusal!.Message).Contains(entry).Because(because);
    }

    [Test]
    public async Task Parse_RefusesAnEntryThatIsNotARange()
    {
        var refusal = await Assert
            .That(() => InternalScanTargets.Parse(["nexus.corp.example"]))
            .Throws<ArgumentException>();

        await Assert.That(refusal!.Message).Contains("nexus.corp.example");
    }

    [Test]
    public async Task Parse_OfNothing_ListsNothing()
    {
        await Assert.That(InternalScanTargets.Parse(null).Count).IsEqualTo(0);
        await Assert.That(InternalScanTargets.Parse([]).Count).IsEqualTo(0);
    }

    [Test]
    [Arguments("10.20.0.5", true)]
    [Arguments("::ffff:10.20.0.5", true)]
    [Arguments("10.21.0.5", false)]
    [Arguments("64:ff9b::a14:5", false, "a NAT64 spelling matches no listed range, so it is refused")]
    public async Task Contains_MatchesTheAddressAsSpelled(string address, bool expected, string because = "")
    {
        var targets = InternalScanTargets.Parse(["10.20.0.0/16"]);

        await Assert.That(targets.Contains(IPAddress.Parse(address))).IsEqualTo(expected).Because(because);
    }

    [Test]
    [Arguments("10.20.0.5", AddressScreeningOutcome.Allowed)]
    [Arguments("10.21.0.5", AddressScreeningOutcome.Blocked)]
    [Arguments("127.0.0.1", AddressScreeningOutcome.Blocked)]
    [Arguments("8.8.8.8", AddressScreeningOutcome.Allowed)]
    public async Task AtPublicOrListed_OnlyAListedInternalAddressIsReached(
        string address, AddressScreeningOutcome expected)
    {
        var verdict = await Guard("10.20.0.0/16")
            .ScreenAsync(address, ScreeningLevel.PublicOrListed, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(expected);
    }

    [Test]
    [Arguments("100.64.0.0/10", "100.100.100.200")]
    [Arguments("fc00::/7", "fd00:ec2::254")]
    public async Task AtPublicOrListed_AFloorAddressInsideAListedRangeIsStillRefused(
        string listed, string address)
    {
        var verdict = await Guard(listed)
            .ScreenAsync(address, ScreeningLevel.PublicOrListed, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked)
            .Because("both are cloud metadata endpoints inside a range an operator might list");
    }

    [Test]
    public async Task AtPublicOnly_AListedAddressIsStillRefused()
    {
        var verdict = await Guard("10.20.0.0/16")
            .ScreenAsync("10.20.0.5", ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked)
            .Because("a feed-named host is screened at PublicOnly, so a hostile feed cannot use the list");
    }

    [Test]
    public async Task AtPublicOrListed_AHostResolvingPartlyOutsideTheListIsRefused()
    {
        var guard = Guard("10.20.0.0/16",
            (_, _) => Task.FromResult<IPAddress[]>(
                [IPAddress.Parse("10.20.0.5"), IPAddress.Parse("10.21.0.5")]));

        var verdict = await guard.ScreenAsync(
            "nexus.corp.example", ScreeningLevel.PublicOrListed, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked);
    }

    [Test]
    public async Task TheRegisteredGuard_ReadsTheListedRanges()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddInternalScanTargets(["10.20.0.0/16"])
            .AddPublicAddressGuard()
            .BuildServiceProvider();

        var verdict = await provider.GetRequiredService<IPublicAddressGuard>()
            .ScreenAsync("10.20.0.5", ScreeningLevel.PublicOrListed, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Allowed);
    }

    [Test]
    [Arguments("10.0.0.0/8", "10.0.0.0", "10.255.255.255", "9.255.255.255", "11.0.0.0")]
    [Arguments("172.16.0.0/12", "172.16.0.0", "172.31.255.255", "172.15.255.255", "172.32.0.0")]
    [Arguments("192.168.0.0/16", "192.168.0.0", "192.168.255.255", "192.167.255.255", "192.169.0.0")]
    [Arguments("100.64.0.0/10", "100.64.0.0", "100.127.255.255", "100.63.255.255", "100.128.0.0")]
    [Arguments("fc00::/7", "fc00::", "fdff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", "fbff::", "fe00::")]
    public async Task TheListableSet_MatchesWhatTheClassifierCallsInternal(
        string listable, string first, string last, string below, string above)
    {
        await Assert.That(InternalScanTargets.Parse([listable]).Count).IsEqualTo(1);
        await Assert.That(IPAddress.Parse(first).IsInternalAddress()).IsTrue()
            .Because("a listable range the classifier did not call internal would open nothing");
        await Assert.That(IPAddress.Parse(last).IsInternalAddress()).IsTrue();

        await Assert.That(IPAddress.Parse(below).IsInternalAddress()).IsFalse();
        await Assert.That(IPAddress.Parse(above).IsInternalAddress()).IsFalse();
    }

    [Test]
    [Arguments("10.0.0.0/8", "fd12::1")]
    [Arguments("fc00::/7", "10.0.0.5")]
    public async Task Contains_AnAddressFromTheOtherFamily_DoesNotMatch(string listed, string address)
    {
        await Assert
            .That(InternalScanTargets.Parse([listed]).Contains(IPAddress.Parse(address)))
            .IsFalse();
    }

    [Test]
    [Arguments("10.20.0.5/16", "10.20.0.0/16")]
    [Arguments("192.168.1.1/24", "192.168.1.0/24")]
    public async Task Parse_ARangeWithHostBitsSet_IsRefusedRatherThanSilentlyWidened(
        string entry, string wouldBecome)
    {
        var refusal = await Assert.That(() => InternalScanTargets.Parse([entry])).Throws<ArgumentException>();

        await Assert.That(refusal!.Message).Contains(wouldBecome)
            .Because("IPNetwork.TryParse would quietly read 10.20.0.5/16 as all of 10.20.0.0/16");
    }

    [Test]
    [Arguments("not-a-range")]
    [Arguments("10.20.0.0")]
    [Arguments("10.20.0.0/notanumber")]
    public async Task Parse_AnUnparsableEntry_NamesTheSyntax(string entry)
    {
        var refusal = await Assert.That(() => InternalScanTargets.Parse([entry])).Throws<ArgumentException>();

        await Assert.That(refusal!.Message).Contains("is not a CIDR range");
    }

    [Test]
    public async Task WideRanges_ReportsOnlyTheEntriesWiderThanASubnet()
    {
        var targets = InternalScanTargets.Parse(["10.20.0.5/32", "192.168.40.0/24", "10.0.0.0/8"]);

        await Assert.That(targets.WideRanges.Select(range => range.ToString())).IsEquivalentTo(["10.0.0.0/8"]);
    }

    [Test]
    public async Task AddInternalScanTargets_TwiceWithDifferentRanges_Throws()
    {
        var services = new ServiceCollection().AddInternalScanTargets(["10.20.0.0/16"]);

        await Assert.That(() => services.AddInternalScanTargets(["192.168.0.0/16"]))
            .Throws<InvalidOperationException>()
            .Because("registration order must not decide which list wins");
    }

    [Test]
    public async Task AddInternalScanTargets_TwiceWithTheSameRanges_Composes()
    {
        using var provider = new ServiceCollection()
            .AddInternalScanTargets(["10.20.0.0/16"])
            .AddInternalScanTargets(["10.20.0.0/16"])
            .BuildServiceProvider();

        await Assert.That(provider.GetRequiredService<InternalScanTargets>().Count).IsEqualTo(1);
    }

    [Test]
    public async Task AddInternalScanTargets_OneCommaSeparatedValue_ListsEachRange()
    {
        using var provider = new ServiceCollection()
            .AddInternalScanTargets(Configuration("10.20.0.5/32, 192.168.40.0/24,"))
            .BuildServiceProvider();

        var targets = provider.GetRequiredService<InternalScanTargets>();

        await Assert.That(targets.Ranges.Select(range => range.ToString()))
            .IsEquivalentTo(["10.20.0.5/32", "192.168.40.0/24"]);
    }

    [Test]
    public async Task AddInternalScanTargets_ACommaSeparatedEntryOutsideTheListableRanges_Throws()
    {
        var configuration = Configuration("10.20.0.5/32,8.8.8.8/32");

        await Assert.That(() => new ServiceCollection().AddInternalScanTargets(configuration))
            .Throws<ArgumentException>()
            .Because("each entry of the one-line form gets the checks of a listed entry");
    }

    [Test]
    public async Task AddInternalScanTargets_ABlankValue_ListsNothing()
    {
        using var provider = new ServiceCollection()
            .AddInternalScanTargets(Configuration(" "))
            .BuildServiceProvider();

        await Assert.That(provider.GetRequiredService<InternalScanTargets>().Count).IsEqualTo(0);
    }

    [Test]
    public async Task AddInternalScanTargets_BothAOneLineValueAndListedEntries_Throws()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
            [
                new(InternalScanTargets.ConfigurationKey, "10.20.0.5/32"),
                new($"{InternalScanTargets.ConfigurationKey}:0", "192.168.40.0/24"),
            ])
            .Build();

        var refusal = await Assert
            .That(() => new ServiceCollection().AddInternalScanTargets(configuration))
            .Throws<ArgumentException>()
            .Because("two sources quietly combined would open ranges the operator may think they replaced");

        await Assert.That(refusal!.Message).Contains("one form");
    }

    private static IConfiguration Configuration(string value) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection([new(InternalScanTargets.ConfigurationKey, value)])
            .Build();

    private static PublicAddressGuard Guard(
        string listed, Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null) =>
        new(NullLogger<PublicAddressGuard>.Instance,
            TimeProvider.System,
            resolver: resolver,
            internalScanTargets: InternalScanTargets.Parse([listed]));
}
