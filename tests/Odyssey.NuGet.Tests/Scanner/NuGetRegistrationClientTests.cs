using System.Net;
using NuGet.Versioning;
using Odyssey.NuGet.Scanner.Tests.Fakes;
using TUnit.Assertions.Enums;
using static Odyssey.NuGet.Scanner.Tests.Fakes.NuGetFeedJson;

namespace Odyssey.NuGet.Scanner.Tests;

/// <summary>
/// Reads the V3 registration resource as a feed serves it: the index, its pages inlined or not, and each
/// catalog entry's fields.
/// </summary>
public sealed class NuGetRegistrationClientTests
{
    private static NuGetRegistrationClient CreateClient(FakeCatalogHttpHandler handler) =>
        new(TestFeed.Over(handler), RegistrationsBaseUrl, TestFeed.EmptyCache());

    private static Task<IReadOnlyList<NuGetVersionMetadata>> ReadAsync(params object[] entries) =>
        CreateClient(new FakeCatalogHttpHandler().AddResponse(RegistrationIndexUrl("Pkg"), InlinedRegistration(entries)))
            .GetAllVersionsAsync("Pkg", CancellationToken.None);

    [Test]
    public async Task GetAllVersionsAsync_InlinedPage_ReturnsEveryVersion()
    {
        var result = await ReadAsync(Entry("1.0.0"), Entry("2.0.0"), Entry("3.0.0"));

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["1.0.0", "2.0.0", "3.0.0"]);
    }

    [Test]
    public async Task GetAllVersionsAsync_PageNotInlined_FetchesThePage()
    {
        const string pageUrl = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/1.0.0/9.0.0.json";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(RegistrationIndexUrl("Pkg"), PagedRegistration(pageUrl))
            .AddResponse(pageUrl, RegistrationPage(pageUrl, Entry("1.0.0"), Entry("9.0.0")));

        var result = await CreateClient(handler).GetAllVersionsAsync("Pkg", CancellationToken.None);

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["1.0.0", "9.0.0"]);
    }

    [Test]
    public async Task GetAllVersionsAsync_SeveralPages_ReturnsThemInPageOrder()
    {
        const string firstPage = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/1.0.0/1.9.0.json";
        const string secondPage = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/2.0.0/2.9.0.json";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(RegistrationIndexUrl("Pkg"), PagedRegistration((firstPage, "1.0.0", "1.9.0"), (secondPage, "2.0.0", "2.9.0")))
            .AddResponse(firstPage, RegistrationPage(firstPage, Entry("1.0.0"), Entry("1.5.0")))
            .AddResponse(secondPage, RegistrationPage(secondPage, Entry("2.0.0")));

        var result = await CreateClient(handler).GetAllVersionsAsync("Pkg", CancellationToken.None);

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["1.0.0", "1.5.0", "2.0.0"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task GetVersionAsync_PagedRegistration_ReadsOnlyThePageThatHoldsTheVersion()
    {
        const string firstPage = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/1.0.0/1.9.0.json";
        const string secondPage = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/2.0.0/2.9.0.json";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(RegistrationIndexUrl("Pkg"), PagedRegistration((firstPage, "1.0.0", "1.9.0"), (secondPage, "2.0.0", "2.9.0")))
            .AddResponse(firstPage, RegistrationPage(firstPage, Entry("1.0.0")))
            .AddResponse(secondPage, RegistrationPage(secondPage, Entry("2.0.0"), Entry("2.1.0")));

        var result = await CreateClient(handler).GetVersionAsync("Pkg", "2.1.0", CancellationToken.None);

        await Assert.That(result?.Version).IsEqualTo("2.1.0");
        await Assert.That(handler.RequestLog.Select(r => r.Url)).IsEquivalentTo([RegistrationIndexUrl("Pkg"), secondPage]);
    }

    [Test]
    public async Task GetVersionAsync_VersionNotHeld_ReturnsNull()
    {
        var result = await CreateClient(new FakeCatalogHttpHandler()
                .AddResponse(RegistrationIndexUrl("Pkg"), InlinedRegistration(Entry("1.0.0"))))
            .GetVersionAsync("Pkg", "3.0.0", CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    /// <summary>
    /// Returning the other pages would pass for the whole version list, and the missing page's versions
    /// would look removed.
    /// </summary>
    [Test]
    public async Task GetAllVersionsAsync_PageTheIndexNamesIsMissing_Throws()
    {
        const string pageUrl = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/1.0.0/9.0.0.json";
        var handler = new FakeCatalogHttpHandler().AddResponse(RegistrationIndexUrl("Pkg"), PagedRegistration(pageUrl));

        await Assert.That(async () => await CreateClient(handler).GetAllVersionsAsync("Pkg", CancellationToken.None))
            .Throws<HttpRequestException>();
    }

    [Test]
    public async Task GetAllVersionsAsync_FetchedPageHasNoItems_Throws()
    {
        const string pageUrl = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/1.0.0/9.0.0.json";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(RegistrationIndexUrl("Pkg"), PagedRegistration(pageUrl))
            .AddResponse(pageUrl, """{ "@id": "page" }""");

        await Assert.That(async () => await CreateClient(handler).GetAllVersionsAsync("Pkg", CancellationToken.None))
            .Throws<HttpRequestException>();
    }

    /// <summary>A list the feed sends as JSON <c>null</c> reads as empty, as an absent one does.</summary>
    [Test]
    public async Task GetAllVersionsAsync_NullLists_ReadAsEmpty()
    {
        var result = await ReadAsync(
            Entry("1.0.0", new { dependencyGroups = (object?)null }),
            Entry("2.0.0", new { dependencyGroups = new[] { new { targetFramework = "net8.0", dependencies = (object?)null } } }));

        await Assert.That(result.Select(v => v.TargetFrameworks.Count)).IsEquivalentTo([0, 1]);
    }

    [Test]
    public async Task GetAllVersionsAsync_NullItemsOnTheIndex_ReturnsEmptyList()
    {
        var handler = new FakeCatalogHttpHandler().AddResponse(RegistrationIndexUrl("Pkg"), """{ "count": 0, "items": null }""");

        var result = await CreateClient(handler).GetAllVersionsAsync("Pkg", CancellationToken.None);

        await Assert.That(result).IsEmpty();
    }

    [Test]
    public async Task GetAllVersionsAsync_RequestsTheLowercasedPackageId()
    {
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(RegistrationIndexUrl("Pkg"), InlinedRegistration(Entry("1.0.0")));

        await CreateClient(handler).GetAllVersionsAsync("Pkg", CancellationToken.None);

        await Assert.That(handler.RequestLog.Single().Url)
            .IsEqualTo("https://feed.example.com/v3/registration5-gz-semver2/pkg/index.json");
    }

    [Test]
    public async Task GetAllVersionsAsync_UnknownPackage_ReturnsEmptyList()
    {
        var result = await CreateClient(new FakeCatalogHttpHandler()).GetAllVersionsAsync("NoSuchPackage", CancellationToken.None);

        await Assert.That(result).IsEmpty();
    }

    [Test]
    public async Task GetAllVersionsAsync_FeedFails_Throws()
    {
        var handler = new FakeCatalogHttpHandler().AddStatus(RegistrationIndexUrl("Pkg"), HttpStatusCode.ServiceUnavailable);

        await Assert.That(async () => await CreateClient(handler).GetAllVersionsAsync("Pkg", CancellationToken.None))
            .Throws<HttpRequestException>();
    }

    [Test]
    public async Task GetAllVersionsAsync_NormalizesTheVersionAndFlagsPrerelease()
    {
        var result = await ReadAsync(Entry("2.0.0-Beta.1"), Entry("1.0"));

        await Assert.That(result.Single(v => v.Version == "2.0.0-Beta.1").IsPrerelease).IsTrue();
        await Assert.That(result.Single(v => v.Version == "1.0.0").IsPrerelease).IsFalse();
    }

    [Test]
    public async Task GetAllVersionsAsync_MapsPublishedAtAsUtc()
    {
        var result = await ReadAsync(Entry("1.0.0", new { published = "2025-03-10T02:00:00+02:00" }));

        await Assert.That(result[0].PublishedAt).IsEqualTo(new DateTime(2025, 3, 10, 0, 0, 0, DateTimeKind.Utc));
    }

    /// <summary>
    /// A feed marks an unlisted version with <c>listed: false</c>; nuget.org also sets <c>published</c> to
    /// 1900-01-01, which is not a publish date.
    /// </summary>
    [Test]
    public async Task GetAllVersionsAsync_UnlistedVersions_AreReturnedFlagged()
    {
        var result = await ReadAsync(
            Entry("1.0.0", new { listed = false }),
            Entry("2.0.0", new { published = "1900-01-01T00:00:00+00:00" }),
            Entry("3.0.0", new { listed = true }),
            Entry("4.0.0"));

        await Assert.That(result.Where(v => !v.IsListed).Select(v => v.Version)).IsEquivalentTo(["1.0.0", "2.0.0"]);
        await Assert.That(result.Single(v => v.Version == "2.0.0").PublishedAt).IsNull();
    }

    [Test]
    public async Task GetAllVersionsAsync_DeprecatedVersion_MapsMessageAndAlternate()
    {
        var result = await ReadAsync(
            Entry("1.9.1", new
            {
                deprecation = new
                {
                    reasons = new[] { "Legacy" },
                    message = "Use PayPalServerSDK.",
                    alternatePackage = new { id = "PayPalServerSDK", range = "*" },
                },
            }),
            Entry("2.0.0", new { deprecation = new { reasons = new[] { "Other" } } }),
            Entry("3.0.0"));

        await Assert.That(result[0].IsDeprecated).IsTrue();
        await Assert.That(result[0].DeprecationMessage).IsEqualTo("Use PayPalServerSDK.");
        await Assert.That(result[0].AlternatePackageId).IsEqualTo("PayPalServerSDK");
        await Assert.That(result[1].IsDeprecated).IsTrue();
        await Assert.That(result[1].AlternatePackageId).IsEqualTo(string.Empty);
        await Assert.That(result[2].IsDeprecated).IsFalse();
        await Assert.That(result[2].DeprecationMessage).IsNull();
    }

    [Test]
    public async Task GetAllVersionsAsync_MapsLicenseExpressionOnly()
    {
        var result = await ReadAsync(
            Entry("1.0.0", new { licenseExpression = "Apache-2.0" }),
            Entry("2.0.0", new { licenseExpression = "", licenseUrl = "https://example.com/license" }));

        await Assert.That(result[0].LicenseExpression).IsEqualTo("Apache-2.0");
        await Assert.That(result[1].LicenseExpression).IsNull();
    }

    /// <summary>
    /// Target frameworks come out as short folder names and dependency ranges as NuGet normalizes them. A
    /// group with no target framework applies to any framework.
    /// </summary>
    [Test]
    public async Task GetAllVersionsAsync_MapsDependencyGroupsPerTargetFramework()
    {
        var result = await ReadAsync(Entry("1.0.0", new
        {
            dependencyGroups = new object[]
            {
                new
                {
                    targetFramework = ".NETCoreApp8.0",
                    dependencies = new[] { new { id = "Microsoft.Extensions.Logging", range = "[8.0.0, )" } },
                },
                new { targetFramework = ".NETStandard2.0" },
                new { dependencies = new[] { new { id = "Newtonsoft.Json", range = "13.0.1" } } },
            },
        }));

        await Assert.That(result[0].TargetFrameworks).IsEquivalentTo(["net8.0", "netstandard2.0", "any"]);
        await Assert.That(result[0].DependencyGroups["net8.0"].Single())
            .IsEqualTo(new NuGetPackageDependency("Microsoft.Extensions.Logging", "[8.0.0, )"));
        await Assert.That(result[0].DependencyGroups["netstandard2.0"]).IsEmpty();
        await Assert.That(result[0].DependencyGroups["any"].Single())
            .IsEqualTo(new NuGetPackageDependency("Newtonsoft.Json", "[13.0.1, )"));
    }

    [Test]
    public async Task GetAllVersionsAsync_NoDependencyGroups_HasNoTargetFrameworks()
    {
        var result = await ReadAsync(Entry("1.0.0"));

        await Assert.That(result[0].TargetFrameworks).IsEmpty();
        await Assert.That(result[0].DependencyGroups).IsEmpty();
    }

    [Test]
    [Arguments("1.9.0")]
    [Arguments("2.0.0")]
    public async Task GetVersionAsync_VersionOnAPageBound_IsFound(string version)
    {
        const string firstPage = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/1.0.0/1.9.0.json";
        const string secondPage = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/2.0.0/2.9.0.json";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(RegistrationIndexUrl("Pkg"), PagedRegistration((firstPage, "1.0.0", "1.9.0"), (secondPage, "2.0.0", "2.9.0")))
            .AddResponse(firstPage, RegistrationPage(firstPage, Entry("1.0.0"), Entry("1.9.0")))
            .AddResponse(secondPage, RegistrationPage(secondPage, Entry("2.0.0"), Entry("2.9.0")));

        var result = await CreateClient(handler).GetVersionAsync("Pkg", version, CancellationToken.None);

        await Assert.That(result?.Version).IsEqualTo(version);
    }

    [Test]
    public async Task GetAllVersionsAsync_VersionDoesNotParse_IsNotAPrerelease()
    {
        var result = await ReadAsync(Entry("not-a-version"));

        await Assert.That(result.Single().IsPrerelease).IsFalse();
    }

    [Test]
    public async Task GetAllVersionsAsync_DependencyWithNoRange_AllowsAnyVersion()
    {
        var result = await ReadAsync(Entry("1.0.0", new
        {
            dependencyGroups = new[] { new { targetFramework = "net8.0", dependencies = new[] { new { id = "Dep" } } } },
        }));

        await Assert.That(result[0].DependencyGroups["net8.0"].Single())
            .IsEqualTo(new NuGetPackageDependency("Dep", VersionRange.All.ToString()));
    }

    private const int PageFetchLimit = 8;

    [Test]
    public async Task GetAllVersionsAsync_MorePagesThanTheFetchLimit_FetchesUpToTheLimitAtOnce()
    {
        var pages = Enumerable.Range(1, PageFetchLimit + 2)
            .Select(i => (Url: $"https://feed.example.com/v3/registration5-gz-semver2/pkg/page/{i}.json", Version: $"{i}.0.0"))
            .ToList();
        var inner = new FakeCatalogHttpHandler()
            .AddResponse(RegistrationIndexUrl("Pkg"), PagedRegistration([.. pages.Select(p => (p.Url, p.Version, p.Version))]));
        foreach (var (url, version) in pages)
            inner.AddResponse(url, RegistrationPage(url, Entry(version)));
        var handler = new ConcurrencyCountingHandler(inner, holdUntilInFlight: PageFetchLimit);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var result = await new NuGetRegistrationClient(TestFeed.Over(handler), RegistrationsBaseUrl, TestFeed.EmptyCache())
            .GetAllVersionsAsync("Pkg", timeout.Token);

        await Assert.That(result).Count().IsEqualTo(pages.Count);
        await Assert.That(handler.MaxPagesInFlight).IsEqualTo(PageFetchLimit);
    }

    private sealed class ConcurrencyCountingHandler(HttpMessageHandler inner, int holdUntilInFlight) : DelegatingHandler(inner)
    {
        private readonly TaskCompletionSource _enoughInFlight = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _inFlight;
        private int _maxInFlight;

        public int MaxPagesInFlight => Volatile.Read(ref _maxInFlight);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!request.RequestUri!.AbsoluteUri.Contains("/page/", StringComparison.Ordinal))
                return await base.SendAsync(request, cancellationToken);

            var inFlight = Interlocked.Increment(ref _inFlight);
            InterlockedMax(ref _maxInFlight, inFlight);
            if (inFlight >= holdUntilInFlight)
                _enoughInFlight.TrySetResult();
            try
            {
                await _enoughInFlight.Task.WaitAsync(cancellationToken);
                await Task.Delay(50, cancellationToken);
                return await base.SendAsync(request, cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }

        private static void InterlockedMax(ref int target, int value)
        {
            int current;
            while ((current = Volatile.Read(ref target)) < value
                   && Interlocked.CompareExchange(ref target, value, current) != current)
            {
            }
        }
    }
}
