using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security.NetworkTrust;

/// <summary>A connection that is already open is not checked again, so it must not be reused for long.</summary>
public sealed class OpenConnectionScreeningTests
{
    private const string ClientName = "screened";

    private readonly ChangingGuard _guard = new();

    [Test]
    public async Task TheSeam_LimitsHowLongAConnectionIsReused()
    {
        await using var provider = Provider();

        await Assert.That(Primary(provider).PooledConnectionLifetime)
            .IsEqualTo(CredentialSafeHttpClientBuilderExtensions.ConnectionReuseLimit);
    }

    [Test]
    public async Task ARemovedAddress_IsRefusedOnceTheOpenConnectionIsTooOldToReuse()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var stop = new CancellationTokenSource();
        var server = AnswerAsync(listener, stop.Token);
        var url = new Uri($"http://nexus.corp.example:{((IPEndPoint)listener.LocalEndpoint).Port}/");
        await using var provider = Provider();
        Primary(provider).PooledConnectionLifetime = TimeSpan.FromMilliseconds(50);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        using var whileListed = await client.GetAsync(url, stop.Token);
        _guard.Allows = false;
        await Task.Delay(TimeSpan.FromMilliseconds(500), stop.Token);

        await Assert.That(whileListed.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var refusal = await Assert.That(async () => await client.GetAsync(url, stop.Token)).Throws<HttpRequestException>();
        await Assert.That(refusal?.InnerException).IsTypeOf<PublicAddressBlockedException>();
        await stop.CancelAsync();
        await server;
    }

    private ServiceProvider Provider()
    {
        var services = new ServiceCollection().AddLogging().AddSingleton<IPublicAddressGuard>(_guard);
        services.AddHttpClient(ClientName).AddCredentialSafeRedirects(namedBy: HostNamedBy.Tenant);
        return services.BuildServiceProvider();
    }

    private static SocketsHttpHandler Primary(IServiceProvider provider) =>
        HttpMessageHandlerChain.ResolvePrimaryHandler(
            provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(ClientName));

    /// <summary>Answers every request on the one connection it takes, and never closes it itself.</summary>
    private static async Task AnswerAsync(TcpListener listener, CancellationToken ct)
    {
        try
        {
            using var connection = await listener.AcceptTcpClientAsync(ct);
            using var reader = new StreamReader(connection.GetStream());
            while (await reader.ReadLineAsync(ct) is { } line)
            {
                if (line.Length == 0)
                    await connection.GetStream().WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n"u8.ToArray(), ct);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
    }

    private sealed class ChangingGuard : IPublicAddressGuard
    {
        public bool Allows { get; set; } = true;

        public ValueTask<AddressScreeningVerdict> ScreenAsync(
            string host, ScreeningLevel level, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Allows
                ? new AddressScreeningVerdict(AddressScreeningOutcome.Allowed, [IPAddress.Loopback])
                : new AddressScreeningVerdict(AddressScreeningOutcome.Blocked, []));

        public ValueTask<bool> SurvivesScreeningAsync(
            string url, ScreeningLevel level, CancellationToken cancellationToken) => ValueTask.FromResult(Allows);
    }
}
