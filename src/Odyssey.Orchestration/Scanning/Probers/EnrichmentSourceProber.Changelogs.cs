using System.Text.RegularExpressions;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Probers;

internal sealed partial class EnrichmentSourceProber
{
    /// <summary>The root changelog probe, plus the folder's for a monorepo package, which may keep both.</summary>
    private IEnumerable<Task<ProbeOutcome>> ProbeChangelogs(RepoTarget target, CancellationToken ct)
    {
        var rootChangelog = ProbeChangelogAsync(target with { Folder = string.Empty }, ct);
        if (target.Folder.Length == 0)
            return [rootChangelog];

        var folderChangelog = ProbeChangelogAsync(target, ct);
        return [folderChangelog, RootUnlessItPointsToFolderAsync(rootChangelog, folderChangelog, ct)];
    }

    private async Task<ProbeOutcome> ProbeChangelogAsync(RepoTarget target, CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        Exception? failure = null;

        foreach (var spellings in ChangelogFileNames.Spellings)
        {
            using var siblings = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var probes = spellings
                .Select(filename => ProbeChangelogFileAsync(client, target, filename, siblings.Token))
                .ToList();

            foreach (var probe in probes)
            {
                var outcome = await probe;
                if (outcome.Source is not null)
                {
                    await siblings.CancelAsync();
                    return outcome;
                }

                if (outcome.Refused)
                {
                    await siblings.CancelAsync();
                    return new ProbeOutcome(null, failure);
                }

                failure ??= outcome.Failure;
            }
        }

        return new ProbeOutcome(null, failure);
    }

    private Task<ProbeOutcome> ProbeChangelogFileAsync(
        HttpClient client, RepoTarget target, string filename, CancellationToken ct)
    {
        var (owner, repo, folder, _) = target;
        var inFolder = folder.Length > 0;
        var path = inFolder ? $"{folder}/{filename}" : filename;
        var repository = new GitHubRepo(owner, repo);
        var url = repository.RawContentUrl($"HEAD/{path}");
        return SendProbeAsync("Changelog probe", url, onRefusal: ProbeOutcome.Refusal, onFinalFailure: ProbeOutcome.Nothing, async token =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url).AsSpeculative();
            using var response = await client.SendAsync(request, token);

            if (response.IsSuccessStatusCode)
            {
                return new ProbeOutcome(new DiscoveredEnrichmentSource(
                    Type: ScanSourceType.Changelog,
                    Url: inFolder ? repository.BlobUrl($"HEAD/{path}") : url,
                    Name: path,
                    Description: "Changelog file in the repository",
                    IsVerified: true)
                {
                    FirstVersion = target.FirstVersion,
                });
            }

            return new ProbeOutcome(null, RetryableStatusFailure(response, url));
        }, ct);
    }

    /// <summary>
    /// The root changelog, unless the text before its first version links to the folder's: then it belongs to
    /// another package, as opentelemetry-js's is the SDK's. The HEAD probe found the file; this GET reads it.
    /// </summary>
    private async Task<ProbeOutcome> RootUnlessItPointsToFolderAsync(
        Task<ProbeOutcome> rootChangelog, Task<ProbeOutcome> folderChangelog, CancellationToken ct)
    {
        var root = await rootChangelog;
        if (root.Source is not { Url: var url }
            || (await folderChangelog).Source is not { } folderSource
            || BlobPath(folderSource.Url) is not { } folderPath)
        {
            return root;
        }

        return await SendProbeAsync("Changelog read", url, onRefusal: root, onFinalFailure: root, async token =>
        {
            using var response = await httpClientFactory.CreateClient(HttpClientName)
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode)
                return RetryableStatusFailure(response, url) is { } failure ? new ProbeOutcome(null, failure) : root;

            return OpensWithLinkTo(await ReadPrefixAsync(response, token), url, folderPath) ? ProbeOutcome.Nothing : root;
        }, ct);
    }

    /// <summary>Whether the text before the first version heading links to <paramref name="folderPath"/>'s file.</summary>
    private static bool OpensWithLinkTo(string changelog, string changelogUrl, string folderPath) =>
        LinkTargetRegex().Matches(VersionHeadingRegex().Split(changelog, 2)[0])
            .Any(m => IsLinkTo(m.Groups["target"].Value, changelogUrl, folderPath));

    /// <summary>
    /// A relative link (<c>api/CHANGELOG.md</c>, <c>./api/CHANGELOG.md</c>, <c>/api/CHANGELOG.md</c>) or the
    /// file's blob page in the changelog's repository.
    /// </summary>
    private static bool IsLinkTo(string target, string changelogUrl, string folderPath) =>
        RelativePath(target).Equals(folderPath, StringComparison.OrdinalIgnoreCase)
        || BlobPath(target) is { } path
            && path.Equals(folderPath, StringComparison.OrdinalIgnoreCase)
            && string.Equals(GitHubRepo.Parse(target)?.FullName, GitHubRepo.Parse(changelogUrl)?.FullName, StringComparison.OrdinalIgnoreCase);

    private static string RelativePath(string target) =>
        target.StartsWith("./", StringComparison.Ordinal) ? target[2..] : target.TrimStart('/');

    /// <summary>The path of a <c>github.com/{owner}/{repo}/blob/{ref}/{path}</c> page (ref is one segment), or null.</summary>
    private static string? BlobPath(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
        && uri.AbsolutePath.Trim('/').Split('/', 5) is [_, _, var route, _, var path]
        && route.Equals("blob", StringComparison.OrdinalIgnoreCase)
            ? path
            : null;

    /// <summary>
    /// A heading naming a version or a release date: <c>## 1.2.0</c>, <c># [3.0.0](...)</c>, <c>## 2024-05-01</c>.
    /// <c>## Unreleased</c> and a title such as <c># SDK 2 Changelog</c> name none.
    /// </summary>
    [GeneratedRegex(@"^#{1,3}\s.*\d+[.-]\d+", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionHeadingRegex();

    /// <summary>A link's target, up to an <c>#anchor</c> or <c>?query</c>, which name a place in the file.</summary>
    [GeneratedRegex(@"\]\(\s*<?(?<target>[^)\s>#?]+)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LinkTargetRegex();
}
