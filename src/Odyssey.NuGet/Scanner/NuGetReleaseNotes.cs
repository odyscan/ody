using Odyssey.Abstractions.Scanner;

namespace Odyssey.NuGet.Scanner;

/// <summary>
/// A version's release notes, and the URL they were fetched from, or empty when they were inline. <c>Kind</c> is higher
/// for notes found on a web page under this very version.
/// </summary>
internal sealed record NuGetReleaseNotes(
    string Text, string Url = "", EnrichmentKind Kind = EnrichmentKind.RegistryMetadata);
