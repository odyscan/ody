using System.Text;

namespace Odyssey.Reporting.Formatting;

/// <summary>
/// Code spans and fences for values a change report does not control. Markdown and HTML are inert inside
/// both, so the value needs no escaping per character.
/// </summary>
public static class MarkdownCodeExtensions
{
    private const int MinimumFenceLength = 3;

    private const string FenceInfoString = "text";

    extension(string value)
    {
        /// <summary>
        /// Wraps the value in a code span one backtick longer than the longest run inside, so nothing in it
        /// can close the span. Line breaks, control characters and bidi controls become a space; the rest
        /// stays as typed. Use it for a value a reader copies, such as a URL: a renderer never shows it as a
        /// link. Not for a table cell: a <c>|</c> in the value still ends the cell.
        /// </summary>
        public string ToMarkdownCodeSpan()
        {
            ArgumentNullException.ThrowIfNull(value);

            var payload = MarkdownEscapeExtensions.CollapseToOneLine(value);
            var delimiter = new string('`', LongestBacktickRun(payload) + 1);

            var padding = payload.StartsWith('`') || payload.EndsWith('`') ? " " : string.Empty;

            return string.Concat(delimiter, padding, payload, padding, delimiter);
        }

        /// <summary>
        /// Wraps the value in a code fence one backtick longer than the longest run inside, so no line can
        /// close it. Use it to show third-party release notes without their Markdown or HTML taking effect.
        /// Control characters are removed too: <c>ody report show</c> writes the body straight to a
        /// terminal, and a fence doesn't stop a terminal from acting on an ANSI escape sequence.
        /// </summary>
        public string ToFencedMarkdownBlock()
        {
            ArgumentNullException.ThrowIfNull(value);

            var payload = StripControlSequences(value);
            var fence = new string('`', Math.Max(MinimumFenceLength, LongestBacktickRun(payload) + 1));

            return string.Concat(
                fence, FenceInfoString, Environment.NewLine,
                payload, Environment.NewLine,
                fence);
        }
    }

    /// <summary>
    /// Drops the characters a terminal acts on instead of printing: C0 and C1 controls (where ESC and
    /// the 8-bit CSI live) and bidi controls. Tabs and line breaks stay, but not a lone carriage return, which
    /// lets text overwrite the start of its line. Without its introducer, an escape sequence is inert text.
    /// </summary>
    private static string StripControlSequences(string payload)
    {
        var first = -1;
        for (var index = 0; index < payload.Length; index++)
        {
            if (IsStrippedFromFence(payload, index))
            {
                first = index;
                break;
            }
        }

        if (first < 0)
        {
            return payload;
        }

        var builder = new StringBuilder(payload.Length);
        builder.Append(payload, 0, first);
        for (var index = first; index < payload.Length; index++)
        {
            if (!IsStrippedFromFence(payload, index))
            {
                builder.Append(payload[index]);
            }
        }

        return builder.ToString();
    }

    private static bool IsStrippedFromFence(string payload, int index) => payload[index] switch
    {
        '\n' or '\t' => false,
        '\r' => index + 1 == payload.Length || payload[index + 1] != '\n',
        var character => char.IsControl(character) || MarkdownEscapeExtensions.IsBidiControl(character),
    };

    private static int LongestBacktickRun(string value)
    {
        var longest = 0;
        var current = 0;
        foreach (var character in value)
        {
            current = character == '`' ? current + 1 : 0;
            longest = Math.Max(longest, current);
        }

        return longest;
    }
}
