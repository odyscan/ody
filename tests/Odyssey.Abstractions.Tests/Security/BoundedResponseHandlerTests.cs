using System.Net;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security;

public sealed partial class BoundedResponseHandlerTests
{
    private const int Cap = 1024;

    [Test]
    public async Task BodyUnderCap_ReadsNormally()
    {
        using var invoker = CreateInvoker(new EndlessHandler(totalBytes: 512), Cap);
        using var request = Get();

        using var response = await invoker.SendAsync(request, CancellationToken.None);
        var body = await response.Content.ReadAsStringAsync();

        await Assert.That(body.Length).IsEqualTo(512);
    }

    [Test]
    public async Task BodyExactlyAtCap_ReadsNormally()
    {
        using var invoker = CreateInvoker(new EndlessHandler(totalBytes: Cap), Cap);
        using var request = Get();

        using var response = await invoker.SendAsync(request, CancellationToken.None);
        var body = await response.Content.ReadAsStringAsync();

        await Assert.That(body.Length).IsEqualTo(Cap);
    }

    [Test]
    public async Task DeclaredLengthExactlyAtCap_IsNotRefused()
    {
        using var invoker = CreateInvoker(new EndlessHandler(totalBytes: Cap, declaredContentLength: Cap), Cap);
        using var request = Get();

        using var response = await invoker.SendAsync(request, CancellationToken.None);
        var body = await response.Content.ReadAsStringAsync();

        await Assert.That(body.Length).IsEqualTo(Cap);
    }

    [Test]
    public async Task EndlessBody_ThrowsResponseTooLarge()
    {
        using var invoker = CreateInvoker(new EndlessHandler(), Cap);
        using var request = Get();
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(async () => await response.Content.ReadAsStringAsync())
            .Throws<ResponseTooLargeException>();
    }

    [Test]
    public async Task EndlessBody_StopsReadingJustPastTheCap()
    {
        var origin = new EndlessHandler();
        using var invoker = CreateInvoker(origin, Cap);
        using var request = Get();
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await CaptureAsync(() => response.Content.ReadAsStringAsync());

        await Assert.That(origin.BytesProduced).IsLessThanOrEqualTo(Cap + 1)
            .Because("one byte past the cap is how the overrun is detected");
    }

    [Test]
    public async Task EndlessBodyInSmallChunks_StopsReadingJustPastTheCap()
    {
        var origin = new EndlessHandler(maxChunkBytes: 100);
        using var invoker = CreateInvoker(origin, Cap);
        using var request = Get();
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(async () => await response.Content.ReadAsStringAsync())
            .Throws<ResponseTooLargeException>();
        await Assert.That(origin.BytesProduced).IsLessThanOrEqualTo(Cap + 1)
            .Because("each read after the first shrinks to what is left of the cap");
    }

    [Test]
    public async Task Overrun_ReportsTheCapAndTheUrl()
    {
        using var invoker = CreateInvoker(new EndlessHandler(), Cap);
        using var request = Get("https://registry.example/big");
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        var exception = await CaptureAsync(() => response.Content.ReadAsStringAsync());

        await Assert.That(exception!.MaxBytes).IsEqualTo(Cap);
        await Assert.That(exception.Message).Contains("1024");
        await Assert.That(exception.Message).Contains("registry.example");
    }

    [Test]
    public async Task ResponseTooLarge_IsNotAnHttpRequestException()
    {
        await Assert.That(typeof(HttpRequestException).IsAssignableFrom(typeof(ResponseTooLargeException)))
            .IsFalse().Because("enrichers retry an HttpRequestException, and an oversized body is just as big next scan");
    }

    [Test]
    public async Task DeclaredContentLengthOverCap_RefusesWithoutReadingTheBody()
    {
        var origin = new EndlessHandler(declaredContentLength: 50L * 1024 * 1024);
        using var invoker = CreateInvoker(origin, Cap);
        using var request = Get();

        await Assert.That(async () => await invoker.SendAsync(request, CancellationToken.None))
            .Throws<ResponseTooLargeException>();
        await Assert.That(origin.BytesProduced).IsEqualTo(0);
    }

    [Test]
    public async Task DeclaredContentLengthOverCap_DisposesTheRefusedResponse()
    {
        var content = new RecordingContent(declaredLength: 50L * 1024 * 1024);
        using var invoker = CreateInvoker(new FixedContentHandler(content), Cap);
        using var request = Get();

        await Assert.That(async () => await invoker.SendAsync(request, CancellationToken.None))
            .Throws<ResponseTooLargeException>();
        await Assert.That(content.Disposed).IsTrue().Because("an undisposed response holds its pooled connection until GC");
    }

