using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// What one source scans from when it does not share the integration's baseline: the version its detector
/// compares against in place of <see cref="ScanRequest.AfterVersion"/>.
/// </summary>
/// <param name="Version">The version to scan after, or <see cref="string.Empty"/> for none.</param>
public sealed record SourceBaseline(string Version)
{
    /// <summary><see cref="Version"/> as a detector's <see cref="ScanContext.AfterVersion"/>: <c>null</c> for none.</summary>
    internal string? AfterVersion => Version.Length > 0 ? Version : null;
}
