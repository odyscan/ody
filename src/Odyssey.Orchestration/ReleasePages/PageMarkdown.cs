using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Odyssey.Orchestration.ReleasePages;

/// <summary>Writes the main text of an HTML page as the Markdown that changelogs use.</summary>
internal sealed partial class PageMarkdown
{
    internal const string CodeFence = "```";

    /// <summary>Real pages nest far less; a hostile one would overflow the stack, which nothing can catch.</summary>
    private const int MaxDepth = 200;

    /// <summary>
    /// The most Markdown a page may become; Cypress's 2 MB changelog stays under 1.5 million. Each short relative link
    /// is written with the page's whole address, so a small page could otherwise fill the memory.
    /// </summary>
    internal const int MaxLength = 4 * 1024 * 1024;

    private static readonly HashSet<string> NotText = new(StringComparer.Ordinal)
    {
        "script", "style", "noscript", "template", "nav", "aside", "footer", "form", "button", "select", "textarea",
        "dialog", "iframe", "svg", "img", "picture", "video", "audio", "canvas", "object",
    };

    private static readonly HashSet<string> Inline = new(StringComparer.Ordinal)
    {
        "a", "abbr", "b", "bdi", "bdo", "big", "cite", "code", "data", "del", "dfn", "em", "font", "i", "ins", "kbd", "label",
        "mark", "nobr", "q", "s", "samp", "small", "span", "strike", "strong", "sub", "sup", "time", "tt", "u", "var", "wbr",
    };

