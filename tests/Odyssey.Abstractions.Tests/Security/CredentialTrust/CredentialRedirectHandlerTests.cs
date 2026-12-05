using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class CredentialRedirectHandlerTests
{
    [Test]
    public async Task CrossOriginRedirect_StripsCredentialHeadersOnSecondHop()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "https://evil.example/"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(stub.SendCount).IsEqualTo(2);
        const int onOrigin = 0, offOrigin = 1;
        await Assert.That(stub.HadApiKey[onOrigin]).IsTrue();
        await Assert.That(stub.HadAuthorization[onOrigin]).IsTrue();
        await Assert.That(stub.HadApiKey[offOrigin]).IsFalse();
        await Assert.That(stub.HadAuthorization[offOrigin]).IsFalse();
    }

    [Test]
    public async Task SameOriginRedirect_PreservesCredentialHeaders()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "https://feed.internal/v3/index.json"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.SendCount).IsEqualTo(2);
        await Assert.That(stub.HadApiKey[1]).IsTrue();
        await Assert.That(stub.HadAuthorization[1]).IsTrue();
    }

    [Test]
    public async Task FollowedRedirect_DisposesTheHopsResponse()
    {
        var hopContent = new DisposeRecordingContent();
        var hop = Redirect(HttpStatusCode.Found, "https://feed.internal/v3/index.json");
        hop.Content = hopContent;
        using var invoker = CreateInvoker(new RecordingHandler(hop, new HttpResponseMessage(HttpStatusCode.OK)));
        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(hopContent.Disposed).IsTrue()
            .Because("an undisposed hop holds its pooled connection until GC");
    }

    [Test]
    public async Task DifferentPortSameHost_CountsAsCrossOrigin()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "https://feed.internal:8443/index.json"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.HadApiKey[1]).IsFalse();
    }

    [Test]
    public async Task NoRedirect_ReturnsResponseUnchanged()
    {
        var stub = new RecordingHandler(new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.SendCount).IsEqualTo(1);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task ExceedsMaxRedirects_StopsAndLogsWarning()
    {
        var responses = Enumerable
            .Range(0, 10)
            .Select(_ => Redirect(HttpStatusCode.Found, "https://feed.internal/next"))
            .ToArray();
        var stub = new RecordingHandler(responses);
        var logger = new CapturingLogger<CredentialRedirectHandler>();
        var handler = new CredentialRedirectHandler(logger, maxRedirects: 2) { InnerHandler = stub };
        using var invoker = new HttpMessageInvoker(handler);

        using var request = new HttpRequestMessage(HttpMethod.Get, "https://feed.internal/start");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.SendCount).IsEqualTo(3)
            .Because("every hop redirects again, so only the hop limit stops the chain: the first send and 2 follows");
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Found);
        await Assert.That(logger.Warnings.Count).IsGreaterThanOrEqualTo(1);
    }

    [Test]
    public async Task MultiHopReturnsToOrigin_KeepsCredentialStripped()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "https://evil.example/"),
            Redirect(HttpStatusCode.Found, "https://feed.internal/back"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.SendCount).IsEqualTo(3);
        const int backOnOrigin = 2;
        await Assert.That(stub.HadApiKey[backOnOrigin]).IsFalse()
            .Because("each hop copies the already-stripped request, so returning to the origin does not restore it");
        await Assert.That(stub.HadAuthorization[backOnOrigin]).IsFalse();
    }

    [Test]
    public async Task RelativeLocationRedirect_ResolvesAgainstCurrentRequestAndKeepsCredential()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "/v3/index.json"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.SendCount).IsEqualTo(2);
        await Assert.That(stub.RequestUris[1]).IsEqualTo(new Uri("https://feed.internal/v3/index.json"));
        await Assert.That(stub.HadApiKey[1]).IsTrue();
        await Assert.That(stub.HadAuthorization[1]).IsTrue();
    }

    [Test]
    public async Task NonGetRedirect_IsNotFollowed()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "https://evil.example/"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://feed.internal/publish");
        request.Headers.Add("X-NuGet-ApiKey", "api-key-value");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.SendCount).IsEqualTo(1);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Found);
    }

    [Test]
    public async Task HeadRedirect_IsFollowedAsHead()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.MovedPermanently, "https://github.com/new-owner/new-repo"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = new HttpRequestMessage(HttpMethod.Head, "https://github.com/old-owner/old-repo");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(stub.Methods).IsEquivalentTo([HttpMethod.Head, HttpMethod.Head]);
        await Assert.That(response.RequestMessage!.RequestUri).IsEqualTo(new Uri("https://github.com/new-owner/new-repo"));
    }

    [Test]
    public async Task CrossOriginHeadRedirect_StripsCredentialHeadersAndStaysHead()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "https://evil.example/"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = CredentialedGet("https://feed.internal/index.json");
        request.Method = HttpMethod.Head;

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.Methods).IsEquivalentTo([HttpMethod.Head, HttpMethod.Head]);
        await Assert.That(stub.HadApiKey[1]).IsFalse();
        await Assert.That(stub.HadAuthorization[1]).IsFalse();
    }

    [Test]
    [Arguments(HttpStatusCode.MovedPermanently)]
    [Arguments(HttpStatusCode.SeeOther)]
    [Arguments(HttpStatusCode.TemporaryRedirect)]
    [Arguments(HttpStatusCode.PermanentRedirect)]
    public async Task StripsCredentialAcrossOrigin_ForEveryRedirectStatus(HttpStatusCode status)
    {
        var stub = new RecordingHandler(
            Redirect(status, "https://evil.example/"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.SendCount).IsEqualTo(2);
        await Assert.That(stub.HadApiKey[1]).IsFalse();
        await Assert.That(stub.HadAuthorization[1]).IsFalse();
    }

    [Test]
    public async Task CrossOriginRedirect_ForwardsEveryValueOfAllowListedHeader_AndDropsCredential()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "https://evil.example/"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = new HttpRequestMessage(HttpMethod.Get, "https://feed.internal/index.json");
        request.Headers.Add("X-NuGet-ApiKey", "api-key-value");
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("application/yaml");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.AcceptValueCount[1]).IsEqualTo(2);
        await Assert.That(stub.HadApiKey[1]).IsFalse();
    }

    [Test]
    public async Task NonHttpRedirectTarget_IsReturnedNotFollowed()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "file:///etc/passwd"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.SendCount).IsEqualTo(1).Because("handing it on would throw NotSupportedException");
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Found);
    }

    [Test]
    public async Task NullOrigin_ReturnsResponseWithoutFollowing()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "https://evil.example/"),
            new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = CreateInvoker(stub);

        using var request = new HttpRequestMessage(HttpMethod.Get, (Uri?)null);

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(stub.SendCount).IsEqualTo(1);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Found);
    }

    [Test]
    public async Task CrossOriginScrub_LogsAtInformation()
    {
        var stub = new RecordingHandler(
            Redirect(HttpStatusCode.Found, "https://evil.example/"),
            new HttpResponseMessage(HttpStatusCode.OK));
        var logger = new CapturingLogger<CredentialRedirectHandler>();
        using var invoker = CreateInvoker(stub, logger);

        using var request = CredentialedGet("https://feed.internal/index.json");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(logger.Infos.Count).IsGreaterThanOrEqualTo(1);
    }

    [Test]
    public async Task RedirectedNonGet_IsNotFollowedButIsLoggedAndCounted()
    {
        var outcomes = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialRedirects);
        var logger = new CapturingLogger<CredentialRedirectHandler>();
        using (outcomes)
        {
            var stub = new RecordingHandler(
                Redirect(HttpStatusCode.TemporaryRedirect, "https://feed.internal/moved"));
            using var invoker = CreateInvoker(stub, logger);
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://feed.internal/querybatch");

            using var response = await invoker.SendAsync(request, CancellationToken.None);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.TemporaryRedirect);
            await Assert.That(stub.SendCount).IsEqualTo(1);
        }

        await Assert.That(logger.Warnings).IsNotEmpty()
            .Because("a redirected POST looks like a plain failure, so the warning and counter make it visible");
        await Assert.That(outcomes).Contains("unfollowed_method");
    }

    [Test]
    public async Task CrossOriginScrub_RecordsScrubbedOutcomeMetric()
    {
        var outcomes = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialRedirects);
        using (outcomes)
        {
            var stub = new RecordingHandler(
                Redirect(HttpStatusCode.Found, "https://evil.example/"),
                new HttpResponseMessage(HttpStatusCode.OK));
            using var invoker = CreateInvoker(stub);
            using var request = CredentialedGet("https://feed.internal/index.json");

            using var response = await invoker.SendAsync(request, CancellationToken.None);
        }

        await Assert.That(outcomes).Contains("scrubbed");
    }

    [Test]
    public async Task ExceedsMaxRedirects_RecordsLimitReachedOutcomeMetric()
    {
        var outcomes = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialRedirects);
        using (outcomes)
        {
            var responses = Enumerable
                .Range(0, 10)
                .Select(_ => Redirect(HttpStatusCode.Found, "https://feed.internal/next"))
                .ToArray();
            var stub = new RecordingHandler(responses);
            var handler = new CredentialRedirectHandler(
                new CapturingLogger<CredentialRedirectHandler>(), maxRedirects: 2)
            { InnerHandler = stub };
            using var invoker = new HttpMessageInvoker(handler);
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://feed.internal/start");

            using var response = await invoker.SendAsync(request, CancellationToken.None);
        }

        await Assert.That(outcomes).Contains("limit_reached");
    }

    private static HttpMessageInvoker CreateInvoker(HttpMessageHandler inner) =>
        CreateInvoker(inner, new CapturingLogger<CredentialRedirectHandler>());

    private static HttpMessageInvoker CreateInvoker(
        HttpMessageHandler inner, ILogger<CredentialRedirectHandler> logger)
    {
        var handler = new CredentialRedirectHandler(logger) { InnerHandler = inner };
        return new HttpMessageInvoker(handler);
    }

    private static HttpRequestMessage CredentialedGet(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-NuGet-ApiKey", "api-key-value");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "bearer-token");
        return request;
    }

    private static HttpResponseMessage Redirect(HttpStatusCode code, string location) =>
        new(code) { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) } };

    private sealed class DisposeRecordingContent() : StringContent("moved")
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class RecordingHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new Queue<HttpResponseMessage>(responses);

        public int SendCount { get; private set; }
        public List<bool> HadApiKey { get; } = [];
        public List<bool> HadAuthorization { get; } = [];
        public List<Uri?> RequestUris { get; } = [];
        public List<HttpMethod> Methods { get; } = [];
        public List<int> AcceptValueCount { get; } = [];
        public List<int?> MaxResponseBytes { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            SendCount++;
            HadApiKey.Add(request.Headers.Contains("X-NuGet-ApiKey"));
            HadAuthorization.Add(request.Headers.Contains("Authorization"));
            RequestUris.Add(request.RequestUri);
            Methods.Add(request.Method);
            AcceptValueCount.Add(request.Headers.Accept.Count);
            MaxResponseBytes.Add(request.MaxResponseBytes());
            var response = _responses.Count > 0
                ? _responses.Dequeue()
                : new HttpResponseMessage(HttpStatusCode.OK);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

}
