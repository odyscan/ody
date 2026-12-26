using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Orchestration.Scanning.Probers;

namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>
/// Finds a repository's migration guides. With a GitHub token, the root and its <c>docs</c> folder are listed, and
/// <c>packages</c> when a guide's path could name a package: three requests at most, each sent once more without the
/// token when GitHub rejects it. Without one only the root names are tried, which costs no API quota.
/// </summary>
public sealed class MigrationGuideFinder(
    IHttpClientFactory httpClientFactory,
    ILogger<MigrationGuideFinder> logger)
{
    private static readonly string[] RootNames = ["MIGRATION.md", "UPGRADING.md", "UPGRADE.md", "BREAKING_CHANGES.md"];

    /// <summary>The guides found, or null when GitHub gave no answer, so the next scan looks again.</summary>
    /// <param name="repository">The repository to look in.</param>
    /// <param name="credential">
    /// The host's own token, or none. Never a customer's: findings may be shared, and theirs can list private files.
    /// </param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    public async Task<MigrationGuideListing?> FindAsync(
        GitHubRepo repository, AuthCredential credential, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(credential);
        var client = httpClientFactory.CreateClient(EnrichmentSourceProber.HttpClientName);
        try
        {
            return credential.IsAnonymous
                ? await GuessRootNamesAsync(client, repository, cancellationToken).ConfigureAwait(false)
                : await ListTreeAsync(client, repository, credential, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException
                                   || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogDebug(ex, "Could not look up the migration guides of {Repository}", repository.FullName);
            return null;
        }
    }

    private static MigrationGuideListing ListingOf(
        GitHubRepo repository, IEnumerable<(int? Major, string Path)> guides, IReadOnlyList<string> packageFolders) =>
        new(
            [.. guides.Select(g => new MigrationGuide(g.Major, repository.BlobUrl($"HEAD/{Escaped(g.Path)}")))],
            packageFolders);

    private static string Escaped(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    /// <summary>
    /// The guides at the root and anywhere under its <c>docs</c> folder, or null when a listing was refused: the root
    /// names are not guessed then, since none names a major and the guide that does would be taken as absent. Not the
    /// whole tree: a large monorepo's runs to megabytes, and guides sit at the root or under <c>docs</c>.
    /// </summary>
    private async Task<MigrationGuideListing?> ListTreeAsync(
        HttpClient client, GitHubRepo repository, AuthCredential credential, CancellationToken cancellationToken)
    {
        var trees = $"https://api.github.com/repos/{repository.FullName}/git/trees";
        var root = await EntriesAsync(client, credential, $"{trees}/HEAD", cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return null;
        }

        IReadOnlyList<TreeEntry>? underDocs = [];
        var docs = FolderIn(root, "docs");
        if (docs is not null)
        {
            underDocs = await EntriesAsync(client, credential, $"{trees}/{docs.Sha}?recursive=1", cancellationToken).ConfigureAwait(false);
        }

        if (underDocs is null)
        {
            return null;
        }

        var guides = MigrationGuidePaths.Candidates(
            [.. Files(root, prefix: string.Empty), .. Files(underDocs, prefix: docs?.Path + "/")]);
        if (!guides.Any(g => MigrationGuideListing.CouldNameAPackage(g.Path)) || FolderIn(root, "packages") is not { } packages)
        {
            return ListingOf(repository, guides, packageFolders: []);
        }

        var underPackages = await EntriesAsync(client, credential, $"{trees}/{packages.Sha}", cancellationToken).ConfigureAwait(false);
        return underPackages is null
            ? null
            : ListingOf(repository, guides, [.. underPackages.Where(e => e.Type == "tree").Select(e => e.Path)]);
    }

    private static TreeEntry? FolderIn(IEnumerable<TreeEntry> entries, string name) =>
        entries.FirstOrDefault(e => e.Type == "tree" && e.Path.Equals(name, StringComparison.OrdinalIgnoreCase));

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
            logger.LogDebug("Listing {Url} answered {Status}", url, (int)response.StatusCode);
            var isTokenRejected = !credential.IsAnonymous
                && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                && !response.IsTransientFailure();
            return isTokenRejected
                ? await EntriesAsync(client, AuthCredential.None, url, cancellationToken).ConfigureAwait(false)
                : null;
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

    /// <summary>The root guides that exist, or null when a guess was rate-limited or failed, so none is taken as absent.</summary>
    private async Task<MigrationGuideListing?> GuessRootNamesAsync(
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

        var found = answers.Where(a => a.Status is >= 200 and < 300).Select(a => a.Name);
        return ListingOf(repository, MigrationGuidePaths.Candidates(found), packageFolders: []);
    }
}
