using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.NuGet.Scanner;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Output;
using Odyssey.Tests.Common;

namespace Odyssey.OpenCli.Tests.Commands;

/// <summary>The failure mapping every <c>search</c> and <c>details</c> handler shares.</summary>
public sealed class CommandStepNetworkTests
{
    private const string Registry = "https://registry.npmjs.org";
    private const string CredentialedRegistry = "https://deploy:s3cr3t@nexus.corp/repo/npm/";

    private readonly CapturingLogger _logger = new();
    private readonly StringWriter _error = new();

    [Test]
    public async Task TryReach_Success_ReturnsValueWithNoFailure()
    {
        var (failure, value) = await Step().TryReachAsync(Registry, "lodash",
            _ => Task.FromResult("lodash"), CancellationToken.None);

        await Assert.That(failure).IsNull();
        await Assert.That(value).IsEqualTo("lodash");
        await Assert.That(_error.ToString()).IsEmpty();
    }

    [Test]
    public async Task TryReach_NullResult_IsSuccessNotFailure()
    {
        var (failure, value) = await Step().TryReachAsync(Registry, "lodash",
            _ => Task.FromResult<string?>(null), CancellationToken.None);

        await Assert.That(failure).IsNull().Because("details reads null as \"not found\"");
        await Assert.That(value).IsNull();
    }

    [Test]
    public async Task TryReach_PassesTheCallersTokenToTheOperation()
    {
        using var cts = new CancellationTokenSource();
        var observed = CancellationToken.None;

        await Step().TryReachAsync(Registry, "lodash",
            token =>
            {
                observed = token;
                return Task.FromResult("lodash");
            },
            cts.Token);

        await Assert.That(observed).IsEqualTo(cts.Token)
            .Because("the request and the cancellation filter must share one token, "
                + "or Ctrl+C reads as a network failure");
    }

    [Test]
    public async Task TryReach_Cancellation_RethrowsAndWritesNothing()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(async () => await Step().TryReachAsync<string>(Registry, "lodash",
                token => throw new OperationCanceledException(token),
                cts.Token))
            .ThrowsExactly<OperationCanceledException>();

