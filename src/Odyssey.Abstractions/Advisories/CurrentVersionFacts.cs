using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// What one scan knows about one current version, for
/// <see cref="FreezeSuppressionPolicy.GradeCurrentVersion"/>. The bools are named, because positional
/// bools compile in any order.
/// </summary>
public sealed record CurrentVersionFacts
{
    /// <summary>The frozen state across the integration's occurrences.</summary>
    public required FrozenState FrozenState { get; init; }

    public required bool HasAdvisory { get; init; }

    /// <summary>
    /// Whether the advisory lookup could not run. Never inferred from an empty list. Ignored when
    /// <see cref="HasAdvisory"/> is set, since a found advisory proves the lookup ran.
    /// </summary>
    public required bool AdvisoryUnavailable { get; init; }

    /// <summary>
    /// The <see cref="RegistryStanding"/> this scan concluded, or null when it concluded nothing, such as
    /// for a private feed or a failed source.
    /// </summary>
    public RegistryStanding? ConcludedStanding { get; init; }

    /// <summary>The standing the open current-version report for this version already states, or null.</summary>
    public RegistryStanding? StatedStanding { get; init; }

    /// <summary>
    /// Whether the open current-version report already states an advisory. Read only when
    /// <see cref="AdvisoryUnavailable"/> is set: a lookup that did not run is no sign it was withdrawn.
    /// </summary>
    public bool HasStatedAdvisory { get; init; }

    /// <summary>
    /// Whether an update report from this run already accounts for this version's advisory check, so the
    /// summary does not count it twice.
    /// </summary>
    public bool AdvisoryAlreadyAccounted { get; init; }

    /// <summary>
    /// Whether that update report carried every advisory the open current-version report states. With its
    /// lookup unavailable it carries only what its predecessor stated, so a missed advisory stays here.
    /// </summary>
    public bool UpdateCarriedStatedAdvisories { get; init; }

    /// <summary>
    /// Whether the provider announced a shutdown date (an RFC 8594 <c>Sunset</c> header) on this version.
    /// </summary>
    public bool HasSunset { get; init; }

    /// <summary>
    /// The registry's deprecation note on the version, from <c>IVersionMetadataComparer.DeprecationNote</c>,
    /// or empty.
    /// </summary>
    public string Deprecation { get; init; } = string.Empty;
}
