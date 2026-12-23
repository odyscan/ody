namespace Odyssey.Orchestration.Enrichers;

/// <summary>The line that opens a Markdown code block: three or more backticks or tildes.</summary>
internal readonly record struct MarkdownFence(char Mark, int Length)
{
    private const int MinLength = 3;

    /// <summary>The code block that is open after <paramref name="line"/>, given the one open before it.</summary>
    public static MarkdownFence? After(MarkdownFence? open, string line)
    {
        var text = line.AsSpan().Trim();
        if (open is { } fence)
            return fence.IsClosedBy(text) ? null : open;

        return Opening(text);
    }

    private static MarkdownFence? Opening(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || text[0] is not ('`' or '~'))
            return null;

        var mark = text[0];
        var info = text.TrimStart(mark);
        var length = text.Length - info.Length;
        var isInlineCode = mark == '`' && info.Contains('`');
        return length >= MinLength && !isInlineCode ? new MarkdownFence(mark, length) : null;
    }

    private bool IsClosedBy(ReadOnlySpan<char> text) => text.Length >= Length && text.TrimStart(Mark).IsEmpty;
}