    /// <summary>Titles of the boxes that documentation sites set beside the text. They head no section.</summary>
    private static readonly HashSet<string> CalloutTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "important", "note", "warning", "tip", "caution", "danger", "info",
    };

    /// <summary>The deepest heading, so a bold label subdivides whatever section it is in.</summary>
    private const int LabelLevel = 6;

    private readonly StringBuilder _text = new();
    private readonly Uri _url;

    /// <summary>Where the text ended when a list or table marker was last written.</summary>
    private int _markerEnd = -1;

    private PageMarkdown(Uri url) => _url = url;

    /// <summary>
    /// The text of <paramref name="root"/> without menus, forms, scripts and readers' comments, or empty when it is
    /// longer than <see cref="MaxLength"/>.
    /// </summary>
    public static string Of(IElement root, Uri url)
    {
        var markdown = new PageMarkdown(url);
        markdown.WriteChildren(root, depth: 0, listDepth: 0);
        return markdown.IsTooLong ? string.Empty : markdown._text.ToString().Trim();
    }

    /// <summary>
    /// Each line of <paramref name="markdown"/>, and whether a code block holds it. The fence that opens one counts as
    /// inside.
    /// </summary>
    internal static IEnumerable<(string Text, bool IsCode)> MarkCode(IEnumerable<string> markdown)
    {
        var insideCode = false;
        foreach (var line in markdown)
        {
            insideCode ^= line.StartsWith(CodeFence, StringComparison.Ordinal);
            yield return (line, insideCode);
        }
    }

    private bool IsTooLong => _text.Length > MaxLength;

    private static bool IsText(IElement element) =>
        !NotText.Contains(element.LocalName)
        && !CommentsRegex().IsMatch($"{element.Id} {element.ClassName}");

    private void WriteChildren(INode parent, int depth, int listDepth)
    {
        if (depth >= MaxDepth)
            return;

        foreach (var child in parent.ChildNodes)
        {
            if (IsTooLong)
                return;

            if (child is IText text)
                Append(OneLine(text.Data));
            else if (child is IElement element && IsText(element))
                WriteElement(element, depth + 1, listDepth);
        }
    }

    private void WriteElement(IElement element, int depth, int listDepth)
    {
        switch (UntrustedHtml.NameOf(element))
        {
            case ['h', >= '1' and <= '6' and var level]:
                WriteHeading(element, level - '0');
                break;
            case "summary" when element.QuerySelector("h1, h2, h3, h4, h5, h6") is null:
            case "p" when IsBoldLabel(element):
                WriteHeading(element, LabelLevel);
                break;
            case "pre":
                WriteCodeBlock(element);
                break;
            case "ul" or "ol":
                WriteList(element, depth, listDepth);
                break;
            case "tr":
                WriteRow(element, depth, listDepth);
                break;
            case "article":
                break;
            case "br":
                StartLine();
                break;
            case "a" when element.Children.All(child => Inline.Contains(UntrustedHtml.NameOf(child)) || !IsText(child)):
                Append(LinkOf(element));
                break;
            case "code":
                Append(Wrapped(element, element.TextContent.Contains('`', StringComparison.Ordinal) ? "``" : "`"));
                break;
            case "strong" or "b":
                Append(Wrapped(element, "**"));
                break;
            case var name when Inline.Contains(name):
                WriteChildren(element, depth, listDepth);
                break;
            default:
                StartBlock(listDepth);
                WriteChildren(element, depth, listDepth);
                StartBlock(listDepth);
                break;
        }
    }

    private void WriteHeading(IElement heading, int level)
    {
        var words = new StringBuilder();
        AddWords(heading, words, depth: 0);
        var text = OneLine(words.ToString()).Trim();
        if (text.Length == 0 || CalloutTitles.Contains(text))
            return;

        StartBlock(listDepth: 0);
        _text.Append('#', level).Append(' ').Append(text);
        StartBlock(listDepth: 0);
    }

    /// <summary>The heading's words, without its icons and the mark that links to it.</summary>
    private static void AddWords(INode parent, StringBuilder words, int depth)
    {
        if (depth >= MaxDepth)
            return;

        foreach (var child in parent.ChildNodes)
        {
            if (child is IText text)
                words.Append(text.Data);
            else if (child is IElement { LocalName: "br" })
                words.Append(' ');
            else if (child is IElement element && IsText(element) && !IsHeadingAnchor(element))
                AddWords(element, words, depth + 1);
        }
    }

    private static bool IsHeadingAnchor(IElement element) =>
        UntrustedHtml.NameOf(element) == "a" && OneLine(element.TextContent).Trim() is "" or "#" or "¶" or "§";

    /// <summary>A paragraph that is only a bold label, such as Cypress's <c>Features:</c>: a heading in all but name.</summary>
    private static bool IsBoldLabel(IElement paragraph) =>
        paragraph.Children is [var label]
        && UntrustedHtml.NameOf(label) is "strong" or "b"
        && label.TextContent.Trim() is { Length: < 80 } text
        && text.EndsWith(':')
        && paragraph.TextContent.Trim() == text;

    private void WriteCodeBlock(IElement code)
    {
        StartBlock(listDepth: 0);
        _text.Append(CodeFence).Append('\n')
            .Append(code.TextContent.ReplaceLineEndings("\n").Trim('\n').Replace(CodeFence, "'''", StringComparison.Ordinal))
            .Append('\n').Append(CodeFence);
        StartBlock(listDepth: 0);
    }

    private void WriteList(IElement list, int depth, int listDepth)
    {
        StartBlock(listDepth);
        var number = 1;
        foreach (var item in list.Children.Where(IsText))
        {
            if (IsTooLong)
                return;

            StartLine();
            _text.Append(' ', listDepth * 2).Append(list.LocalName == "ol" ? $"{number++}. " : "- ");
            _markerEnd = _text.Length;
            WriteChildren(item, depth, listDepth + 1);
        }

        StartBlock(listDepth);
    }

    private void WriteRow(IElement row, int depth, int listDepth)
    {
        StartLine();
        _text.Append("| ");
        _markerEnd = _text.Length;
        foreach (var cell in row.Children)
        {
            if (IsTooLong)
                return;

            WriteChildren(cell, depth, listDepth + 1);
            Append(" | ");
            _markerEnd = _text.Length;
        }
    }

    private string LinkOf(IElement link)
    {
        var label = OneLine(link.TextContent).Trim();
        return label.Length > 0
            && label.AsSpan().IndexOfAny('[', ']') < 0
            && Uri.TryCreate(_url, link.GetAttribute("href"), out var target)
            && (target.Scheme == Uri.UriSchemeHttps || target.Scheme == Uri.UriSchemeHttp)
                ? $"[{label}]({target.AbsoluteUri})"
                : label;
    }

    private static string Wrapped(IElement element, string mark)
    {
        var text = OneLine(element.TextContent).Trim();
        return text.Length > 0 ? $"{mark}{text}{mark}" : string.Empty;
    }

    private static string OneLine(string text) => SpaceRegex().Replace(text, " ");

    /// <summary>Adds inline text, without a space that would open a line or follow another one.</summary>
    private void Append(string text) =>
        _text.Append(_text.Length == 0 || _text[^1] is '\n' or ' ' ? text.TrimStart(' ') : text);

    private void StartLine()
    {
        TrimSpaces();
        if (_text.Length > 0 && _text[^1] != '\n')
            _text.Append('\n');
    }

    /// <summary>
    /// Starts a paragraph: after a blank line, or on the next line inside a list. Text that opens a list item stays
    /// beside its marker.
    /// </summary>
    private void StartBlock(int listDepth)
    {
        if (listDepth > 0 && _text.Length == _markerEnd)
            return;

        StartLine();
        if (listDepth == 0 && _text.Length > 1 && _text[^2] != '\n')
            _text.Append('\n');
    }

    private void TrimSpaces()
    {
        while (_text.Length > 0 && _text[^1] == ' ')
            _text.Length--;
    }

    /// <summary>Any run of white space, and the invisible characters that sites put in headings.</summary>
    [GeneratedRegex(@"[\s​-‍﻿]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SpaceRegex();

    /// <summary>An id or a class that marks the readers' comments.</summary>
    [GeneratedRegex(
        @"(?<![\w-])(?:comments?|comments?-(?:list|section|area|thread|wrapper)|disqus_thread|respond)(?![\w-])",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex CommentsRegex();
}
