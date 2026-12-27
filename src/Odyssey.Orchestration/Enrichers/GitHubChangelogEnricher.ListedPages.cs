using System.Diagnostics;
using System.Text.RegularExpressions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Discovery.KnownSources;
using Odyssey.Orchestration.ReleasePages;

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

        var otherProducts = KnownSourceList.OtherProductsOn(url);
        if (page.MainSectionOf(version, otherProducts) is { } section)
        {
            var sections = otherProducts
                .Select(product => page.SectionOf(version, product) is { } other ? LabelItems(product, other) : null)
                .OfType<string>()
                .Prepend(section);
            return new VersionEnrichment(
                ScanSourceType.Changelog, string.Join("\n\n", sections), url, EnrichmentKind.ChangelogSection);
        }

        RecordMiss(url, page.Text.Length, version, isReadable: page.ListsVersions, activity);
        return null;
    }

    /// <summary>
    /// <paramref name="section"/> with the product's name on each list item, since a report shows items without the
    /// heading they were under. A label over nested items, such as <c>- Breaking:</c>, and code stay as they are.
    /// </summary>
    private static string LabelItems(string product, string section) =>
        string.Join('\n', PageMarkdown.MarkCode(section.Split('\n')).Select(line =>
            line.IsCode ? line.Text : ItemMarkerRegex().Replace(line.Text, marker => $"{marker.Value}{product} - ")));

    [GeneratedRegex(
        @"^ *(?:-|\d+\.) (?!\*{0,2}[\p{L}\p{N}']+(?:[ -][\p{L}\p{N}']+)?\*{0,2}:\*{0,2}$)",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex ItemMarkerRegex();
}