        await Assert.That(_error.ToString()).IsEmpty();
    }

    [Test]
    public async Task TryReach_NetworkFailureAfterCancellation_IsReportedAsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(async () => await Step().TryReachAsync<string>(Registry, "lodash",
                _ => throw new HttpRequestException("connection reset"),
                cts.Token))
            .ThrowsExactly<OperationCanceledException>()
            .Because("Ctrl+C mid-request often surfaces as a socket read failure, not OperationCanceledException");

        await Assert.That(_error.ToString()).IsEmpty();
    }

    [Test]
    public async Task TryReach_HttpClientTimeout_ReturnsNetworkError()
    {
        var (failure, _) = await Step().TryReachAsync<string>(Registry, "lodash",
            _ => throw new TaskCanceledException(
                "The operation was canceled.",
                new TimeoutException("The request was canceled due to the configured HttpClient.Timeout.")),
            CancellationToken.None);

        await Assert.That(failure).IsEqualTo(ExitCodes.NetworkError)
            .Because("HttpClient reports its own timeout as a TaskCanceledException wrapping a TimeoutException, "
                + "with the caller's token untouched");
        await Assert.That(_error.ToString()).Contains("timed out reaching");
        await Assert.That(_logger.Messages(LogLevel.Error).ToList().Count).IsGreaterThan(0);
    }

    /// <summary>
    /// ReadFromJsonAsync throws NotSupportedException on a non-JSON body, such as a proxy's HTML error page.
    /// </summary>
    [Test]
    public async Task TryReach_EitherEcosystemsNetworkFailures_ReturnNetworkError()
    {
        Exception[] thrown =
        [
            new HttpRequestException("connection refused"),
            new JsonException("unexpected character at line 1"),
            new NotSupportedException("The provided ContentType is not supported; supported: 'application/json'."),
        ];

        foreach (var exception in thrown)
        {
            var error = new StringWriter();

            var (failure, _) = await new CommandStep(_logger, OutputContext.Text(TextWriter.Null, error), "search npm")
                .TryReachAsync<string>(Registry, "lodash", _ => throw exception, CancellationToken.None);

            await Assert.That(failure).IsEqualTo(ExitCodes.NetworkError);
            await Assert.That(error.ToString()).Contains(exception.Message);
        }
    }

    [Test]
    public async Task TryReach_CredentialedRegistry_IsRedactedOnEveryFailurePath()
    {
        Exception[] thrown =
        [
            new HttpRequestException("connection refused"),
            new TaskCanceledException("canceled", new TimeoutException("HttpClient.Timeout")),
        ];

        foreach (var exception in thrown)
        {
            var logger = new CapturingLogger();
            var error = new StringWriter();

            await new CommandStep(logger, OutputContext.Text(TextWriter.Null, error), "search npm")
                .TryReachAsync<string>(CredentialedRegistry, "lodash", _ => throw exception, CancellationToken.None);

            await Assert.That(error.ToString()).DoesNotContain("s3cr3t")
                .Because("a private feed URL can carry a token");
            await Assert.That(error.ToString()).Contains("nexus.corp");
            await Assert.That(string.Join('\n', logger.Messages(LogLevel.Error))).DoesNotContain("s3cr3t")
                .Because("the log is exported to telemetry backends");
        }
    }

    [Test]
    public async Task TryReach_CredentialInsideFailureMessage_IsRedacted()
    {
        await Step().TryReachAsync<string>(Registry, "lodash",
            _ => throw new HttpRequestException(
                "Unable to load the service index for source https://deploy:s3cr3t@nexus.corp/v3/index.json."),
            CancellationToken.None);

        await Assert.That(_error.ToString()).DoesNotContain("s3cr3t")
            .Because("a client may repeat the URL in its own message");
        await Assert.That(_error.ToString()).Contains("nexus.corp");
        await Assert.That(_logger.Entries.Any(e => e.Exception?.Message.Contains("s3cr3t") == true))
            .IsFalse().Because("logging the exception would export its unredacted message");
    }

    [Test]
    public async Task TryReach_FeedMissingAResource_BlamesTheFeedNotTheNetwork()
    {
        var (failure, _) = await Step().TryReachAsync<string>(Registry, "lodash",
            _ => throw new NuGetFeedCapabilityException(
                "The feed at 'https://nexus.corp/v3/index.json' does not expose a SearchQueryService resource."),
            CancellationToken.None);

        await Assert.That(failure).IsEqualTo(ExitCodes.NetworkError);
        await Assert.That(_error.ToString()).Contains("does not expose a SearchQueryService");
        await Assert.That(_error.ToString()).DoesNotContain("failed to reach")
            .Because("a registration-only mirror answers; it just has no search endpoint");
    }

    [Test]
    public async Task TryReach_WrongFactoryBug_Propagates()
    {
        await Assert.That(async () => await Step().TryReachAsync<string>(Registry, "lodash",
                _ => throw new InvalidOperationException("SearchAsync requires a PackageSearchResource."),
                CancellationToken.None))
            .ThrowsExactly<InvalidOperationException>()
            .Because("NuGetSearchClient throws InvalidOperationException only on our own bug, not the registry's");
    }

    [Test]
    public async Task TryReach_UnclassifiedException_Propagates()
    {
        await Assert.That(async () => await Step().TryReachAsync<string>(Registry, "lodash",
                _ => throw new InvalidCastException("boom"),
                CancellationToken.None))
            .ThrowsExactly<InvalidCastException>()
            .Because("anything off the network list is our own bug");
    }

    public static IEnumerable<Func<(Exception Thrown, string Error, string Log, bool LogsTheException)>> FailurePaths() =>
    [
        () => (new TaskCanceledException("canceled", new TimeoutException("HttpClient.Timeout")),
            "ody search npm: timed out reaching https://registry.npmjs.org.",
            "ody search npm timed out reaching https://registry.npmjs.org for lodash.",
            true),
        () => (new NuGetFeedCapabilityException("The feed has no SearchQueryService."),
            "ody search npm: The feed has no SearchQueryService.",
            "ody search npm cannot use https://registry.npmjs.org for lodash: The feed has no SearchQueryService.",
            false),
        () => (new HttpRequestException("connection refused"),
            "ody search npm: failed to reach https://registry.npmjs.org: connection refused",
            "ody search npm failed to reach https://registry.npmjs.org for lodash: HttpRequestException: connection refused",
            false),
    ];

    [Test]
    [MethodDataSource(nameof(FailurePaths))]
    public async Task TryReach_EachFailurePath_WritesAndLogsItsText(
        Exception thrown, string expectedError, string expectedLog, bool logsTheException)
    {
        await Step().TryReachAsync<string>(Registry, "lodash", _ => throw thrown, CancellationToken.None);

        var entry = _logger.Entries.Single();
        await Assert.That(_error.ToString().TrimEnd()).IsEqualTo(expectedError);
        await Assert.That(entry.Level).IsEqualTo(LogLevel.Error);
        await Assert.That(entry.Message).IsEqualTo(expectedLog);
        await Assert.That(entry.Exception is not null).IsEqualTo(logsTheException);
    }

    private CommandStep Step() => new(_logger, OutputContext.Text(TextWriter.Null, _error), "search npm");
}
