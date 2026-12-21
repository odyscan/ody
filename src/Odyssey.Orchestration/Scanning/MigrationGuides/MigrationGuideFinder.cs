using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.Probers;

namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>
/// Finds a repository's migration guides. With a GitHub token on a developer's own scan, the root and its <c>docs</c>
/// folder are listed, two requests at most; otherwise only the root names are tried, which costs no API quota.
/// </summary>
public sealed class MigrationGuideFinder(
    IHttpClientFactory httpClientFactory,
    ILogger<MigrationGuideFinder> logger,
    Tenancy tenancy,
    AmbientGitHubTokenReader? gitHubToken)
{
    private static readonly string[] RootNames = ["MIGRATION.md", "UPGRADING.md", "UPGRADE.md", "BREAKING_CHANGES.md"];

    /// <summary>The guides found, or null when GitHub gave no answer, so the next scan looks again.</summary>
    public async Task<IReadOnlyList<MigrationGuide>?> FindAsync(GitHubRepo repository, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        var client = httpClientFactory.CreateClient(EnrichmentSourceProber.HttpClientName);
        try
        {
            var paths = await ListTreeAsync(client, repository, cancellationToken).ConfigureAwait(false)
                ?? await GuessRootNamesAsync(client, repository, cancellationToken).ConfigureAwait(false);
            if (paths is null)
            {
                return null;
            }

            return
            [
                .. MigrationGuidePaths.Pick(paths)
                    .Select(guide => new MigrationGuide(guide.Major, repository.BlobUrl($"HEAD/{Escaped(guide.Path)}"))),
            ];
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException
                                   || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogDebug(ex, "Could not look up the migration guides of {Repository}", repository.FullName);
            return null;
        }
    }

    private static string Escaped(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    /// <summary>
    /// The root's files and every file under its <c>docs</c> folder, or null to guess the root names instead. Not the
    /// whole tree: a large monorepo's runs to megabytes, and guides sit at the root or under <c>docs</c>.
    /// </summary>
    private async Task<IReadOnlyList<string>?> ListTreeAsync(
        HttpClient client, GitHubRepo repository, CancellationToken cancellationToken)
    {
        if (gitHubToken is null || tenancy != Tenancy.SingleTenant)
        {
            return null;
        }

        var trees = $"https://api.github.com/repos/{repository.FullName}/git/trees";
        var credential = (await gitHubToken.GetCredentialAsync().ConfigureAwait(false)).ForGitHubSource(trees);
        if (credential.IsAnonymous)
        {
            return null;
        }

        var root = await EntriesAsync(client, credential, $"{trees}/HEAD", cancellationToken).ConfigureAwait(false);
        if (root?.FirstOrDefault(e => e.Type == "tree" && e.Path.Equals("docs", StringComparison.OrdinalIgnoreCase)) is not { } docs)
        {
            return root is null ? null : Files(root, prefix: string.Empty);
        }

        var underDocs = await EntriesAsync(client, credential, $"{trees}/{docs.Sha}?recursive=1", cancellationToken).ConfigureAwait(false);
        return underDocs is null ? null : [.. Files(root, prefix: string.Empty), .. Files(underDocs, prefix: docs.Path + "/")];
    }

    private static string[] Files(IEnumerable<TreeEntry> entries, string prefix) =>
        [.. entries.Where(e => e.Type == "blob").Select(e => prefix + e.Path)];

    /// <summary>A tree's entries; empty for a repository with none, null when GitHub refused the listing.</summary>
    private async Task<IReadOnlyList<TreeEntry>?> EntriesAsync(
        HttpClient client, AuthCredential credential, string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        credential.ApplyTo(request);
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return [];
        }

        if (!response.IsSuccessStatusCode)
        {
            logger.LogDebug("Listing {Url} answered {Status}; trying the root names", url, (int)response.StatusCode);
            return null;
        }

        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var tree = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken).ConfigureAwait(false);
        return tree.RootElement.TryGetProperty("tree", out var entries) && entries.ValueKind == JsonValueKind.Array
            ? [.. entries.EnumerateArray().Select(TreeEntry.Read).OfType<TreeEntry>()]
            : null;
    }

    private sealed record TreeEntry(string Path, string Type, string Sha)
    {
        public static TreeEntry? Read(JsonElement entry) =>
            entry.ValueKind == JsonValueKind.Object
            && entry.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String
            && entry.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String
            && entry.TryGetProperty("sha", out var sha) && sha.ValueKind == JsonValueKind.String
                ? new TreeEntry(path.GetString()!, type.GetString()!, sha.GetString()!)
                : null;
    }

    /// <summary>The root names that exist, or null when a guess was rate-limited or failed, so none is taken as absent.</summary>
    private async Task<IReadOnlyList<string>?> GuessRootNamesAsync(
        HttpClient client, GitHubRepo repository, CancellationToken cancellationToken)
    {
        var answers = await Task.WhenAll(RootNames.Select(async name =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, repository.RawContentUrl($"HEAD/{name}")).AsSpeculative();
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return (Name: name, Status: (int)response.StatusCode);
        })).ConfigureAwait(false);

        if (answers.FirstOrDefault(a => a.Status is 429 or >= 500) is { Name: not null } failed)
        {
            logger.LogDebug("Guessing {Name} in {Repository} answered {Status}", failed.Name, repository.FullName, failed.Status);
            return null;
        }

        return [.. answers.Where(a => a.Status is >= 200 and < 300).Select(a => a.Name)];
    }
}
