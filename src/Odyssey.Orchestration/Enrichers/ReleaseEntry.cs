using System.Text.RegularExpressions;

namespace Odyssey.Orchestration.Enrichers;

/// <summary>
/// One package's part of a release that covers several: the text under a heading or list item that is only a package
/// name and version, such as <c>* S3 (4.1.100.2)</c> or <c>* NuGet: [OpenTelemetry.Api v1.22.0](...)</c>. It holds
/// line numbers, not the text: entries can nest, so copies could outgrow the release.
/// </summary>
internal sealed partial record ReleaseEntry(string Name, string Version, Range Lines)
{
    /// <summary>The most entries read from one release. The biggest recent AWS SDK for .NET release has 52.</summary>
    internal const int MaxEntries = 1000;

    /// <summary>How much of a line is read. A release is untrusted, and one line of it may be very long.</summary>
    private const int MaxTitleChars = 500;

    private const int TabWidth = 4;

    /// <summary>A heading indented more than this is code.</summary>
    private const int MaxHeadingIndent = 3;

    /// <summary>The entries of <paramref name="body"/> that have text. A bare list of what was released has none.</summary>
    public static IEnumerable<ReleaseEntry> In(string body) => Read(LinesOf(body)).Take(MaxEntries);

    /// <summary>
    /// The text of <paramref name="entries"/> in <paramref name="body"/>, the release they were read from, in its order.
    /// Several keep the heading each is under, since it may be what says that the changes are breaking.
    /// </summary>
    public static string TextOf(IReadOnlyList<ReleaseEntry> entries, string body)
    {
        var lines = LinesOf(body);
        var separate = WithoutNested(entries);
        return separate is [var only]
            ? TextOf(lines[only.Lines])
            : string.Join("\n\n", separate.Select(entry => $"{HeadingOver(lines, entry)}\n{TextOf(lines[entry.Lines])}".Trim()));
    }

    private static List<ReleaseEntry> WithoutNested(IReadOnlyList<ReleaseEntry> entries)
    {
        var separate = new List<ReleaseEntry>();
        foreach (var entry in entries)
        {
            if (separate is not [.., var last] || entry.Lines.Start.Value >= last.Lines.End.Value)
                separate.Add(entry);
        }

        return separate;
    }

    /// <summary>The nearest heading above the entry that holds it and is no entry's title, or empty.</summary>
    private static string HeadingOver(string[] lines, ReleaseEntry entry)
    {
        var title = entry.Lines.Start.Value - 1;
        var level = HeadingLevel(lines[title]) is > 0 and var own ? own : int.MaxValue;
        return Array.FindLast(lines[..title], line =>
            HeadingLevel(line) is > 0 and var above && above < level
            && line.Length <= MaxTitleChars && !TitleRegex().IsMatch(line))?.Trim() ?? string.Empty;
    }

    private static string[] LinesOf(string body) =>
        Array.ConvertAll(body.ReplaceLineEndings("\n").Split('\n'), WithSpacesForTabs);

    /// <summary>A tab in the indent reaches the next multiple of four columns, as in Markdown.</summary>
    private static string WithSpacesForTabs(string line)
    {
        var indent = line.AsSpan(0, IndentOf(line));
        if (!indent.Contains('\t'))
            return line;

        var columns = 0;
        foreach (var c in indent)
        {
            columns += c == '\t' ? TabWidth - (columns % TabWidth) : 1;
        }

        return new string(' ', columns) + line[indent.Length..];
    }

    private static IEnumerable<ReleaseEntry> Read(string[] lines)
    {
        MarkdownFence? openBlock = null;
        for (var i = 0; i < lines.Length; i++)
        {
            openBlock = MarkdownFence.After(openBlock, lines[i]);
            if (openBlock is not null || lines[i].Length > MaxTitleChars || TitleRegex().Match(lines[i]) is not { Success: true } title)
                continue;

            var text = (i + 1)..EndOf(lines, i, title);
            if (!Array.TrueForAll(lines[text], string.IsNullOrWhiteSpace))
                yield return new ReleaseEntry(title.Groups["name"].Value, title.Groups["version"].Value, text);
        }
    }

    /// <summary>
    /// The line after the entry: the next heading as high as its own, or, for a list item, the next line indented no
    /// deeper than it.
    /// </summary>
    private static int EndOf(string[] lines, int start, Match title)
    {
        var level = HeadingLevel(lines[start]);
        var indent = title.Groups["indent"].Length;
        MarkdownFence? openBlock = null;
        for (var i = start + 1; i < lines.Length; i++)
        {
            var isCode = openBlock is not null;
            openBlock = MarkdownFence.After(openBlock, lines[i]);
            if (isCode || string.IsNullOrWhiteSpace(lines[i]))
                continue;

            if (level > 0 ? HeadingLevel(lines[i]) is > 0 and var next && next <= level : IndentOf(lines[i]) <= indent)
                return i;
        }

        return lines.Length;
    }

    /// <summary>The lines without the indent they share, so a list under an item reads as a list of its own.</summary>
    private static string TextOf(string[] lines)
    {
        var shared = lines.Where(line => !string.IsNullOrWhiteSpace(line)).Select(IndentOf).DefaultIfEmpty().Min();
        return string.Join('\n', lines.Select(line => line.Length > shared ? line[shared..] : string.Empty)).Trim();
    }

    private static int IndentOf(string line) => line.Length - line.AsSpan().TrimStart().Length;

    private static int HeadingLevel(string line)
    {
        var indent = IndentOf(line);
        var text = line.AsSpan(indent);
        var level = text.Length - text.TrimStart('#').Length;
        return indent <= MaxHeadingIndent && level is > 0 and <= 6 && level < text.Length && char.IsWhiteSpace(text[level]) ? level : 0;
    }

    [GeneratedRegex(
        @"^(?<indent> {0,3})(?:#{1,6}|[*+-])[ \t]+(?:NuGet:[ \t]*)?\[?[`*]*(?<name>@?\w[\w./-]*)(?:@|[ \t]+|[ \t]*\()v?"
        + @"(?<version>\d+(?:\.\d+)+(?:[-+][0-9A-Za-z.-]+)?)[`*]*\)?[`*]*(?:\]\([^()\s]*\))?:?\s*$",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex TitleRegex();
}