    [Test]
    public async Task StreamThatFailsToOpen_ThrowsAndDisposesTheResponse()
    {
        var content = new RecordingContent(declaredLength: null, failOnRead: true);
        using var invoker = CreateInvoker(new FixedContentHandler(content), Cap);
        using var request = Get();

        await Assert.That(async () => await invoker.SendAsync(request, CancellationToken.None))
            .Throws<IOException>();
        await Assert.That(content.Disposed).IsTrue();
    }

    [Test]
    public async Task ContentLengthThatUnderstatesTheBody_IsStillBounded()
    {
        using var invoker = CreateInvoker(new EndlessHandler(declaredContentLength: 10), Cap);
        using var request = Get();
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(async () => await response.Content.ReadAsStringAsync())
            .Throws<ResponseTooLargeException>();
    }

    [Test]
    public async Task StreamedRead_IsBoundedToo()
    {
        using var invoker = CreateInvoker(new EndlessHandler(), Cap);
        using var request = Get();
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(async () =>
        {
            await using var stream = await response.Content.ReadAsStreamAsync();
            await stream.CopyToAsync(Stream.Null);
        }).Throws<ResponseTooLargeException>();
    }

    [Test]
    public async Task SyncStreamedRead_IsBoundedToo()
    {
        using var invoker = CreateInvoker(new EndlessHandler(), Cap);
        using var request = Get();
        using var response = await invoker.SendAsync(request, CancellationToken.None);
        await using var stream = await response.Content.ReadAsStreamAsync();

        await Assert.That(() => stream.CopyTo(Stream.Null)).Throws<ResponseTooLargeException>();
    }

    [Test]
    public async Task ThroughHttpClient_TheRefusalArrivesUnwrapped()
    {
        var handler = new BoundedResponseHandler(new CapturingLogger<BoundedResponseHandler>(), Cap)
        {
            InnerHandler = new EndlessHandler(),
        };
        using var client = new HttpClient(handler);

        await Assert.That(async () => await client.GetAsync("https://registry.example/package"))
            .Throws<ResponseTooLargeException>()
            .Because("HttpClient's buffering wraps an IOException as an HttpRequestException, which would hide the refusal");
    }

    [Test]
    public async Task ThroughHttpClient_BufferedBodyUnderCap_IsReadWhole()
    {
        var handler = new BoundedResponseHandler(new CapturingLogger<BoundedResponseHandler>(), Cap)
        {
            InnerHandler = new EndlessHandler(totalBytes: 512, declaredContentLength: 512),
        };
        using var client = new HttpClient(handler);

        var body = await client.GetStringAsync("https://registry.example/package");

        await Assert.That(body).Length().IsEqualTo(512)
            .Because("a wrapper that buffered from a drained stream would return every body empty");
    }

    [Test]
    public async Task ThroughHttpClient_StreamedResponseIsBounded()
    {
        var handler = new BoundedResponseHandler(new CapturingLogger<BoundedResponseHandler>(), Cap)
        {
            InnerHandler = new EndlessHandler(),
        };
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(
            "https://registry.example/package", HttpCompletionOption.ResponseHeadersRead);

        await Assert.That(async () =>
        {
            await using var stream = await response.Content.ReadAsStreamAsync();
            await stream.CopyToAsync(Stream.Null);
        }).Throws<ResponseTooLargeException>();
    }

    [Test]
    public async Task JsonRead_IsBounded()
    {
        using var invoker = CreateInvoker(new EndlessHandler(), Cap);
        using var request = Get();
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(async () => await response.Content.ReadFromJsonAsync<object>())
            .Throws<ResponseTooLargeException>();
    }

    [Test]
    public async Task WithMaxResponseBytes_OnARequest_MayLowerTheCap()
    {
        using var invoker = CreateInvoker(new EndlessHandler(totalBytes: 512), Cap);
        using var request = Get().WithMaxResponseBytes(64);
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(async () => await response.Content.ReadAsStringAsync())
            .Throws<ResponseTooLargeException>();
    }

