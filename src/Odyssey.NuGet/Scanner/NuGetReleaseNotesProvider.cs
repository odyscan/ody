using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions;

namespace Odyssey.NuGet.Scanner;

/// <summary>Reads a version's <c>releaseNotes</c> from its catalog entry, or the web page or file they point to.</summary>
/// <remarks>
/// The feed can name any host in these values, so the credential goes only to the service index's origin. A private
/// feed that serves its catalog from another host therefore yields no release notes.
/// </remarks>
internal sealed class NuGetReleaseNotesProvider(
    IHttpClientFactory httpClientFactory,
    INuGetServiceIndex serviceIndex,
    ILinkedNotesReader linkedNotes,
    ILogger<NuGetReleaseNotesProvider> logger) : INuGetReleaseNotesProvider
{
    /// <summary>
    /// The cap on a file a <c>releaseNotes</c> URL points at. The same as
    /// <c>GitHubChangelogEnricher.MaxChangelogBytes</c>, since the file is usually a <c>CHANGELOG.md</c>.
    /// </summary>
    internal const int MaxReleaseNotesBytes = 4 * 1024 * 1024;

    /// <inheritdoc/>
    public async Task<NuGetReleaseNotes?> GetReleaseNotesAsync(
        string serviceIndexUrl,
        string packageId,
        string version,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var feed = new NuGetFeed(httpClientFactory, serviceIndexUrl, credential, logger);

        if (!packageId.TryToRegistrationPathSegment(out var packageSegment)
            || !version.TryToUrlPathSegment(out var versionSegment))
        {
            logger.LogWarning(
                "Skipping NuGet release notes for '{PackageId}@{Version}': {Reason}",
                packageId,
                version,
                UriPathSegmentExtensions.UnusableSegmentMessage(
                    packageId.IsUsableAsUrlPathSegment ? version : packageId));
            return null;
        }

        var entryUrl = await FindListedEntryUrlAsync(serviceIndexUrl, packageId, version, credential, cancellationToken);
        if (entryUrl.Length == 0)
            entryUrl = await ReadEntryUrlFromLeafAsync(feed, credential, $"{packageSegment}/{versionSegment}.json", cancellationToken);
        if (entryUrl.Length == 0)
            return null;

        var entry = await FetchJsonAsync<CatalogEntryResponse>(feed, entryUrl, cancellationToken);
        if (string.IsNullOrWhiteSpace(entry?.ReleaseNotes))
            return null;

        var trimmed = entry.ReleaseNotes.Trim();
        if (await linkedNotes.ReadAsync(trimmed, version, cancellationToken) is { } linked)
            return new NuGetReleaseNotes(linked.Text, linked.Url, EnrichmentKind.ChangelogSection);

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var notesUri) || !notesUri.IsHttpOrHttps())
        {
            return new NuGetReleaseNotes(trimmed);
        }

        var notesPage = trimmed.ToCredentialSafeUrl();
        if (notesUri.ToGitHubFileUrl() is not { } fileUrl)
        {
            logger.LogInformation(
                "Skipping the releaseNotes URL '{Url}' for '{PackageId}@{Version}': a GitHub page, not a file.",
                notesPage, packageId, version);
            ReadGaps.ReportUnreadNotesPage(notesPage);
            return null;
        }

        var (text, isRefused) = await FetchStringAsync(feed, fileUrl, cancellationToken);
        if (text is not null)
            return new NuGetReleaseNotes(text, notesPage);

        if (!isRefused)
            ReadGaps.ReportUnreadNotesPage(notesPage);
        return null;
    }

    /// <summary>The entry the package's version list names, or empty when it names none or cannot be read.</summary>
    private async Task<string> FindListedEntryUrlAsync(
        string serviceIndexUrl, string packageId, string version, AuthCredential credential, CancellationToken cancellationToken)
    {
        try
        {
            var registration = await serviceIndex.GetRegistrationClientAsync(serviceIndexUrl, credential, cancellationToken);
            return await registration.FindCatalogEntryUrlAsync(packageId, version, cancellationToken);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogInformation(
                ex,
                "The version list of '{PackageId}' could not be read; reading the registration of {Version} instead.",
                packageId, version);
            return string.Empty;
        }
    }

    /// <summary>The entry the version's own registration document names, for when the version list gives none.</summary>
    private async Task<string> ReadEntryUrlFromLeafAsync(
        NuGetFeed feed, AuthCredential credential, string leafPath, CancellationToken cancellationToken)
    {
        var registrationsBaseUrl = await serviceIndex
            .GetRegistrationsBaseUrlAsync(feed.ServiceIndexUrl, credential, cancellationToken);
        var leaf = await FetchJsonAsync<RegistrationLeafResponse>(
            feed, $"{registrationsBaseUrl.TrimEnd('/')}/{leafPath}", cancellationToken);
        return leaf?.CatalogEntry?.Trim() ?? string.Empty;
    }

    private static bool LooksLikeHtmlDocument(string body)
    {
        var head = body.AsSpan().TrimStart();
        return head.StartsWith("<!doctype", StringComparison.OrdinalIgnoreCase)
            || head.StartsWith("<html", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<T?> FetchJsonAsync<T>(
        NuGetFeed feed, string url, CancellationToken ct)
    {
        using var response = (await SendAsync(feed, url, ct)).Response;
        if (response is null || !response.IsSuccessStatusCode)
            return default;

        return await response.Content.ReadFromJsonAsync<T>(NuGetSerializerOptions.Default, ct);
    }

    /// <summary>The text, or null, and whether the host was refused: such a link must not reach a report either.</summary>
    private async Task<(string? Text, bool IsRefused)> FetchStringAsync(
        NuGetFeed feed, string url, CancellationToken ct)
    {
        var (answer, isRefused) = await SendAsync(feed, url, ct, MaxReleaseNotesBytes);
        using var response = answer;
        if (response is null || !response.IsSuccessStatusCode)
            return (null, isRefused);

        var body = await response.Content.ReadAsStringAsync(ct);
        var declaredHtml = string.Equals(
            response.Content.Headers.ContentType?.MediaType, "text/html", StringComparison.OrdinalIgnoreCase);
        if (declaredHtml || LooksLikeHtmlDocument(body))
        {
            logger.LogWarning(
                "The releaseNotes URL '{Url}' returned an HTML page, not notes; storing nothing.",
                url.ToCredentialSafeUrl());
            return (null, false);
        }

        return (body, false);
    }

    private async Task<(HttpResponseMessage? Response, bool IsRefused)> SendAsync(
        NuGetFeed feed,
        string url,
        CancellationToken ct,
        int? maxResponseBytes = null)
    {
        try
        {
            var response = await feed.SendAsync(url, ct, maxResponseBytes);
            if (response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError)
                ReadGaps.Report();
            return (response, false);
        }
        catch (ResponseTooLargeException ex)
        {
            logger.LogWarning(
                "Refusing the URL '{Url}' from the feed: it is at least {ObservedBytes} bytes, "
                + "over the {MaxBytes} byte limit.",
                url.ToCredentialSafeUrl(), ex.ObservedBytes, ex.MaxBytes);
            return (null, false);
        }
        catch (HttpRequestException ex) when (ex.IsPublicAddressRefusal())
        {
            logger.LogWarning(
                ex,
                "Refusing the URL '{Url}' from the feed: its host does not resolve to a public "
                + "address.",
                url.ToCredentialSafeUrl());
            return (null, true);
        }
    }
}
