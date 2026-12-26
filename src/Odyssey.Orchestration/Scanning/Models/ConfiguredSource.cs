using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// An integration source as the store loaded it: the URL to poll or read, and its credential. An engine gets a
/// <see cref="SourceDescriptor"/> made from it instead. <c>PackageId</c> is kept apart from the URL, which for
/// NuGet is the V3 service index. A null <c>SourceId</c> has no health to track. <c>Ecosystem</c> is the key
/// detection resolves on, empty on an enrichment source, which is read for change text and never polled.
/// </summary>
public sealed record ConfiguredSource(
    ScanSourceType Type,
    string Url,
    string? PackageId = null,
    Guid? SourceId = null,
    string Ecosystem = ""
)
{
    /// <summary>
    /// The credential as the store loaded it, whole: a field carried apart is one a later step can drop,
    /// and a dropped username makes a Basic feed see <c>":token"</c>.
    /// </summary>
    public required AuthCredential Credential { get; init; }

    /// <summary>
    /// <see cref="Url"/> without any embedded credential, for logs, span tags and exceptions. Never build a
    /// request from it.
    /// </summary>
    internal string SafeUrl => Url.ToCredentialSafeUrl();

    /// <summary>
    /// What this source's detector scans from instead of the request's baseline; <see langword="null"/>
    /// shares the request's.
    /// </summary>
    internal SourceBaseline? Baseline { get; init; }

    /// <summary>What this source's detector remembered from its last committed scan.</summary>
    public string DetectorState { get; init; } = string.Empty;

    /// <summary>The oldest version this enrichment source applies to; <see langword="null"/> for every version.</summary>
    public string? FirstVersion { get; init; }

    /// <summary>
    /// The version from which another repository applies instead; <see langword="null"/> when this source still does.
    /// </summary>
    public string? EndVersion { get; init; }

    /// <summary>Whether this source is polled for versions, as opposed to read for change text.</summary>
    public bool IsRegistrySource => Ecosystem.Length > 0;

    /// <summary><paramref name="shared"/>, with this source's own baseline and detector state when it has them.</summary>
    internal ScanContext ScopeContext(ScanContext shared)
    {
        var scoped = Baseline is null ? shared : shared with { AfterVersion = Baseline.AfterVersion };
        return DetectorState.Length > 0 ? scoped with { DetectorState = DetectorState } : scoped;
    }

    /// <summary>
    /// Whether this source's notes cover <paramref name="version"/>. Versions older than <see cref="FirstVersion"/>,
    /// and those from <see cref="EndVersion"/> on, name another repository.
    /// </summary>
    internal bool AppliesTo(string version) => OutOfRange(version) is null;

    /// <summary>Why <paramref name="version"/> is not this source's to answer, or null when it is.</summary>
    internal EnrichmentEnding? OutOfRange(string version)
    {
        if (FirstVersion is not null && VersionNormalizer.IsNewerThan(FirstVersion, version))
            return EnrichmentEnding.BeforeFirstVersion;

        return EndVersion is null || VersionNormalizer.IsNewerThan(EndVersion, version) ? null : EnrichmentEnding.AfterLastVersion;
    }
}
