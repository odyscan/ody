using System.Diagnostics;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Enrichers;

internal sealed partial class GitHubChangelogEnricher
{
    /// <summary>
    /// The version's section on a web page of <c>known-sources.json</c>, read without the source's credential, or null
    /// when the page leaves the version out. Throws when the page cannot be read, as it is the package's own source.
    /// </summary>
    private async Task<VersionEnrichment?> ReadListedPageAsync(
        string url, string version, Activity? activity, CancellationToken cancellationToken)
    {
        var answer = await releasePages.ReadAsync(new Uri(url), cancellationToken);
        if (answer.Page is not { } page)
        {
            var message = $"The changelog page {url} could not be read.";
            throw answer.MayAnswerLater ? new TransientHttpRequestException(message) : new HttpRequestException(message);
        }

        if (page.SectionOf(version) is { } section)
            return new VersionEnrichment(ScanSourceType.Changelog, section, url, EnrichmentKind.ChangelogSection);

        RecordMiss(url, page.Text.Length, version, isReadable: page.ListsVersions, activity);
        return null;
    }
}
