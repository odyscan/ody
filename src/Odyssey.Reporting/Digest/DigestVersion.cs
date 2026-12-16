namespace Odyssey.Reporting.Digest;

/// <summary>One version a digest reads, with its notes best first and why it has none.</summary>
public sealed record DigestVersion(string Version, IReadOnlyList<string> Notes, string NoNotesReason);