    [Test]
    public async Task WithMaxResponseBytes_OnARequest_CannotRaiseTheCap()
    {
        using var invoker = CreateInvoker(new EndlessHandler(totalBytes: 4096), maxResponseBytes: 64);
        using var request = Get().WithMaxResponseBytes(1024 * 1024);
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(async () => await response.Content.ReadAsStringAsync())
            .Throws<ResponseTooLargeException>();
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task NonPositiveCap_IsRejected(int maxResponseBytes)
    {
        await Assert.That(() => new BoundedResponseHandler(new CapturingLogger<BoundedResponseHandler>(), maxResponseBytes))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task WithMaxResponseBytes_NonPositiveCap_IsRejected(int maxBytes)
    {
        using var request = Get();

        await Assert.That(() => request.WithMaxResponseBytes(maxBytes)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ResponseHeaders_SurviveTheWrapping()
    {
        using var invoker = CreateInvoker(new EndlessHandler(totalBytes: 8), Cap);
        using var request = Get();

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("application/json");
    }

    [Test]
    public async Task ThroughTheScrubber_ARedirectKeepsThePerRequestCap()
    {
        var origin = new RedirectThenBodyHandler(bodyBytes: 512);
        var bound = new BoundedResponseHandler(new CapturingLogger<BoundedResponseHandler>(), Cap)
        {
            InnerHandler = origin,
        };
        var scrubber = new CredentialRedirectHandler(new CapturingLogger<CredentialRedirectHandler>())
        {
            InnerHandler = bound,
        };
        using var invoker = new HttpMessageInvoker(scrubber);
        using var request = Get().WithMaxResponseBytes(64);

        await Assert.That(async () => await invoker.SendAsync(request, CancellationToken.None))
            .Throws<ResponseTooLargeException>()
            .Because("512 bytes is under the client's 1024 but over the request's 64, and the host chooses whether to "
                + "redirect, so a cap lost on the hop is one the host can lift");
        await Assert.That(origin.SendCount).IsEqualTo(2).Because("the refusal must come from the hop, not the first response");
    }

    [Test]
    public async Task SmallDeclaredLength_IsRepublishedSoBufferedReadsCanPreSize()
    {
        using var invoker = CreateInvoker(new EndlessHandler(totalBytes: 8, declaredContentLength: 8), Cap);
        using var request = Get();

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(response.Content.Headers.ContentLength).IsEqualTo(8)
            .Because("buffering pre-sizes from Content-Length; without it the buffer grows by doubling");
        await Assert.That(await response.Content.ReadAsStringAsync()).Length().IsEqualTo(8);
    }

    [Test]
    public async Task LargeDeclaredLength_IsNotRepublishedEvenWhenUnderTheCap()
    {
        const int largeCap = 4 * 1024 * 1024;
        using var invoker = CreateInvoker(
            new EndlessHandler(totalBytes: 8, declaredContentLength: 2 * 1024 * 1024), largeCap);
        using var request = Get();

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(response.Content.Headers.ContentLength).IsNull()
            .Because("otherwise a host could claim megabytes and send one byte, forcing the allocation every time");
        await Assert.That(await response.Content.ReadAsStringAsync()).Length().IsEqualTo(8);
    }

    [Test]
    public async Task StreamThenBuffer_IsRefusedRatherThanServingAnEmptyBody()
    {
        using var invoker = CreateInvoker(new EndlessHandler(totalBytes: 8), Cap);
        using var request = Get();
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await using (var stream = await response.Content.ReadAsStreamAsync())
        {
            await stream.CopyToAsync(Stream.Null);
        }

        await Assert.That(async () => await response.Content.ReadAsStringAsync())
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task HeadRequest_IsNotRefusedForTheLengthItWillNotSend()
    {
        var origin = new EndlessHandler(totalBytes: 0, declaredContentLength: 50L * 1024 * 1024);
        using var invoker = CreateInvoker(origin, Cap);
        using var request = new HttpRequestMessage(HttpMethod.Head, "https://registry.example/package");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentLength).IsEqualTo(50L * 1024 * 1024);
        await Assert.That(origin.BytesProduced).IsEqualTo(0);
    }

    [Test]
    public async Task StreamThenCopy_CannotSpendTheCapTwice()
    {
        var origin = new EndlessHandler();
        using var invoker = CreateInvoker(origin, Cap);
        using var request = Get();
        using var response = await invoker.SendAsync(request, CancellationToken.None);

        var stream = await response.Content.ReadAsStreamAsync();
        await stream.ReadExactlyAsync(new byte[600]);

        await Assert.That(async () => await response.Content.CopyToAsync(Stream.Null))
            .Throws<InvalidOperationException>();
        await Assert.That(origin.BytesProduced).IsLessThanOrEqualTo(Cap + 1);
    }

    [Test]
    [Arguments(true, "declared")]
    [Arguments(false, "read")]
    public async Task Refusal_IsLoggedAndCounted(bool declareLength, string expectedOutcome)
    {
        var logger = new CapturingLogger<BoundedResponseHandler>();
        using var outcomes = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.ResponseSizeRefusals);
        using var invoker = CreateInvoker(
            new EndlessHandler(declaredContentLength: declareLength ? 50L * 1024 * 1024 : null), Cap, logger);
        using var request = Get();

        await CaptureAsync(async () =>
        {
            using var response = await invoker.SendAsync(request, CancellationToken.None);
            await response.Content.ReadAsStringAsync();
        });

        await Assert.That(logger.Warnings).IsNotEmpty()
            .Because("callers often swallow the refusal, so the handler itself logs and counts it");
        await Assert.That(logger.Warnings[0]).Contains(expectedOutcome);
        await Assert.That(outcomes).Contains(expectedOutcome);
    }
}
