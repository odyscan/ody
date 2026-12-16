namespace Odyssey.Reporting.Digest;

/// <summary>How many versions have no notes for one reason.</summary>
public sealed record NotesGapCount(string Reason, int Versions);
