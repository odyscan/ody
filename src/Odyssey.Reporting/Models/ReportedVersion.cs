namespace Odyssey.Reporting.Models;

/// <summary>
/// One version a report covers, as the report lists it. <paramref name="ReleasedAt"/> and
/// <paramref name="NotesUrl"/> are null when unknown.
/// </summary>
public sealed record ReportedVersion(string Version, DateTime? ReleasedAt, string? NotesUrl);
