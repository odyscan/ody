using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// Changelog text from an <see cref="IVersionEnricher"/>, as the source wrote it. <c>Kind</c> picks between several
/// texts for one version; the pipeline never reads <c>SourceType</c>. <c>Url</c> is dropped unless a report can show
/// it as a link.
/// </summary>
public sealed record VersionEnrichment(
    ScanSourceType SourceType,
    string Text,
    string Url = "",
    EnrichmentKind Kind = EnrichmentKind.Unspecified
)
{
    /// <summary>
    /// The URL of the full changelog entry; empty when none. A report shows it as a link, so anything but an
    /// absolute http(s) URL within <see cref="VersionBounds.MaxReleaseNotesUrlLength"/>, with no credentials and
    /// no whitespace, is dropped. A source URL can still carry <c>?token=</c>, which a report must not show.
    /// </summary>
    public string Url { get; init => field = Linkable(value); } = Linkable(Url);

    /// <summary>
    /// What <see cref="Text"/> is about. A scan may leave out notes about the whole repository when it has others about
    /// the package alone. It always keeps <see cref="NotesScope.Unspecified"/> ones.
    /// </summary>
    public NotesScope Scope { get; init; }

    /// <summary><paramref name="url"/> when a report can show it as a link, or empty.</summary>
    public static string Linkable(string? url) =>
        url is { Length: > 0 and <= VersionBounds.MaxReleaseNotesUrlLength }
        && !url.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
        && !url.CarriesPairCredential
        && Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.IsHttpOrHttps()
        && uri.UserInfo.Length == 0
            ? url
            : string.Empty;
}
