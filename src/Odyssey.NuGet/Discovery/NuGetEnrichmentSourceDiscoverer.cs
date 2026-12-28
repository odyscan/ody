using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using NuGet.Versioning;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.NuGet.Scanner;

namespace Odyssey.NuGet.Discovery;

/// <summary>
/// Reads the NuGet V3 Registration API and emits the package's <c>repository</c> and <c>projectUrl</c> as
/// enrichment-source hints.
/// </summary>
/// <remarks>Reads go through <see cref="NuGetFeed"/>: the credential reaches only the service index's origin.</remarks>
internal sealed partial class NuGetEnrichmentSourceDiscoverer(
    INuGetServiceIndex serviceIndex,
    IHttpClientFactory httpClientFactory,
    ILogger<NuGetEnrichmentSourceDiscoverer> logger)
    : EnrichmentSourceDiscovererBase(NuGetTelemetry.Source, NuGetTelemetry.EnrichSourcesSpanName)
{
    /// <inheritdoc/>
    public override string Ecosystem => NuGetEcosystem.Key;

    /// <inheritdoc/>
    protected override bool TryLocatePackage(string integrationId, string primarySourceUrl, out string location) =>
        integrationId.TryToRegistrationPathSegment(out location);

    /// <inheritdoc/>
    protected override async Task<EnrichmentHint?> FindAsync(
        string location, string primarySourceUrl, AuthCredential credential, CancellationToken cancellationToken)
    {
        var registrationBaseUrl = await serviceIndex.GetRegistrationsBaseUrlAsync(
            primarySourceUrl, credential, cancellationToken);
        var feed = new NuGetFeed(httpClientFactory, primarySourceUrl, credential, logger);
        var indexUrl = $"{registrationBaseUrl.TrimEnd('/')}/{location}/index.json";

        var index = await feed.GetJsonAsync<NuGetRegistrationIndex>(indexUrl, cancellationToken);
        if (index?.Items is null || index.Items.Count == 0)
            return null;

        var collected = await new RegistrationWalk(feed, index.Items, logger, cancellationToken)
            .CollectLatestHintAsync();
        if (collected is null)
            return null;
        var packageHint = WithoutDotnetPlatformRepos(collected);
        return packageHint is null ? null : WithDotnetCoreReleases(packageHint);
    }

    /// <inheritdoc/>
    protected override void LogUnusableId(string reason) =>
        logger.LogWarning("Skipping the search for NuGet enrichment sources: {Reason}", reason);

    /// <inheritdoc/>
    protected override void LogNeedsCredential(HttpRequestException exception, string integrationId, string safeRegistryUrl) =>
        logger.LogDebug(exception,
            "Finding NuGet enrichment sources for package '{PackageId}' at '{FeedUrl}' needs a credential; skipping it",
            integrationId, safeRegistryUrl);

    private const int MaxCatalogLeafFetches = 5;

    private const int MaxStableFirstPageFetches = 2;

    // ponytail: past this many page requests a source's start stays unknown; raise it if a package moved further back.
    private const int MaxStartWalkPageFetches = 10;

    private const int UnknownMajor = -1;

    private const string DotnetVmrRepo = "dotnet/dotnet";

    private const string DotnetCoreUrl = "https://github.com/dotnet/core";

    private static readonly HashSet<string> DotnetProductRepos = new(StringComparer.OrdinalIgnoreCase)
    {
        DotnetVmrRepo, "dotnet/runtime", "dotnet/aspnetcore", "dotnet/efcore", "dotnet/winforms",
    };

    private static readonly HashSet<string> DotnetPlatformOnlyRepos = new(StringComparer.OrdinalIgnoreCase)
    {
        "dotnet/corefx", "dotnet/coreclr",
    };

    private static int Major(string? version) =>
        NuGetVersion.TryParse(version, out var parsed) ? parsed.Major : UnknownMajor;

    private static bool IsDotnetVmr(string? repositoryUrl) =>
        repositoryUrl is not null
        && GitHubRepo.Parse(repositoryUrl)?.FullName is { } repo
        && repo.Equals(DotnetVmrRepo, StringComparison.OrdinalIgnoreCase);

    private static (string Url, string Name)? GitHubRepository(string? url) =>
        url is not null && GitHubRepo.Parse(url)?.FullName is { } name ? (url, name) : null;

    private static bool IsDotnetProductRepo(UrlCandidate candidate) =>
        candidate.Kind == UrlKind.Repository
        && GitHubRepo.Parse(candidate.Url)?.FullName is { } repo
        && DotnetProductRepos.Contains(repo);

    private static bool IsDotnetPlatformOnlyRepo(string url) =>
        GitHubRepo.Parse(url)?.FullName is { } repo && DotnetPlatformOnlyRepos.Contains(repo);

    private static EnrichmentHint? WithoutDotnetPlatformRepos(EnrichmentHint hint)
    {
        var candidates = hint.Candidates.Where(c => !IsDotnetPlatformOnlyRepo(c.Url)).ToList();
        return candidates.Count == 0 ? null : new EnrichmentHint(candidates);
    }

    private static EnrichmentHint WithDotnetCoreReleases(EnrichmentHint hint)
    {
        var candidates = hint.Candidates.ToList();
        var productRepo = candidates.FindIndex(IsDotnetProductRepo);
        if (productRepo < 0)
            return hint;

        candidates.Insert(productRepo + 1, new UrlCandidate(DotnetCoreUrl, UrlKind.Repository));
        candidates.RemoveAll(c => c.Kind == UrlKind.Repository && IsDotnetVmr(c.Url));
        return new EnrichmentHint(candidates);
    }

    private static bool IsInlined(NuGetRegistrationPage page) => page.Items is { Count: > 0 };

    private sealed record VmrFallback(EnrichmentHint Hint, int Major);

    /// <summary>
    /// A move to another repository at <paramref name="FirstVersion"/>. <paramref name="PreviousVersion"/>, the one
    /// below it, still names <paramref name="Previous"/>; <paramref name="Summary"/> is its entry.
    /// </summary>
    private sealed record Move(
        string FirstVersion, string PreviousVersion, NuGetCatalogEntry Summary, (string Url, string Name) Previous);

    private sealed record NuGetRegistrationIndex(
        [property: JsonPropertyName("items")] List<NuGetRegistrationPage>? Items);

    private sealed record NuGetRegistrationPage(
        [property: JsonPropertyName("@id")] string? Id,
        [property: JsonPropertyName("items")] List<NuGetRegistrationLeaf>? Items);

    private sealed record NuGetRegistrationLeaf(
        [property: JsonPropertyName("catalogEntry")] NuGetCatalogEntry? CatalogEntry);

    private sealed record NuGetCatalogEntry(
        [property: JsonPropertyName("@id")] string? Id,
        [property: JsonPropertyName("version")] string? Version,
        [property: JsonPropertyName("projectUrl")] string? ProjectUrl,
        [property: JsonPropertyName("repository"), JsonConverter(typeof(ObjectOrMissingRepositoryConverter))]
        NuGetRepository? Repository);

    private sealed record NuGetRepository(
        [property: JsonPropertyName("url")] string? Url);

    /// <summary>NuGet's catalog sends an empty string for some packages that name no repository.</summary>
    private sealed class ObjectOrMissingRepositoryConverter : JsonConverter<NuGetRepository>
    {
        public override NuGetRepository? Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.StartObject)
                return JsonSerializer.Deserialize<NuGetRepository>(ref reader, options);

            reader.Skip();
            return null;
        }

        public override void Write(Utf8JsonWriter writer, NuGetRepository value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
