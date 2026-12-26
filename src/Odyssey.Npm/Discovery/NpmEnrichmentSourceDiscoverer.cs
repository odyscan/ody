using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;
using Odyssey.Npm.Scanner;

namespace Odyssey.Npm.Discovery;

/// <summary>
/// Reads the npm packument and emits its <c>repository</c> and <c>homepage</c> URLs as enrichment-source
/// hints.
/// </summary>
internal sealed class NpmEnrichmentSourceDiscoverer(
    HttpClient httpClient,
    ILogger<NpmEnrichmentSourceDiscoverer> logger)
    : EnrichmentSourceDiscovererBase(NpmTelemetry.Source, NpmTelemetry.EnrichSourcesSpanName)
{
    private const int TreeSegmentIndex = 2;
    private const int FolderStartIndex = 4;

    public override string Ecosystem => NpmEcosystem.Key;

    protected override bool TryLocatePackage(string integrationId, string primarySourceUrl, out string location) =>
        NpmRegistryUrl.TryForPackage(primarySourceUrl, integrationId, out location);

    protected override async Task<EnrichmentHint?> FindAsync(
        string location, string primarySourceUrl, AuthCredential credential, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, location);
        request.AttachScopedCredential(
            credential, Uri.TryCreate(primarySourceUrl, UriKind.Absolute, out var origin) ? origin : null, logger);
        using var response = await httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        var packument = await response.Content.ReadFromJsonAsync<NpmPackumentSlim>(cancellationToken);
        if (packument is null)
            return null;

        var repository = packument.Repository;
        var folder = repository?.Directory ?? HomepageFolder(repository?.Url, packument.Homepage);
        var repositoryUrl = repository?.Url is { } repoUrl ? UrlOf(repoUrl, folder) : null;

        var hint = EnrichmentHint.From(
            (repositoryUrl, UrlKind.Repository),
            (packument.Homepage, UrlKind.Homepage));
        return hint is null ? null : WithStartFromHistory(hint, packument, repositoryUrl);
    }

    protected override void LogUnusableId(string reason) =>
        logger.LogWarning("Skipping the search for npm enrichment sources: {Reason}", reason);

    protected override void LogNeedsCredential(HttpRequestException exception, string integrationId, string safeRegistryUrl) =>
        logger.LogDebug(exception,
            "Finding npm enrichment sources for package '{PackageId}' at '{RegistryUrl}' needs a credential; skipping it",
            integrationId, safeRegistryUrl);

    private static string? HomepageFolder(string? repositoryUrl, string? homepage)
    {
        if (repositoryUrl is null || homepage is null || !Uri.TryCreate(homepage, UriKind.Absolute, out var uri)
            || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || GitHubRepo.Parse(repositoryUrl)?.FullName is not { } repoName
            || !repoName.Equals(GitHubRepo.Parse(homepage)?.FullName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var segments = uri.AbsolutePath.Trim('/').Split('/');
        return segments.Length > FolderStartIndex
            && segments[TreeSegmentIndex].Equals("tree", StringComparison.OrdinalIgnoreCase)
                ? string.Join('/', segments[FolderStartIndex..])
                : null;
    }

    private static EnrichmentHint WithStartFromHistory(EnrichmentHint hint, NpmPackumentSlim packument, string? repositoryUrl)
    {
        if (repositoryUrl is null || GitHubRepo.Parse(repositoryUrl)?.FullName is not { } sourceRepo
            || packument.DistTags?.GetValueOrDefault("latest") is not { } source
            || packument.Versions?.ContainsKey(source) is not true)
        {
            return hint;
        }

        string[] newestFirst = [.. VersionNormalizer.Sort(packument.Versions.Keys).Reverse().SkipWhile(v => v != source)];
        if (FindMove(sourceRepo, newestFirst, packument.Versions) is not { } move)
            return hint;

        var earlierMove = FindMove(move.PreviousRepo, newestFirst[move.PreviousIndex..], packument.Versions);
        return hint.WithStart(
            move.Start with { PreviousStart = earlierMove?.Start },
            new HashSet<string>([sourceRepo], StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The newest move to <paramref name="repo"/>, whose newest version comes first in <paramref name="newestFirst"/>.
    /// Two versions in a row must name the previous repository, since one alone can be a typo.
    /// </summary>
    private static Move? FindMove(string repo, string[] newestFirst, Dictionary<string, NpmVersionSlim?> versions)
    {
        Move? unconfirmed = null;
        for (var i = 1; i < newestFirst.Length; i++)
        {
            var repository = versions[newestFirst[i]]?.Repository;
            if (repository?.Url is not { } url || GitHubRepo.Parse(url)?.FullName is not { } name)
                continue;

            if (name.Equals(repo, StringComparison.OrdinalIgnoreCase))
                unconfirmed = null;
            else if (name.Equals(unconfirmed?.PreviousRepo, StringComparison.OrdinalIgnoreCase))
                return unconfirmed;
            else
                unconfirmed = new Move(new SourceStart(newestFirst[i - 1], UrlOf(url, repository.Directory)), name, i);
        }

        return null;
    }

    private static string UrlOf(string repositoryUrl, string? folder) =>
        folder is null ? repositoryUrl : GitHubUrl.FolderUrl(repositoryUrl, folder) ?? repositoryUrl;

    /// <summary>
    /// A move from <paramref name="PreviousRepo"/>. The version at <paramref name="PreviousIndex"/> is the newest that
    /// names it.
    /// </summary>
    private sealed record Move(SourceStart Start, string PreviousRepo, int PreviousIndex);

    private sealed record NpmPackumentSlim(
        [property: JsonPropertyName("repository")] NpmRepository? Repository,
        [property: JsonPropertyName("homepage"), JsonConverter(typeof(NpmStringConverter))] string? Homepage,
        [property: JsonPropertyName("dist-tags"), JsonConverter(typeof(NpmStringMapConverter))] Dictionary<string, string>? DistTags,
        [property: JsonPropertyName("versions"), JsonConverter(typeof(NpmVersionsConverter))] Dictionary<string, NpmVersionSlim?>? Versions);

    private sealed record NpmVersionSlim(
        [property: JsonPropertyName("repository")] NpmRepository? Repository);

    private sealed class NpmVersionsConverter : JsonConverter<Dictionary<string, NpmVersionSlim?>>
    {
        public override Dictionary<string, NpmVersionSlim?>? Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                reader.Skip();
                return null;
            }

            var versions = new Dictionary<string, NpmVersionSlim?>();
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var version = reader.GetString()!;
                reader.Read();
                if (reader.TokenType == JsonTokenType.StartObject)
                {
                    versions[version] = JsonSerializer.Deserialize<NpmVersionSlim>(ref reader, options);
                }
                else
                {
                    reader.Skip();
                    versions[version] = null;
                }
            }

            return versions;
        }

        public override void Write(
            Utf8JsonWriter writer, Dictionary<string, NpmVersionSlim?> value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
