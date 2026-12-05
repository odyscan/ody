using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Scanner;
using RichardSzalay.MockHttp;
using System.Net.Sockets;
using System.Text;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class EnrichmentSourceProberRssTests
{
    [Test]
    public async Task ProbeAsync_HomepageCandidateHasRssLinkTag_ReturnsVerifiedRssSource()
    {
        const string homepage = "https://blog.example.com";
        const string rssUrl = "https://blog.example.com/feed.xml";
        var html = $"""
            <html><head>
            <link rel="alternate" type="application/rss+xml" href="{rssUrl}" title="RSS"/>
            </head><body></body></html>
            """;

        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, homepage).Respond("text/html", html);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Page(homepage)), CancellationToken.None);

        var rss = results.FirstOrDefault(s => s.Type == ScanSourceType.Rss);
        await Assert.That(rss).IsNotNull();
        await Assert.That(rss!.Url).IsEqualTo(rssUrl);
        await Assert.That(rss.IsVerified).IsTrue();
    }

    [Test]
    [Arguments("/feed.xml")]
    [Arguments("feed.xml")]
    public async Task ProbeAsync_RssLinkTagWithRelativeHref_ResolvesItAgainstThePage(string href)
    {
        const string homepage = "https://blog.example.com";
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, homepage).Respond(
            "text/html", $"""<html><head><link rel="alternate" type="application/rss+xml" href="{href}"/></head></html>""");
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Page(homepage)), CancellationToken.None);

        await Assert.That(results.Single(s => s.Type == ScanSourceType.Rss).Url).IsEqualTo("https://blog.example.com/feed.xml")
            .Because("on Linux, Uri.TryCreate reads \"/feed.xml\" as an absolute file:// URI, so the page URL must still anchor it");
    }

    [Test]
    [Arguments("ftp://blog.example.com/feed.xml")]
    [Arguments("javascript:alert(1)")]
    public async Task ProbeAsync_RssLinkTagWithNonHttpHref_ReturnsNoRssSource(string href)
    {
        const string homepage = "https://blog.example.com";
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, homepage).Respond(
            "text/html", $"""<html><head><link rel="alternate" type="application/rss+xml" href="{href}"/></head></html>""");
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Page(homepage)), CancellationToken.None);

        await Assert.That(results.Where(s => s.Type == ScanSourceType.Rss)).IsEmpty()
            .Because("a non-http(s) href is not made relative to the page; it keeps its own scheme and screening refuses it");
    }

    [Test]
    public async Task ProbeAsync_PageUrlHasNoRssLinkTag_ReturnsNoRssSource()
    {
        const string pageUrl = "https://docs.example.com";
        var html = "<html><head><title>Docs</title></head><body></body></html>";

        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, pageUrl).Respond("text/html", html);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Page(pageUrl)), CancellationToken.None);

        await Assert.That(results.Any(s => s.Type == ScanSourceType.Rss)).IsFalse();
    }

    [Test]
    public async Task ProbeAsync_GitHubRepoCandidate_NeverScrapedForRss()
    {
        var sawGitHubGet = false;
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, "https://github.com/*")
            .Respond(_ => { sawGitHubGet = true; return new HttpResponseMessage(HttpStatusCode.OK); });
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(sawGitHubGet).IsFalse().Because("a github.com repository is covered by its releases");
        await Assert.That(results.Any(s => s.Type == ScanSourceType.Rss)).IsFalse();
    }

    [Test]
    public async Task ProbeAsync_RssPageAnswers429_Throws()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.TooManyRequests);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        await Assert.That(async () => await prober.ProbeAsync(Hint(Page("https://blog.example.com")), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task ProbeAsync_RssPageAnswers403_ReturnsEmpty()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.Forbidden);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Page("https://blog.example.com")), CancellationToken.None);

        await Assert.That(results).IsEmpty();
    }

    [Test]
    public async Task ProbeAsync_RssPageConnectionDropsMidBody_Throws()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new DroppedConnectionStream()),
        });
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        await Assert.That(async () => await prober.ProbeAsync(Hint(Page("https://blog.example.com")), CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("HttpClient surfaces a connection lost mid-body as an IOException, not an HttpRequestException");
    }

    [Test]
    public async Task ProbeAsync_FeedHostLookupFails_Throws()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, "https://blog.example.com").Respond(
            "text/html",
            """<html><head><link rel="alternate" type="application/rss+xml" href="https://feeds.example.net/rss"></head></html>""");
        var prober = CreateProber(
            mock, guard: GuardResolving(host => host == "blog.example.com" ? IPAddress.Parse("93.184.216.34") : null));

        await Assert.That(async () => await prober.ProbeAsync(Hint(Page("https://blog.example.com")), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    private static PublicAddressGuard GuardResolving(Func<string, IPAddress?> resolve) =>
        new(NullLogger<PublicAddressGuard>.Instance, TimeProvider.System, resolver: (host, _) => resolve(host) is { } address
            ? Task.FromResult<IPAddress[]>([address])
            : Task.FromException<IPAddress[]>(new SocketException()));

    private sealed class DroppedConnectionStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new HttpIOException(HttpRequestError.ResponseEnded));
    }

    [Test]
    public async Task ProbeAsync_DuplicateNonGitHubPageUrls_ProbedOnlyOnce()
    {
        const string page = "https://blog.example.com";
        var getCount = 0;
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, page).Respond(_ =>
        {
            Interlocked.Increment(ref getCount);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html><head></head></html>", Encoding.UTF8, "text/html"),
            };
        });
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        await prober.ProbeAsync(
            Hint(new UrlCandidate(page, UrlKind.Project), new UrlCandidate(page, UrlKind.Homepage)),
            CancellationToken.None);

        await Assert.That(getCount).IsEqualTo(1);
    }
}
