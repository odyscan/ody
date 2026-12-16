namespace Odyssey.Reporting.Digest;

/// <summary>One change and the version that brought it.</summary>
public sealed record DigestEntry(string Version, string Text);
