using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner.Tests.Fakes;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmRegistryClientRateLimitingTests
{
    private const string Registry = NpmEcosystem.DefaultRegistryUrl;
    private const string PackumentJson = """{"name":"lodash","dist-tags":{"latest":"4.17.21"}}""";
    private const int FailsEveryAttempt = 99;

    private static NpmRegistryClient CreateClient(
        HttpMessageHandler handler,
        NpmScannerOptions? options = null)
    {
        var opts = Options.Create(options ?? new NpmScannerOptions
        {
            RetryDelayBaseMs = 0,
            MaxRetryAttempts = 3,
            MaxConcurrentRequests = 5
        });
        return new NpmRegistryClient(new HttpClient(handler), NullLogger<NpmRegistryClient>.Instance, opts);
    }

    [Test]
    public async Task GetFullPackumentAsync_On429_RetriesAndSucceeds()
    {
        const int failCount = 2;
        var handler = new FakeRateLimitingNpmHandler(
            failStatusCode: HttpStatusCode.TooManyRequests,
            failCount: failCount,
            successBody: PackumentJson,
            retryAfterSeconds: "0");
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Name).IsEqualTo("lodash");
        await Assert.That(handler.TotalCallCount).IsEqualTo(failCount + 1);
    }

    [Test]
    public async Task GetFullPackumentAsync_On503_RetriesAndSucceeds()
    {
        var handler = new FakeRateLimitingNpmHandler(
            failStatusCode: HttpStatusCode.ServiceUnavailable,
            failCount: 1,
            successBody: PackumentJson,
            retryAfterSeconds: "0");
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(handler.TotalCallCount).IsEqualTo(2);
    }

    [Test]
    public async Task GetFullPackumentAsync_On5xx_RetriesAndSucceeds()
    {
        var handler = new FakeRateLimitingNpmHandler(
            failStatusCode: HttpStatusCode.InternalServerError,
            failCount: 1,
            successBody: PackumentJson);
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(handler.TotalCallCount).IsEqualTo(2);
    }

    [Test]
    public async Task GetFullPackumentAsync_ExceedsMaxRetries_ThrowsHttpRequestException()
    {
        var handler = new FakeRateLimitingNpmHandler(
            failStatusCode: HttpStatusCode.TooManyRequests,
            failCount: FailsEveryAttempt,
            successBody: PackumentJson,
            retryAfterSeconds: "0");
        var client = CreateClient(handler, new NpmScannerOptions
        {
            RetryDelayBaseMs = 0,
            MaxRetryAttempts = 3,
            MaxConcurrentRequests = 5
        });

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None));
    }

    [Test]
    public async Task GetFullPackumentAsync_ExceedsMaxRetries_MakesExactlyMaxAttemptsRequests()
    {
        var handler = new FakeRateLimitingNpmHandler(
            failStatusCode: HttpStatusCode.TooManyRequests,
            failCount: FailsEveryAttempt,
            successBody: PackumentJson,
            retryAfterSeconds: "0");
        var options = new NpmScannerOptions { RetryDelayBaseMs = 0, MaxRetryAttempts = 3, MaxConcurrentRequests = 5 };
        var client = CreateClient(handler, options);

        try { await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None); }
        catch (HttpRequestException) { }

        const int firstAttempt = 1;
        await Assert.That(handler.TotalCallCount).IsEqualTo(firstAttempt + options.MaxRetryAttempts);
    }

    [Test]
    public async Task GetFullPackumentAsync_WithRetryAfterHeader_RetriesAfterDelay()
    {
        var handler = new FakeRateLimitingNpmHandler(
            failStatusCode: HttpStatusCode.TooManyRequests,
            failCount: 1,
            successBody: PackumentJson,
            retryAfterSeconds: "0");
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(handler.TotalCallCount).IsEqualTo(2);
    }

    [Test]
    public async Task GetFullPackumentAsync_WithRateLimitRemainingHeader_DoesNotThrow()
    {
        var handler = new FakeRateLimitingNpmHandler(
            failStatusCode: HttpStatusCode.TooManyRequests,
            failCount: 0,
            successBody: PackumentJson,
            retryAfterSeconds: null,
            rateLimitRemainingValue: "42");
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
    }
}
