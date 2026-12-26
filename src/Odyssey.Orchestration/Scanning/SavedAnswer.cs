using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>What the sources answered about one version.</summary>
/// <param name="Version">The version asked about.</param>
/// <param name="Listing">A hash of what the registry said about the version then: its date and metadata.</param>
/// <param name="Notes">Its notes; empty when no source had any.</param>
/// <param name="NoNotesReason">Why it has no notes, per source; empty when it has some.</param>
public sealed record SavedAnswer(string Version, string Listing, IReadOnlyList<VersionEnrichment> Notes, string NoNotesReason)
{
    /// <summary>The page the version's notes could not be read from; empty when none.</summary>
    public string UnreadNotesPage { get; init; } = string.Empty;
}
