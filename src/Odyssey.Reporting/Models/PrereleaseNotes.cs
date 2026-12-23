namespace Odyssey.Reporting.Models;

/// <summary>The notes of one prerelease of a version, from each source, best first.</summary>
public sealed record PrereleaseNotes(string VersionString, IReadOnlyList<string> Notes);
