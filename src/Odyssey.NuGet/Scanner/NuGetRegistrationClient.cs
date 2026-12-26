using System.Net;
using NuGet.Frameworks;
using NuGet.Versioning;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.NuGet.Scanner;

/// <summary>
/// Reads a package's versions from the V3 registration resource: its index, then any page the index
/// does not inline.
/// </summary>
internal sealed class NuGetRegistrationClient(NuGetFeed feed, string registrationsBaseUrl, NuGetRegistrationCache cache)
    : INuGetRegistrationClient
{
    /// <summary>The dependency group target of a group that names no framework.</summary>
    internal const string AnyFramework = "any";

    private const int UnlistedPublishedYear = 1900;

    private const int MaxConcurrentPageFetches = 8;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<NuGetVersionMetadata>> GetAllVersionsAsync(
        string packageId,
        CancellationToken cancellationToken)
    {
        var entries = await GetCatalogEntriesAsync(packageId, cancellationToken);

        return [.. entries.Select(ToVersionMetadata)];
    }

    /// <inheritdoc/>
    public async Task<NuGetVersionMetadata?> GetVersionAsync(
        string packageId,
        string version,
        CancellationToken cancellationToken)
    {
        var entry = await FindEntryAsync(packageId, version, cancellationToken);
        return entry is null ? null : ToVersionMetadata(entry);
    }

    /// <inheritdoc/>
    public async Task<string> FindCatalogEntryUrlAsync(
        string packageId,
        string version,
        CancellationToken cancellationToken) =>
        (await FindEntryAsync(packageId, version, cancellationToken))?.Url ?? string.Empty;

    /// <summary>
    /// Every catalog entry for <paramref name="packageId"/>, listed or not, as the feed has them now. Empty when the
    /// feed does not hold the package.
    /// </summary>
    internal Task<IReadOnlyList<RegistrationCatalogEntry>> GetCatalogEntriesAsync(
        string packageId, CancellationToken cancellationToken) =>
        ReadEntriesAsync(packageId, readPage: _ => true, useKept: false, cancellationToken);

    private async Task<RegistrationCatalogEntry?> FindEntryAsync(
        string packageId, string version, CancellationToken cancellationToken)
    {
        if (!NuGetVersion.TryParse(version, out var wanted))
            return null;

        var entries = await ReadEntriesAsync(packageId, page => MayHold(page, wanted), useKept: true, cancellationToken);
        return entries.FirstOrDefault(e => ParseVersion(e) == wanted);
    }

    private async Task<IReadOnlyList<RegistrationCatalogEntry>> ReadEntriesAsync(
        string packageId, Func<RegistrationPage, bool> readPage, bool useKept, CancellationToken cancellationToken)
    {
        var indexUrl = $"{registrationsBaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(packageId.ToLowerInvariant())}/index.json";
        var index = await ReadAsync(cache.Indexes, indexUrl, useKept, cancellationToken);
        if (index is null)
            return [];

        using var throttle = new SemaphoreSlim(MaxConcurrentPageFetches);
        var leavesByPage = await Task.WhenAll((index.Items ?? [])
            .Where(readPage)
            .Select(async page =>
            {
                if (page.Items is not null)
                    return page.Items;

                await throttle.WaitAsync(cancellationToken);
                try { return await ReadPageItemsAsync(page.Id, useKept, cancellationToken); }
                finally { throttle.Release(); }
            }));

        return [.. leavesByPage.SelectMany(leaves => leaves).Select(l => l.CatalogEntry).OfType<RegistrationCatalogEntry>()];
    }

    /// <summary>
    /// Reads a document and keeps it. One that is gone or too big replaces nothing, so the older answer is dropped. An
    /// answer already kept is used only when <paramref name="useKept"/>.
    /// </summary>
    private async Task<T?> ReadAsync<T>(
        ExpiringCache<NuGetFeedRequest, T?> kept, string url, bool useKept, CancellationToken cancellationToken)
        where T : class
    {
        if (useKept)
            return await kept.GetOrAddAsync(feed.RequestFor(url), FetchAsync, cancellationToken);

        var (document, keep) = await FetchAsync(cancellationToken);
        if (keep)
            kept.Set(feed.RequestFor(url), document);
        else
            kept.Remove(feed.RequestFor(url));
        return document;

        async Task<(T? Document, bool Keep)> FetchAsync(CancellationToken token)
        {
            var (document, bytes) = await feed.GetSizedJsonAsync<T>(url, token);
            return (document, document is not null && bytes <= NuGetRegistrationCache.MaxDocumentBytes);
        }
    }

    /// <summary>False only when the page's bounds parse and leave <paramref name="version"/> outside them.</summary>
    private static bool MayHold(RegistrationPage page, NuGetVersion version) =>
        !NuGetVersion.TryParse(page.Lower, out var lower)
        || !NuGetVersion.TryParse(page.Upper, out var upper)
        || (version >= lower && version <= upper);

    private async Task<List<RegistrationLeaf>> ReadPageItemsAsync(string pageUrl, bool useKept, CancellationToken cancellationToken)
    {
        var page = await ReadAsync(cache.Pages, pageUrl, useKept, cancellationToken);
        return page?.Items ?? throw new HttpRequestException(
            $"The NuGet feed did not return the registration page '{pageUrl.ToCredentialSafeUrl()}' that its index lists.",
            inner: null,
            page is null ? HttpStatusCode.NotFound : null);
    }

    internal static bool IsListed(RegistrationCatalogEntry entry) =>
        entry.Listed != false && entry.Published?.Year != UnlistedPublishedYear;

    private static DateTime? PublishedAt(RegistrationCatalogEntry entry) =>
        entry.Published is { } published && published.Year != UnlistedPublishedYear
            ? published.UtcDateTime
            : null;

    internal static NuGetVersion? ParseVersion(RegistrationCatalogEntry entry) =>
        NuGetVersion.TryParse(entry.Version, out var version) ? version : null;

    /// <summary>The short folder name of the group's framework, or <see cref="AnyFramework"/>.</summary>
    internal static string TargetFrameworkOf(RegistrationDependencyGroup group) =>
        string.IsNullOrWhiteSpace(group.TargetFramework)
            ? AnyFramework
            : NuGetFramework.Parse(group.TargetFramework).GetShortFolderName();

    private static NuGetVersionMetadata ToVersionMetadata(RegistrationCatalogEntry entry)
    {
        var version = ParseVersion(entry);
        var tfms = new List<string>();
        var deps = new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>();

        foreach (var group in entry.DependencyGroups ?? [])
        {
            var tfm = TargetFrameworkOf(group);
            if (!tfms.Contains(tfm))
                tfms.Add(tfm);

            deps[tfm] = [.. (group.Dependencies ?? []).Select(d => new NuGetPackageDependency(d.Id, NormalizeRange(d.Range)))];
        }

        return new NuGetVersionMetadata(
            Version: version?.ToNormalizedString() ?? entry.Version,
            PublishedAt: PublishedAt(entry),
            IsPrerelease: version?.IsPrerelease ?? false,
            IsListed: IsListed(entry),
            IsDeprecated: entry.Deprecation is not null,
            DeprecationMessage: entry.Deprecation?.Message,
            AlternatePackageId: entry.Deprecation?.AlternatePackage?.Id ?? string.Empty,
            LicenseExpression: string.IsNullOrWhiteSpace(entry.LicenseExpression) ? null : entry.LicenseExpression,
            TargetFrameworks: tfms,
            DependencyGroups: deps)
        {
            Homepage = entry.ProjectUrl ?? string.Empty,
        };
    }

    /// <summary>A range as NuGet normalizes it: <c>13.0.1</c> reads <c>[13.0.1, )</c>; absent is any version.</summary>
    private static string NormalizeRange(string? range) =>
        string.IsNullOrWhiteSpace(range)
            ? VersionRange.All.ToString()
            : VersionRange.TryParse(range, out var parsed) ? parsed.ToString() : range;
}
