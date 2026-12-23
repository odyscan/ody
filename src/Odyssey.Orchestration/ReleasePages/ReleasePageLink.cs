using System.Text.RegularExpressions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.ReleasePages;

/// <summary>Finds the web page a release leaves its notes to, such as TypeScript's "release announcement".</summary>
internal static partial class ReleasePageLink
{
    /// <summary>The most characters a release may say itself, links and spaces left out, to count as only a link.</summary>
    internal const int MaxOwnCharacters = 300;

    /// <summary>GitHub has readers of its own, and a registry's page repeats what the registry already said.</summary>
    private static readonly string[] HostsNotRead = ["github.com", "githubusercontent.com", "npmjs.com", "nuget.org"];

    /// <summary>
    /// The page <paramref name="body"/> points to for its notes, or null when it has notes of its own or names no such
    /// page. A link that says so itself comes before one whose line does.
    /// </summary>
    public static Uri? Of(string body)
    {
        var links = LinkRegex().Matches(body);
        if (links.Count == 0 || HasNotesOfItsOwn(LinkRegex().Replace(body, "")))
            return null;

        var pages = links
            .Select(link => (Link: link, Page: PageOf(link)))
            .Where(link => link.Page is not null)
            .ToList();
        return pages.Find(p => SaysNotes(p.Link.Groups["label"].Value) || NamesNotes(p.Page!)).Page
            ?? pages.Find(p => SaysNotes(LineOf(body, p.Link.Index))).Page;
    }

    /// <summary><paramref name="address"/> as a page that may be fetched, or null.</summary>
    public static Uri? Readable(string address) =>
        Uri.TryCreate(VersionEnrichment.Linkable(address), UriKind.Absolute, out var page) && IsReadable(page) ? page : null;

    /// <summary>Whether <paramref name="body"/> has a word besides its links and "see the release notes at".</summary>
    public static bool SaysMoreThanWhereToLook(string body) =>
        PointerWordRegex().Replace(LinkRegex().Replace(body, ""), "").Any(char.IsLetter);

    /// <summary>Whether the page may be fetched: over HTTPS on its usual port, and not from a host that is read another way.</summary>
    public static bool IsReadable(Uri page) =>
        page.Scheme == Uri.UriSchemeHttps
        && page.IsDefaultPort
        && !HostsNotRead.Any(host =>
            page.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
            || page.Host.EndsWith($".{host}", StringComparison.OrdinalIgnoreCase));

    /// <summary>More than a few words, or a list item that says something besides its link.</summary>
    private static bool HasNotesOfItsOwn(string textWithoutLinks) =>
        textWithoutLinks.Count(c => !char.IsWhiteSpace(c)) > MaxOwnCharacters || ListItemRegex().IsMatch(textWithoutLinks);

    private static Uri? PageOf(Match link)
    {
        var address = link.Groups["bare"].Success
            ? link.Value.TrimEnd('.', ',', ';', ':', '!', '?', '*', '_')
            : link.Groups["url"].Value;
        return Readable(address);
    }

    private static bool SaysNotes(string text) => NotesWordRegex().IsMatch(text);

    private static bool NamesNotes(Uri page) => AddressWordRegex().IsMatch(page.PathAndQuery + page.Fragment);

    private static string LineOf(string body, int index)
    {
        var start = body.LastIndexOf('\n', index) + 1;
        var end = body.IndexOf('\n', index);
        return body[start..(end < 0 ? body.Length : end)];
    }

    [GeneratedRegex(
        @"\[(?<label>[^\[\]\r\n]{1,200})\]\(\s*<?(?<url>https?://[^\s()<>]{1,2048})[^()\r\n]{0,200}\)"
        + @"|(?<bare>https?://[^\s()<>\[\]""'`|]{1,2048})",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(
        @"release[ -](?:notes|post|blog)|change-?log|announc|what'?s[ -]new|version[ -]history",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex NotesWordRegex();

    [GeneratedRegex(
        @"\b(?:a|all|and|are|at|available|be|can|changes?|change-?log|check|complete|details|find|for|found|full|here|in"
        + @"|information|is|list|more|notes|of|on|our|out|please|read|release|releases|see|the|this|to|version|view|visit"
        + @"|website|what'?s|new)\b",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex PointerWordRegex();

    [GeneratedRegex(
        "release|change-?log|announc|whats-?new|version-?history",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressWordRegex();

    /// <summary>A list item with words, except one that says there is nothing, such as "No specific changes for 5.9.2".</summary>
    [GeneratedRegex(
        @"^[ \t]*(?:[-*+]|\d+[.)])[ \t]+(?![*_]*no\s+(?:\w+\s+)?changes\b)[^\n]*\p{L}",
        RegexOptions.IgnoreCase | RegexOptions.Multiline,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex ListItemRegex();
}
