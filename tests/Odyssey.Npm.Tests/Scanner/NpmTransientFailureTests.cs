using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Scanner.Tests;

/// <summary>
/// Both npm clients retry a dropped connection, a timed-out attempt and a 408, as they do a 429 or a
/// 5xx.
/// </summary>
public sealed class NpmTransientFailureTests
{
    private const string Registry = NpmEcosystem.DefaultRegistryUrl;
    private const string PackumentJson = """{"name":"lodash","dist-tags":{"latest":"4.17.21"}}""";
    private const string SearchJson = """{"objects":[{"package":{"name":"lodash","version":"4.17.21"}}]}""";

    private static readonly IOptions<NpmScannerOptions> NoDelay =
        Options.Create(new NpmScannerOptions { RetryDelayBaseMs = 0, MaxRetryAttempts = 3 });

    [Test]
    [Arguments("connection")]
    [Arguments("timeout")]
    [Arguments("408")]
    public async Task GetFullPackumentAsync_FirstAttemptFailsTransiently_RetriesAndSucceeds(string failure)
    {
        var handler = FailsOnceThen(failure, PackumentJson);
        var client = new NpmRegistryClient(new HttpClient(handler), NullLogger<NpmRegistryClient>.Instance, NoDelay);

        var result = await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result?.Name).IsEqualTo("lodash");
        await Assert.That(handler.SendCount).IsEqualTo(2);
    }

    [Test]
    [Arguments("connection")]
    [Arguments("timeout")]
    [Arguments("408")]
    public async Task SearchAsync_FirstAttemptFailsTransiently_RetriesAndSucceeds(string failure)
    {
        var handler = FailsOnceThen(failure, SearchJson);
        var registry = new NpmRegistryClient(new HttpClient(new CountingHandler()), NullLogger<NpmRegistryClient>.Instance, NoDelay);
        var client = new NpmSearchClient(new HttpClient(handler), registry, NullLogger<NpmSearchClient>.Instance, NoDelay);

        var results = await client.SearchAsync(Registry, "lodash", take: 20, AuthCredential.None, CancellationToken.None);

        await Assert.That(results.Select(r => r.PackageId)).IsEquivalentTo(["lodash"]);
        await Assert.That(handler.SendCount).IsEqualTo(2);
    }

    [Test]
    public async Task GetFullPackumentAsync_ConnectionKeepsFailing_ThrowsAfterTheLastRetry()
    {
        var handler = new ThrowingHandler(() => new HttpRequestException("connection reset"));
        var client = new NpmRegistryClient(new HttpClient(handler), NullLogger<NpmRegistryClient>.Instance, NoDelay);

        await Assert.That(() => client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>();
        await Assert.That(handler.SendCount).IsEqualTo(NoDelay.Value.MaxRetryAttempts + 1);
    }

    [Test]
    public async Task GetFullPackumentAsync_CallerCancels_DoesNotRetry()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var handler = new ThrowingHandler(() => new OperationCanceledException(cancelled.Token));
        var client = new NpmRegistryClient(new HttpClient(handler), NullLogger<NpmRegistryClient>.Instance, NoDelay);

        await Assert.That(() => client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, cancelled.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(handler.SendCount).IsLessThanOrEqualTo(1);
    }

    [Test]
    [Arguments(NpmScannerServiceCollectionExtensions.RegistryClientName)]
    [Arguments(NpmScannerServiceCollectionExtensions.SearchClientName)]
    public async Task AddNpmScanner_Client_TakesTheConfiguredAttemptTimeout(string clientName)
    {
        await using var provider = new ServiceCollection()
            .AddNpmScanner()
            .Configure<NpmScannerOptions>(o => o.RequestTimeoutSeconds = 7)
            .BuildServiceProvider();
        var options = provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(clientName);
        using var client = new HttpClient(new CountingHandler());

        foreach (var configure in options.HttpClientActions)
            configure(client);

        await Assert.That(client.Timeout).IsEqualTo(TimeSpan.FromSeconds(7));
    }

    /// <summary>
    /// Fails the first send as <paramref name="failure"/> says, then answers 200 with <paramref
    /// name="json"/>.
    /// </summary>
    private static StubHandler FailsOnceThen(string failure, string json)
    {
        var sends = 0;
        return new StubHandler(_ => ++sends > 1
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
            : failure switch
            {
                "connection" => throw new HttpRequestException("connection reset"),
                "timeout" => throw new TaskCanceledException("attempt timed out", new TimeoutException()),
                "408" => new HttpResponseMessage(HttpStatusCode.RequestTimeout),
                _ => throw new ArgumentOutOfRangeException(nameof(failure)),
            });
    }
}
