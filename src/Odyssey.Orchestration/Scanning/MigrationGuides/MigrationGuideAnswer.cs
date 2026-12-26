using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>
/// The guides found for an update, lowest major first. <paramref name="CouldNotLook"/> is true when the package's
/// repository gave no listing recent enough, as offline or when rate-limited, so a missing guide may still exist.
/// </summary>
public sealed record MigrationGuideAnswer(IReadOnlyList<MigrationGuide> Guides, bool CouldNotLook)
{
    public static readonly MigrationGuideAnswer None = new([], CouldNotLook: false);

    /// <summary>Whether a guide names a major the update crosses, or may do.</summary>
    public bool MayNameAMajor => CouldNotLook || Guides.Any(g => g.Major is not null);
}
