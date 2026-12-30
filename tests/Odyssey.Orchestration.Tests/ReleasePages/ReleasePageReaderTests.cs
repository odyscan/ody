using System.Net;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Scanning;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.ReleasePages.Tests;

public sealed class ReleasePageReaderTests
{
    private const string Html = "<!doctype html><title>Pkg 1.0</title><p>Notes</p>";

    private static readonly Uri Page = new("https://example.com/releases#1-0");

    private static (ReleasePageReader Reader, FakeHttpMessageHandler Handler) CreateReader(TimeProvider? clock = null)
    {
        var handler = new FakeHttpMessageHandler();
        var reader = new ReleasePageReader(
            new SingleClientHttpClientFactory(new HttpClient(handler)), new CapturingLogger<ReleasePageReader>(), clock ?? TimeProvider.System);
        return (reader, handler);
    }

    [Test]
    public async Task ReadAsync_SamePageUnderAnotherFragment_IsFetchedOnce()
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("example.com/releases", Html);

        var first = await reader.ReadAsync(Page, CancellationToken.None);
        await reader.ReadAsync(new Uri("https://example.com/releases#2-0"), CancellationToken.None);

        await Assert.That(first.Page?.Text).IsEqualTo("Notes");
        await Assert.That(handler.SentRequests).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound, "", false)]
    [Arguments(HttpStatusCode.Forbidden, "", false)]
    [Arguments(HttpStatusCode.OK, "{ \"json\": true }", false)]
    [Arguments(HttpStatusCode.OK, "<!doctype html><div id=app></div>", false)]
    [Arguments(HttpStatusCode.BadGateway, "", true)]
    [Arguments(HttpStatusCode.TooManyRequests, "", true)]
    public async Task ReadAsync_NoReadablePage_SaysWhetherItMayAnswerLater(HttpStatusCode status, string content, bool later)
    {
        var (reader, handler) = CreateReader();
        handler.AddResponse("example.com/releases", status, content);

        var answer = await reader.ReadAsync(Page, CancellationToken.None);

        await Assert.That(answer).IsEqualTo(new ReleasePageAnswer(null, MayAnswerLater: later));
    }

    [Test]
    public async Task ReadAsync_HostThatIsDown_IsAskedOnce()
    {
        var (reader, handler) = CreateReader();
        handler.ThrowFor("example.com/releases", new HttpRequestException("no route"));

        var answer = await reader.ReadAsync(Page, CancellationToken.None);
        await reader.ReadAsync(Page, CancellationToken.None);

        await Assert.That(answer.MayAnswerLater).IsTrue();
        await Assert.That(handler.SentRequests).Count().IsEqualTo(1);
    }

    [Test]
    public async Task ReadAsync_AFewSecondsAfterAFailure_GetsThePage()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var (reader, handler) = CreateReader(clock);
        handler.AddResponse("example.com/releases", HttpStatusCode.BadGateway, "");
        await reader.ReadAsync(Page, CancellationToken.None);
        handler.AddResponse("example.com/releases", Html);

        clock.Advance(SourceRecovery.UnstatedWait);
        var answer = await reader.ReadAsync(Page, CancellationToken.None);

        await Assert.That(answer.Page?.Text).IsEqualTo("Notes");
    }

    [Test]
    public async Task ReadAsync_HostThatStaysDown_IsAskedOnlyTwice()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var (reader, handler) = CreateReader(clock);
        handler.ThrowFor("example.com/releases", new HttpRequestException("no route"));

        for (var read = 0; read < 5; read++)
        {
            await reader.ReadAsync(Page, CancellationToken.None);
            clock.Advance(SourceRecovery.UnstatedWait);
        }

        await Assert.That(handler.SentRequests).Count().IsEqualTo(2);
    }

    [Test]
    public async Task ReadAsync_RedirectToTheHomePage_IsNotTheArticleTheAddressNamed()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse(
            "pkg-5-8", HttpStatusCode.Found, "", new Dictionary<string, string> { ["Location"] = "https://example.com/home" });
        handler.AddResponse("example.com/home", "<!doctype html><title>Blog</title><p>All posts</p>");
        var redirects = new CredentialRedirectHandler(new CapturingLogger<CredentialRedirectHandler>()) { InnerHandler = handler };
        var reader = new ReleasePageReader(
            new SingleClientHttpClientFactory(new HttpClient(redirects)), new CapturingLogger<ReleasePageReader>(), TimeProvider.System);

        var answer = await reader.ReadAsync(new Uri("https://example.com/pkg-5-8"), CancellationToken.None);

        await Assert.That(answer.Page?.Text).IsEqualTo("All posts");
        await Assert.That(answer.Page!.IsArticleAbout("5.8.0")).IsFalse();
    }

    [Test]
    [Arguments("http://example.com/releases")]
    [Arguments("https://github.com/owner/repo")]
    public async Task HopGuard_AddressThatMayNotBeRead_IsNeverSent(string url)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("/", Html);
        using var client = new HttpClient(new ReleasePageHopGuard { InnerHandler = handler });

        using var response = await client.GetAsync(new Uri(url));

        await Assert.That(response.IsSuccessStatusCode).IsFalse();
        await Assert.That(handler.SentRequests).IsEmpty();
    }
}
