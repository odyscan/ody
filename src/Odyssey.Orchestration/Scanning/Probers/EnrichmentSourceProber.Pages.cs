using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Probers;

internal sealed partial class EnrichmentSourceProber
{
    /// <summary>A <c>&lt;link rel="alternate" type="application/rss+xml" href="..."&gt;</c> in any attribute order.</summary>
    [GeneratedRegex(
        """<link\s[^>]*\brel=["']alternate["'][^>]*\btype=["']application/rss\+xml["'][^>]*\bhref=["'](?<href>[^"']+)["'][^>]*>|<link\s[^>]*\btype=["']application/rss\+xml["'][^>]*\brel=["']alternate["'][^>]*\bhref=["'](?<href>[^"']+)["'][^>]*>|<link\s[^>]*\bhref=["'](?<href>[^"']+)["'][^>]*\brel=["']alternate["'][^>]*\btype=["']application/rss\+xml["'][^>]*>|<link\s[^>]*\bhref=["'](?<href>[^"']+)["'][^>]*\btype=["']application/rss\+xml["'][^>]*\brel=["']alternate["'][^>]*>""",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex RssLinkTagRegex();

    private Task<ProbeOutcome> ProbePageAsync(string projectUrl, CancellationToken budget) =>
        SendProbeAsync("Page probe", projectUrl, onRefusal: ProbeOutcome.Nothing, onFinalFailure: ProbeOutcome.Nothing, async ct =>
        {
            var screening = await addressGuard.ScreenUrlAsync(projectUrl, _screeningLevel, ct);
            if (screening is not AddressScreeningOutcome.Allowed)
            {
                logger.LogDebug(
                    "Skipping page probe of '{Url}': the address check returned {Outcome}", projectUrl.ToCredentialSafeUrl(), screening);
                return Unscreened(screening, projectUrl);
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, projectUrl);
            using var response = await httpClientFactory.CreateClient(HttpClientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

            if (!response.IsSuccessStatusCode)
                return new ProbeOutcome(null, RetryableStatusFailure(response, projectUrl));

            if (response.RequestMessage?.RequestUri?.AbsoluteUri is { } landedOn && GitHubRepo.Parse(landedOn) is (var owner, var repo))
                return ProbeOutcome.Redirect(new RepoTarget(owner, repo, GitHubUrl.TreeFolder(landedOn), null));

            var html = await ReadPrefixAsync(response, ct);

            if (ExtractRssUrl(html) is not { } href || !TryMakeAbsolute(projectUrl, href, out var rssUrl))
                return ProbeOutcome.Nothing;

            var feedScreening = await addressGuard.ScreenUrlAsync(rssUrl, _screeningLevel, ct);
            if (feedScreening is not AddressScreeningOutcome.Allowed)
                return Unscreened(feedScreening, rssUrl);

            return new ProbeOutcome(new DiscoveredEnrichmentSource(
                Type: ScanSourceType.Rss,
                Url: rssUrl,
                Name: "RSS Feed",
                Description: "RSS/Atom feed discovered from page metadata",
                IsVerified: true));
        }, budget);

    private static string? ExtractRssUrl(string html) =>
        RssLinkTagRegex().Match(html).Groups["href"] is { Success: true, Value.Length: > 0 } href ? href.Value : null;

    private static bool TryMakeAbsolute(string pageUrl, string href, out string url)
    {
        if (Uri.TryCreate(href, UriKind.Absolute, out var parsed) && parsed.IsHttpOrHttps())
        {
            url = href;
            return true;
        }

        url = Uri.TryCreate(new Uri(pageUrl), href, out var absolute) ? absolute.ToString() : string.Empty;
        return url.Length > 0;
    }
}
