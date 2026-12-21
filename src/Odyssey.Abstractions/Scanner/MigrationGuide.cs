namespace Odyssey.Abstractions.Scanner;

/// <summary>A maintainers' guide to moving to <paramref name="Major"/>; null when the guide names no major.</summary>
public sealed record MigrationGuide(int? Major, string Url);
