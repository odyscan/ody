using System.Text;

namespace Odyssey.Reporting.Formatting;

/// <summary>
/// Markdown escaping for values a change report does not control: package names, changelog text, advisory
/// fields and manifest paths. Any of them can carry Markdown or HTML, and people and coding agents trust what
/// a report says. Escaping per character keeps the raw file readable; <see cref="MarkdownCodeExtensions"/>
/// makes a whole value inert at once, in a code span or a fence.
/// </summary>
public static class MarkdownEscapeExtensions
{
    private const string InlineSpecials = "\\`[]<&*_~|";

    private const string LeadingBlockMarkers = "#>-+=~";

    private const int MaxIndentBeforeCodeBlock = 3;

    private const int EscapeHeadroom = 8;

    extension(string value)
    {
        /// <summary>
        /// Renders the value as literal text inside a Markdown line. Line breaks, control characters and bidi
        /// overrides become a space, inline markup is backslash-escaped, a leading block marker can't forge a
        /// heading, quote or list item, and a URL can't become a link. Plain identifiers come back unchanged:
        /// <c>@angular/core</c>, <c>1.2.3-rc.1</c> and <c>Directory.Packages.props</c>.
        /// </summary>
        public string EscapeMarkdownInline()
        {
            ArgumentNullException.ThrowIfNull(value);

            var builder = new StringBuilder(value.Length + EscapeHeadroom);
            foreach (var character in CollapseToOneLine(value))
            {
                if (InlineSpecials.Contains(character))
                {
                    builder.Append('\\');
                }

                builder.Append(character);
            }

            return NeutraliseAutolinks(EscapeLeadingBlockMarker(builder.ToString()));
        }
    }

    internal static string CollapseToOneLine(string value)
    {
        var first = 0;
        while (first < value.Length && !IsCollapsed(value[first]))
        {
            first++;
        }

        if (first == value.Length)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        builder.Append(value, 0, first);
        var previousWasCollapsed = false;
        foreach (var character in value.AsSpan(first))
        {
            var collapsed = IsCollapsed(character);
            if (!collapsed)
            {
                builder.Append(character);
            }
            else if (!previousWasCollapsed)
            {
                builder.Append(' ');
            }

            previousWasCollapsed = collapsed;
        }

        return builder.ToString();
    }

    /// <summary>
    /// A line break would let the value start its own line, where block markup works again. A bidi
    /// control would let it reorder what a reader sees.
    /// </summary>
    private static bool IsCollapsed(char character) =>
        char.IsControl(character)
        || character is LineSeparator or ParagraphSeparator
        || IsBidiControl(character);

    private const char LineSeparator = (char)0x2028;
    private const char ParagraphSeparator = (char)0x2029;

    /// <summary>
    /// Bidi marks, embeddings, overrides and isolates. Zero-width joiners and the soft hyphen stay: emoji
    /// and non-Latin scripts need them, and they can't reorder text.
    /// </summary>
    /// <remarks>Written as code points so this source doesn't reorder itself.</remarks>
    internal static bool IsBidiControl(char character) =>
        character is (char)0x061C or (char)0x200E or (char)0x200F
            or (>= (char)0x202A and <= (char)0x202E)
            or (>= (char)0x2066 and <= (char)0x2069);

    private static string EscapeLeadingBlockMarker(string inlineEscaped)
    {
        var start = 0;
        while (start < inlineEscaped.Length && inlineEscaped[start] == ' ')
        {
            start++;
        }

        var allSpaces = start == inlineEscaped.Length;
        if (allSpaces || start > MaxIndentBeforeCodeBlock)
        {
            return inlineEscaped;
        }

        if (LeadingBlockMarkers.Contains(inlineEscaped[start]))
        {
            return inlineEscaped.Insert(start, "\\");
        }

        var delimiter = OrderedListDelimiterAt(inlineEscaped, start);
        return delimiter < 0 ? inlineEscaped : inlineEscaped.Insert(delimiter, "\\");
    }

    /// <summary>
    /// The index of the "." or ")" when an ordered list marker starts at <paramref name="start"/>, or -1.
    /// The marker must be followed by a space or the end, which keeps <c>1.2.3-rc.1</c> intact.
    /// </summary>
    private static int OrderedListDelimiterAt(string value, int start)
    {
        var afterDigits = start;
        while (afterDigits < value.Length && char.IsAsciiDigit(value[afterDigits]))
        {
            afterDigits++;
        }

        if (afterDigits == start || afterDigits >= value.Length || value[afterDigits] is not ('.' or ')'))
        {
            return -1;
        }

        var afterDelimiter = afterDigits + 1;
        return afterDelimiter == value.Length || value[afterDelimiter] == ' ' ? afterDigits : -1;
    }

    /// <summary>
    /// Breaks the triggers that make a renderer turn a bare URL into a link. GFM and markdown-it link a
    /// plain <c>https://…</c>, <c>www.…</c> or e-mail address on their own. A backslash before the
    /// character that completes the trigger stops that and renders the same.
    /// </summary>
    private static string NeutraliseAutolinks(string inlineEscaped)
    {
        var first = -1;
        for (var index = 0; index < inlineEscaped.Length; index++)
        {
            if (RequiresAutolinkEscape(inlineEscaped, index))
            {
                first = index;
                break;
            }
        }

        if (first < 0)
        {
            return inlineEscaped;
        }

        var builder = new StringBuilder(inlineEscaped.Length + EscapeHeadroom);
        builder.Append(inlineEscaped, 0, first);
        for (var index = first; index < inlineEscaped.Length; index++)
        {
            if (RequiresAutolinkEscape(inlineEscaped, index))
            {
                builder.Append('\\');
            }

            builder.Append(inlineEscaped[index]);
        }

        return builder.ToString();
    }

    private static bool RequiresAutolinkEscape(string value, int index) => value[index] switch
    {
        '/' => index > 0
            && value[index - 1] == ':'
            && index + 1 < value.Length
            && value[index + 1] == '/',

        '.' => index >= 3 && IsWww(value, index - 3),

        '@' => index > 0 && char.IsAsciiLetterOrDigit(value[index - 1]),

        _ => false,
    };

    private static bool IsWww(string value, int start) =>
        char.ToLowerInvariant(value[start]) == 'w'
        && char.ToLowerInvariant(value[start + 1]) == 'w'
        && char.ToLowerInvariant(value[start + 2]) == 'w';
}
