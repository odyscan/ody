using System.Net;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;

namespace Odyssey.NuGet.Scanner;

/// <summary>Reads the <c>commit</c> of the <c>repository</c> element in a version's nuspec; no other NuGet document has it.</summary>
internal sealed class NuGetCommitReader(
    IHttpClientFactory httpClientFactory,
    NuGetServiceIndex serviceIndex,
    ILogger<NuGetCommitReader> logger) : IPublishedCommitReader
{
    /// <summary>The cap on a nuspec, which is a few kilobytes.</summary>
    internal const int MaxNuspecBytes = 1024 * 1024;

    private static readonly XmlReaderSettings Untrusted = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    /// <inheritdoc/>
    public async Task<string?> ReadCommitAsync(
        SourceDescriptor registrySource, string version, CancellationToken cancellationToken)
    {
        if (registrySource.PackageId is not { } package
            || !package.TryToRegistrationPathSegment(out var id)
            || !version.ToLowerInvariant().TryToUrlPathSegment(out var versionSegment)
            || await serviceIndex.FindPackageBaseAddressAsync(registrySource.Url, registrySource.Credential, cancellationToken) is not { } packages)
        {
            return null;
        }

        var feed = new NuGetFeed(httpClientFactory, registrySource.Url, registrySource.Credential, logger);
        using var response = await feed.SendAsync(
            $"{packages.TrimEnd('/')}/{id}/{versionSegment}/{id}.nuspec", cancellationToken, MaxNuspecBytes);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = XmlReader.Create(body, Untrusted);
        return XDocument.Load(reader)
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "repository")
            ?.Attribute("commit")
            ?.Value;
    }
}
