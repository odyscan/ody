using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Odyssey.Abstractions.Security.NetworkTrust;

namespace Odyssey.Abstractions.Tests.Security.NetworkTrust;

public sealed class PublicAddressConnectCallbackTests
{
    [Test]
    public async Task For_AHostWhoseLookupFailed_ThrowsHostResolutionFailed()
    {
        var callback = PublicAddressConnectCallback.For(
            new FixedVerdictGuard(AddressScreeningOutcome.ResolutionFailed, []), ScreeningLevel.PublicOnly);

        await Assert.That(async () => await callback(ContextFor("feed.example", 443), CancellationToken.None))
            .Throws<HostResolutionFailedException>();
    }

    [Test]
    public async Task For_AnAllowedHost_ReturnsAStreamConnectedToTheScreenedAddress()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var callback = PublicAddressConnectCallback.For(AllowsLoopback(), ScreeningLevel.PublicOnly);

        await using var stream = await callback(ContextFor("feed.example", port), CancellationToken.None);
        using var accepted = await listener.AcceptTcpClientAsync();

        await Assert.That(((NetworkStream)stream).Socket.Connected).IsTrue();
    }

    /// <summary>The port is bound but never listening, so no parallel test can take it and a connect is refused.</summary>
    [Test]
    public async Task For_AnAllowedHostWithNothingListening_ThrowsTheSocketError()
    {
        using var placeholder = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        placeholder.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)placeholder.LocalEndPoint!).Port;
        var callback = PublicAddressConnectCallback.For(AllowsLoopback(), ScreeningLevel.PublicOnly);

        await Assert.That(async () => await callback(ContextFor("feed.example", port), CancellationToken.None))
            .Throws<SocketException>();
    }

    private static FixedVerdictGuard AllowsLoopback() =>
        new(AddressScreeningOutcome.Allowed, [IPAddress.Loopback]);

    /// <summary>Only SocketsHttpHandler builds this context, and its constructor is internal.</summary>
    private static SocketsHttpConnectionContext ContextFor(string host, int port) =>
        (SocketsHttpConnectionContext)Activator.CreateInstance(
            typeof(SocketsHttpConnectionContext),
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            [new DnsEndPoint(host, port), new HttpRequestMessage(HttpMethod.Get, $"https://{host}:{port}/"), 0L],
            culture: null)!;

    private sealed class FixedVerdictGuard(AddressScreeningOutcome outcome, IReadOnlyList<IPAddress> addresses)
        : IPublicAddressGuard
    {
        public ValueTask<AddressScreeningVerdict> ScreenAsync(
            string host, ScreeningLevel level, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AddressScreeningVerdict(outcome, addresses));

        public ValueTask<bool> SurvivesScreeningAsync(
            string url, ScreeningLevel level, CancellationToken cancellationToken) =>
            ValueTask.FromResult(outcome is AddressScreeningOutcome.Allowed);
    }
}
