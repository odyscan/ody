using System.Diagnostics.Metrics;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;

namespace Odyssey.Abstractions.Telemetry;

/// <summary>
/// The Abstractions project's <see cref="Meter"/>, for instruments that Open CLI code records, so the CLI and
/// the platform report them alike. An instrument only platform code records lives on its project's meter.
/// </summary>
public static class OdysseyMetrics
{
    internal const string MeterName = "Odyssey.Abstractions";

    public static readonly Meter Meter = new(MeterName);

    public static readonly UpDownCounter<int> ActiveScans =
        Meter.CreateUpDownCounter<int>(
            "odyssey.scans.active",
            description: "Currently running scan operations");

    /// <summary>
    /// Tag <c>result</c> = <c>success</c> | <c>failure</c> | <c>conflict</c> (lost a write race with another
    /// scan of the same entry; no source is at fault).
    /// </summary>
    public static readonly Counter<long> CompletedScans =
        Meter.CreateCounter<long>(
            "odyssey.scans.completed",
            description: "Scans completed");

    public static readonly Counter<long> ReportsGenerated =
        Meter.CreateCounter<long>(
            "odyssey.reports.generated",
            description: "Change reports created");

    public static readonly Histogram<double> ScanDuration =
        Meter.CreateHistogram<double>(
            "odyssey.scan.duration",
            unit: "ms",
            description: "Scan duration in milliseconds");

    /// <summary>Tag <c>ecosystem</c>.</summary>
    public static readonly Counter<long> DependenciesDiscovered =
        Meter.CreateCounter<long>(
            "odyssey.dependencies.discovered",
            description: "Packages processed during dependency discovery");

    /// <summary>
    /// Tag <c>result</c> = <c>changed</c> | <c>unchanged</c> | <c>dropped</c>. Every value is recorded,
    /// since <c>changed</c> = 0 alone looks like restating never ran. <c>dropped</c> is a candidate never
    /// compared, such as one whose bag would not parse.
    /// </summary>
    public static readonly Counter<long> VersionsRestated =
        Meter.CreateCounter<long>(
            "odyssey.versions.restated",
            description: "Versions a scan restated, or found nothing to restate about");

    /// <summary>Tag <c>result</c> = <c>recovered</c> | <c>upgraded</c> | <c>missed</c>.</summary>
    public static readonly Counter<long> VersionNotesRetried =
        Meter.CreateCounter<long>(
            "odyssey.versions.notes_retried",
            description: "Stored versions with empty or weak notes a scan enriched again");

    /// <summary>
    /// Scans that could not compare held versions with the registry, so none could be called removed. Tag
    /// <c>ecosystem</c>. A counter shows an integration that skips every scan while reporting success.
    /// </summary>
    public static readonly Counter<long> StandingDiffsSkipped =
        Meter.CreateCounter<long>(
            "odyssey.versions.standing.skipped",
            description: "Scans that could not conclude whether a held version is still offered");

    /// <summary>Tag <c>ecosystem</c>.</summary>
    public static readonly Counter<long> EnrichmentSourcesDiscovered =
        Meter.CreateCounter<long>(
            "odyssey.enrichment_sources.discovered",
            description: "Enrichment sources auto-discovered from package or spec metadata");

    /// <summary>
    /// Versions dropped only because no parser read them while the floor parses. Junk and a real release
    /// under an unknown scheme, such as <c>1.2.0</c> to <c>2024-Q1-beta</c>, look alike, and this is the
    /// only signal.
    /// </summary>
    internal static readonly Counter<long> VersionsRejectedAsUnparseable =
        Meter.CreateCounter<long>(
            "odyssey.scan.versions_rejected_unparseable",
            description: "Detected versions held below the floor by comparison tier alone");

    /// <summary>
    /// Redirects handled by <see cref="CredentialRedirectHandler"/>. Tag <c>outcome</c> = <c>scrubbed</c>
    /// (credential headers dropped on a cross-origin hop) | <c>limit_reached</c> | <c>unfollowed_method</c>.
    /// </summary>
    public static readonly Counter<long> CredentialRedirects =
        Meter.CreateCounter<long>(
            "odyssey.credential_redirects",
            description: "Credentialed redirect hops handled by the cross-origin scrubber, by outcome");

