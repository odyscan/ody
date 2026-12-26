using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Orchestration.Scanning.GitHubTokens;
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

    private async Task<ProbeOutcome> ProbeChangelogAsync(RepoTarget target, CancellationToken ct) =>
        await ListChangelogAsync(target, ct) ?? await GuessChangelogAsync(target, ct);

    /// <summary>
    /// The changelog the target's folder lists, from one GitHub API request, or null to guess the names instead:
    /// without a token, when the listing fails, or when it may be cut short. Only a developer's own scan lists,
    /// since its token is theirs; without a token a listing would spend the 60 API requests an hour GitHub allows.
    /// </summary>
    private async Task<ProbeOutcome?> ListChangelogAsync(RepoTarget target, CancellationToken ct)
    {
        if (gitHubToken is null || tenancy != Tenancy.SingleTenant)
            return null;

        var url = $"https://api.github.com/repos/{target.Owner}/{target.Repo}/contents/{target.Folder}";
        var credential = (await gitHubToken.GetCredentialAsync()).ForGitHubSource(url);
        if (credential.IsAnonymous)
            return null;

        try
        {
            using var timeout = PerProbeTimeout(ct);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            credential.ApplyTo(request);
            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                logger.LogDebug("Listing {Url} answered 404; no changelog there", url);
                return ProbeOutcome.Nothing;
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogDebug("Listing {Url} answered {Status}; guessing changelog names", url, (int)response.StatusCode);
                return null;
            }

            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var listing = await JsonDocument.ParseAsync(body, cancellationToken: timeout.Token);
            return ChangelogIn(target, listing.RootElement);
        }
        catch (Exception ex) when (ex.IsPublicAddressRefusal())
        {
            logger.LogWarning(ex, "Listing {Url} refused: the address is not public; guessing changelog names", url);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogDebug(ex, "Listing {Url} failed; guessing changelog names", url);
            return null;
        }
    }

    /// <summary>
    /// The first changelog name the listing holds, spelled as listed, since GitHub paths are case-sensitive. Null
    /// when it is not a folder's listing, or when GitHub may have cut it short and it names no changelog.
    /// </summary>
    private static ProbeOutcome? ChangelogIn(RepoTarget target, JsonElement listing)
    {
        if (listing.ValueKind != JsonValueKind.Array)
            return null;

        var files = new HashSet<string>(listing.EnumerateArray().Select(FileName).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        var listed = ChangelogFileNames.All.FirstOrDefault(files.Contains) is { } name && files.TryGetValue(name, out var file) ? file : null;
        if (listed is null && listing.GetArrayLength() >= MaxListedEntries)
            return null;

        return new ProbeOutcome(listed is null ? null : ChangelogSource(target, listed));
    }

    /// <summary>The contents API lists at most this many entries per folder.</summary>
    private const int MaxListedEntries = 1000;

    /// <summary>A listed file's name; a symlink counts, as raw.githubusercontent.com serves its target.</summary>
    private static string? FileName(JsonElement entry) =>
        entry.ValueKind == JsonValueKind.Object
        && entry.TryGetProperty("type", out var type) && (type.ValueEquals("file") || type.ValueEquals("symlink"))
        && entry.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
            ? name.GetString()
            : null;

    private async Task<ProbeOutcome> GuessChangelogAsync(RepoTarget target, CancellationToken ct)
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
        var url = new GitHubRepo(target.Owner, target.Repo).RawContentUrl($"HEAD/{PathOf(target, filename)}");
        return SendProbeAsync("Changelog probe", url, onRefusal: ProbeOutcome.Refusal, onFinalFailure: ProbeOutcome.Nothing, async token =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url).AsSpeculative();
            using var response = await client.SendAsync(request, token);

            return response.IsSuccessStatusCode
                ? new ProbeOutcome(ChangelogSource(target, filename))
                : new ProbeOutcome(null, RetryableStatusFailure(response, url));
        }, ct);
    }

    private static string PathOf(RepoTarget target, string filename) =>
        target.Folder.Length > 0 ? $"{target.Folder}/{filename}" : filename;

    /// <summary>
    /// The changelog at the target's folder. It is passed on as its page, which names its path, unless it is a root
    /// file under a name the enricher tries itself.
    /// </summary>
    private static DiscoveredEnrichmentSource ChangelogSource(RepoTarget target, string filename)
    {
        var path = PathOf(target, filename);
        var repository = new GitHubRepo(target.Owner, target.Repo);
        var enricherTriesIt = target.Folder.Length == 0 && ChangelogFileNames.All.Contains(filename, StringComparer.Ordinal);
        return new DiscoveredEnrichmentSource(
            Type: ScanSourceType.Changelog,
            Url: enricherTriesIt ? repository.RawContentUrl($"HEAD/{path}") : repository.BlobUrl($"HEAD/{path}"),
            Name: path,
            Description: "Changelog file in the repository",
            IsVerified: true)
        {
            FirstVersion = target.FirstVersion,
            EndVersion = target.EndVersion,
        };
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

        var fileUrl = new Uri(url).ToGitHubFileUrl() ?? url;
        return await SendProbeAsync("Changelog read", fileUrl, onRefusal: root, onFinalFailure: root, async token =>
        {
            using var response = await httpClientFactory.CreateClient(HttpClientName)
                .GetAsync(fileUrl, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode)
                return RetryableStatusFailure(response, fileUrl) is { } failure ? new ProbeOutcome(null, failure) : root;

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
