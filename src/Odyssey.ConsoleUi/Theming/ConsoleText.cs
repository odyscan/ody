using System.Globalization;
using System.Text;

namespace Odyssey.ConsoleUi.Theming;

/// <summary>
/// Measures text in terminal columns, not UTF-16 units: wide East Asian and emoji characters take two
/// columns, combining and format marks none.
/// </summary>
public static class ConsoleText
{
    internal static int DisplayWidth(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return 0;
        }

        var width = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            width += RuneWidth(rune);
        }

        return width;
    }

    /// <summary>
    /// Cuts <paramref name="value"/> to fit <paramref name="maxColumns"/> columns, ending with an ellipsis
    /// when cut. Never splits a surrogate pair.
    /// </summary>
    public static string Truncate(string value, int maxColumns)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (maxColumns <= 0)
        {
            return string.Empty;
        }

        if (DisplayWidth(value) <= maxColumns)
        {
            return value;
        }

        const int ellipsisWidth = 1;
        var budget = maxColumns - ellipsisWidth;
        var used = 0;
        var builder = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            var runeWidth = RuneWidth(rune);
            if (used + runeWidth > budget)
            {
                break;
            }

            builder.Append(rune.ToString());
            used += runeWidth;
        }

        builder.Append('…');
        return builder.ToString();
    }

    private static int RuneWidth(Rune rune)
    {
        var category = Rune.GetUnicodeCategory(rune);
        if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format)
        {
            return 0;
        }

        return IsWide(rune.Value) ? 2 : 1;
    }

    private static bool IsWide(int codePoint) =>
        codePoint is (>= 0x1100 and <= 0x115F)
            or (>= 0x2E80 and <= 0x303E)
            or (>= 0x3041 and <= 0x33FF)
            or (>= 0x3400 and <= 0x4DBF)
            or (>= 0x4E00 and <= 0x9FFF)
            or (>= 0xA000 and <= 0xA4CF)
            or (>= 0xAC00 and <= 0xD7A3)
            or (>= 0xF900 and <= 0xFAFF)
            or (>= 0xFE30 and <= 0xFE4F)
            or (>= 0xFF00 and <= 0xFF60)
            or (>= 0xFFE0 and <= 0xFFE6)
            or (>= 0x1F300 and <= 0x1FAFF)
            or (>= 0x20000 and <= 0x3FFFD);
}
