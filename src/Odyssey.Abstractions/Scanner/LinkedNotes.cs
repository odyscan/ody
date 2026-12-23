namespace Odyssey.Abstractions.Scanner;

/// <summary>A version's notes from a web page, as Markdown, and the page's URL without credentials.</summary>
public sealed record LinkedNotes(string Text, string Url);
