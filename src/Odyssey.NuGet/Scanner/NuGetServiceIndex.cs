using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.NuGet.Scanner;

/// <remarks>
/// Only V3 service indexes are supported; a V2 (OData) feed is refused as lacking the resource.
/// </remarks>
internal sealed class NuGetServiceIndex(
    IHttpClientFactory httpClientFactory,
    TimeProvider clock,
    ILogger<NuGetServiceIndex> logger) : INuGetServiceIndex
{
    private static readonly string[] RegistrationTypes =
    [
        "RegistrationsBaseUrl/3.6.0",
        "RegistrationsBaseUrl/3.4.0",
        "RegistrationsBaseUrl/3.0.0-rc",
        "RegistrationsBaseUrl/3.0.0-beta",
        "RegistrationsBaseUrl",
    ];

    private static readonly string[] SearchTypes =
    [
        "SearchQueryService/3.5.0",
        "SearchQueryService/3.0.0-rc",
        "SearchQueryService/3.0.0-beta",
        "SearchQueryService",
    ];

    private static readonly string[] PackageBaseAddressTypes = ["PackageBaseAddress/3.0.0"];

    // ponytail: never evicted; a feed that moves a resource is picked up on restart. Add a TTL if one does.
    private readonly ConcurrentDictionary<(string Url, AuthCredential Credential), IReadOnlyList<ServiceIndexResource>> _resourceCache = new();

    private readonly NuGetRegistrationCache _registrations = new(clock, logger);

    /// <inheritdoc/>
    public async Task<INuGetRegistrationClient> GetRegistrationClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var (feed, resources) = await OpenAsync(serviceIndexUrl, credential, cancellationToken);

        var registrationsBaseUrl = FindResource(resources, RegistrationTypes)
            ?? throw new NuGetFeedCapabilityException(
                $"The feed at '{serviceIndexUrl.ToCredentialSafeUrl()}' has no Registration (PackageMetadata) resource. " +
                "Check that the URL is a NuGet V3 service index.");

        return new NuGetRegistrationClient(feed, registrationsBaseUrl, _registrations);
    }

    /// <inheritdoc/>
    public async Task<INuGetSearchClient> GetSearchClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var (feed, resources) = await OpenAsync(serviceIndexUrl, credential, cancellationToken);

        var searchUrl = FindResource(resources, SearchTypes)
            ?? throw new NuGetFeedCapabilityException(
                $"The feed at '{serviceIndexUrl.ToCredentialSafeUrl()}' has no SearchQueryService resource. " +
                "Check that the URL is a NuGet V3 service index.");

        var details = FindResource(resources, RegistrationTypes) is { } registrationsBaseUrl
            ? new NuGetPackageDetailsClient(new NuGetRegistrationClient(feed, registrationsBaseUrl, _registrations))
            : null;

        return new NuGetSearchClient(feed, searchUrl, details);
    }

    /// <inheritdoc/>
    public async Task<INuGetPackageDetailsClient> GetMetadataClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var (feed, resources) = await OpenAsync(serviceIndexUrl, credential, cancellationToken);

        var registrationsBaseUrl = FindResource(resources, RegistrationTypes)
            ?? throw new NuGetFeedCapabilityException(
                $"The feed at '{serviceIndexUrl.ToCredentialSafeUrl()}' has no PackageMetadata (Registration) resource. " +
                "Check that the URL is a NuGet V3 service index with a Registration endpoint.");

        return new NuGetPackageDetailsClient(new NuGetRegistrationClient(feed, registrationsBaseUrl, _registrations));
    }

    /// <inheritdoc/>
    public async Task<string> GetRegistrationsBaseUrlAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var (_, resources) = await OpenAsync(serviceIndexUrl, credential, cancellationToken);

        return FindResource(resources, RegistrationTypes)
            ?? throw new NuGetFeedCapabilityException(
                $"The feed at '{serviceIndexUrl.ToCredentialSafeUrl()}' has no RegistrationsBaseUrl resource.");
    }

    /// <summary>
    /// The URL of a version's package file, or null when the feed serves none or the id or version is not safe in a URL.
    /// </summary>
    internal Task<string?> FindPackageAsync(SourceDescriptor registrySource, string version, CancellationToken cancellationToken) =>
        FindFileAsync(registrySource, version, (id, versionSegment) => $"{id}.{versionSegment}.nupkg", cancellationToken);

    /// <summary>The URL of a version's nuspec, or null as for <see cref="FindPackageAsync"/>.</summary>
    internal Task<string?> FindNuspecAsync(SourceDescriptor registrySource, string version, CancellationToken cancellationToken) =>
        FindFileAsync(registrySource, version, (id, _) => $"{id}.nuspec", cancellationToken);

    private async Task<string?> FindFileAsync(
        SourceDescriptor registrySource, string version, Func<string, string, string> fileName, CancellationToken cancellationToken)
    {
        if (registrySource.PackageId is not { } package
            || !package.TryToRegistrationPathSegment(out var id)
            || !version.ToLowerInvariant().TryToUrlPathSegment(out var versionSegment))
        {
            return null;
        }

        var (_, resources) = await OpenAsync(registrySource.Url, registrySource.Credential, cancellationToken);
        if (FindResource(resources, PackageBaseAddressTypes) is not { } packages)
            return null;

        return $"{packages.TrimEnd('/')}/{id}/{versionSegment}/{fileName(id, versionSegment)}";
    }

    private async Task<(NuGetFeed Feed, IReadOnlyList<ServiceIndexResource> Resources)> OpenAsync(
        string serviceIndexUrl, AuthCredential credential, CancellationToken cancellationToken)
    {
        var feed = new NuGetFeed(httpClientFactory, serviceIndexUrl, credential, logger);
        if (!_resourceCache.TryGetValue((serviceIndexUrl, credential), out var resources))
        {
            resources = await ReadServiceIndexAsync(feed, cancellationToken);
            _resourceCache[(serviceIndexUrl, credential)] = resources;
        }

        return (feed, resources);
    }

    private static async Task<IReadOnlyList<ServiceIndexResource>> ReadServiceIndexAsync(
        NuGetFeed feed, CancellationToken cancellationToken)
    {
        var index = await feed.GetJsonAsync<ServiceIndexDocument>(feed.ServiceIndexUrl, cancellationToken);

        if (index?.Resources is null || index.Version?.StartsWith("3.", StringComparison.Ordinal) != true)
        {
            throw new NuGetFeedCapabilityException(
                $"'{feed.ServiceIndexUrl.ToCredentialSafeUrl()}' is not a NuGet V3 Service Index. " +
                "Only V3 feeds are supported; the URL usually ends in '/v3/index.json'.");
        }

        return index.Resources;
    }

    /// <summary>The <c>@id</c> of the first resource of the most preferred type the index lists.</summary>
    private static string? FindResource(IReadOnlyList<ServiceIndexResource> resources, string[] typesByPreference) =>
        typesByPreference
            .Select(type => resources.FirstOrDefault(r =>
                r.Types.Contains(type, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(r.Id)))
            .FirstOrDefault(r => r is not null)
            ?.Id;
}
