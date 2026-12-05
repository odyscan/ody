namespace Odyssey.NuGet.Scanner;

/// <summary>A version's release notes, and the URL they were fetched from, or empty when they were inline.</summary>
internal sealed record NuGetReleaseNotes(string Text, string Url = "");