    /// <summary>
    /// Credentials withheld by <see cref="AuthCredentialScopeExtensions"/>. Tag <c>outcome</c> =
    /// <c>off_origin</c> | <c>no_origin</c> | <c>invalid_target</c> | <c>cleartext</c>.
    /// </summary>
    public static readonly Counter<long> CredentialAttachDenials =
        Meter.CreateCounter<long>(
            "odyssey.credential_attach_denials",
            description: "Credentials withheld at attach time by the origin gate, by reason");

    /// <summary>
    /// Credentials <see cref="CredentialTrustPolicy"/> refused to build. Tag <c>outcome</c> =
    /// <c>untrusted_host</c> | <c>insecure_scheme</c> | <c>unsupported_scheme</c>. Kept apart from
    /// <see cref="CredentialAttachDenials"/>, so a hostile config does not blur with a redirecting feed.
    /// </summary>
    internal static readonly Counter<long> CredentialResolveDenials =
        Meter.CreateCounter<long>(
            "odyssey.credential_resolve_denials",
            description: "Credentials withheld at resolve time by the host trust gate, by reason");

    /// <summary>
    /// Identifiers refused as URL path segments. No ecosystem allows <c>.</c> or <c>..</c>, so any count
    /// means a manifest carried a crafted value.
    /// </summary>
    internal static readonly Counter<long> UnsafeIdentifierRejections =
        Meter.CreateCounter<long>(
            "odyssey.unsafe_identifier_rejections",
            description: "Identifiers refused as URL path segments because they are relative segments");

    /// <summary>
    /// Responses <see cref="BoundedResponseHandler"/> refused. Tag <c>outcome</c> = <c>declared</c> (the
    /// <c>Content-Length</c> was over the cap) | <c>read</c> (the body ran past it, as a lying host's does).
    /// Callers often swallow the refusal, so this counter is the signal.
    /// </summary>
    internal static readonly Counter<long> ResponseSizeRefusals =
        Meter.CreateCounter<long>(
            "odyssey.response_size_refusals",
            description: "Responses refused for being over their byte limit, by outcome");

    /// <summary>
    /// Tag <c>outcome</c> = <c>anonymous</c> | <c>authenticated</c>. A rate-limited version is stored with
    /// empty notes and the scan still succeeds, so this is the only sign. The anonymous share shows whether
    /// a token reaches GitHub.
    /// </summary>
    public static readonly Counter<long> GitHubEnrichmentRateLimits =
        Meter.CreateCounter<long>(
            "odyssey.enrichment.github.rate_limits",
            description: "GitHub enrichment requests refused by a rate limit");

    /// <summary>
    /// Untrusted documents a limit refused before parsing, so a repository whose manifests were all dropped does not
    /// look empty. Tag <c>document</c> = <c>manifest</c> | <c>spec</c>; <c>reason</c> = <c>too_large</c> |
    /// <c>too_deep</c> | <c>too_many_nodes</c> | <c>unsupported_key</c> | <c>reparse_point</c> for a manifest,
    /// <c>unbounded_shape</c> for a spec; <c>outcome</c> splits <c>too_large</c> into <c>declared</c> and <c>read</c>.
    /// </summary>
    public static readonly Counter<long> DocumentRefusals =
        Meter.CreateCounter<long>(
            "odyssey.document_refusals",
            description: "Untrusted documents refused by a shape or size bound, by kind and reason");

    /// <summary>
    /// Advisory values clamped, not refused, by <see cref="Advisories.AdvisoryBounds"/>. Tag <c>field</c> = <c>id</c> |
    /// <c>severity</c> | <c>summary</c> | <c>fixed_version</c> | <c>advisory_count</c> | <c>cvss_score</c>;
    /// <c>outcome</c> = <c>truncated</c> | <c>cleared</c> | <c>not_checked</c>; <c>source</c> = <c>osv</c> |
    /// <c>nuget_feed</c> | <c>persisted</c> (a stored value older than the limit, which should fall to zero).
    /// </summary>
    public static readonly Counter<long> AdvisoryBoundsApplied =
        Meter.CreateCounter<long>(
            "odyssey.advisory.bounds_applied",
            description: "Advisory values clamped at acquisition by a size bound, by field, outcome and source");

    /// <summary>
    /// Records one clamp on <see cref="AdvisoryBoundsApplied"/>, so every caller spells the tags the same way.
    /// </summary>
    public static void RecordAdvisoryBound(string field, string outcome, string source) =>
        AdvisoryBoundsApplied.Add(
            1,
            new KeyValuePair<string, object?>("field", field),
            new KeyValuePair<string, object?>("outcome", outcome),
            new KeyValuePair<string, object?>("source", source));
}
