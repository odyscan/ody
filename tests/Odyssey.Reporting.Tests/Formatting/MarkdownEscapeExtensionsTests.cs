using System.Text;
using Odyssey.Reporting.Formatting;

namespace Odyssey.Reporting.Tests.Formatting;

public sealed class MarkdownEscapeExtensionsTests
{
    private const char ArabicLetterMark = (char)0x061C;
    private const char RightToLeftOverride = (char)0x202E;
    private const char FirstStrongIsolate = (char)0x2068;
    private const char ZeroWidthJoiner = (char)0x200D;
    private const char LineSeparator = (char)0x2028;
    private const char ParagraphSeparator = (char)0x2029;

    [Test]
    [Arguments("x](https://evil.example)", "x\\](https:\\//evil.example)")]
    [Arguments("[click](https://evil.example)", "\\[click\\](https:\\//evil.example)")]
    [Arguments("<img src=x onerror=alert(1)>", "\\<img src=x onerror=alert(1)>")]
    [Arguments("a `code` span", "a \\`code\\` span")]
    [Arguments("**bold** and _under_", "\\*\\*bold\\*\\* and \\_under\\_")]
    [Arguments("&amp;", "\\&amp;")]
    [Arguments("~~struck~~", "\\~\\~struck\\~\\~")]
    [Arguments("cell | cell", "cell \\| cell")]
    public async Task EscapeMarkdownInline_NeutralisesInlineConstructs(string input, string expected)
    {
        await Assert.That(input.EscapeMarkdownInline()).IsEqualTo(expected);
    }

    [Test]
    public async Task EscapeMarkdownInline_EscapesTheBackslashFirst_SoAnEscapedBracketCannotSurvive()
    {
        await Assert.That("\\[click](https://evil.example)".EscapeMarkdownInline())
            .IsEqualTo("\\\\\\[click\\](https:\\//evil.example)");
    }

    [Test]
    [Arguments("@angular/core", "@angular/core")]
    [Arguments("FluentValidation", "FluentValidation")]
    [Arguments("1.2.3-rc.1", "1.2.3-rc.1")]
    [Arguments("Directory.Packages.props", "Directory.Packages.props")]
    [Arguments("react-dom 18-to-19", "react-dom 18-to-19")]
    [Arguments("", "")]
    public async Task EscapeMarkdownInline_LeavesConformingIdentifiersUntouched(string input, string expected)
    {
        await Assert.That(input.EscapeMarkdownInline()).IsEqualTo(expected);
    }

    [Test]
    [Arguments("line one\nline two", "line one line two")]
    [Arguments("line one\r\nline two", "line one line two")]
    [Arguments("tab\tseparated", "tab separated")]
    public async Task EscapeMarkdownInline_CollapsesLineBreaksAndControlCharacters(string input, string expected)
    {
        await Assert.That(input.EscapeMarkdownInline()).IsEqualTo(expected);
    }

    [Test]
    public async Task EscapeMarkdownInline_CollapsesTheSeparatorsRenderersTreatAsLineBreaks()
    {
        await Assert.That($"one{LineSeparator}two".EscapeMarkdownInline()).IsEqualTo("one two")
            .Because("char.IsControl misses the line and paragraph separators");
        await Assert.That($"one{ParagraphSeparator}# two".EscapeMarkdownInline()).IsEqualTo("one # two");
    }

    [Test]
    public async Task EscapeMarkdownInline_CollapsesBidiOverrides_SoAnIdentifierCannotBeReordered()
    {
        await Assert.That($"safe{RightToLeftOverride}evil".EscapeMarkdownInline()).IsEqualTo("safe evil");
        await Assert.That($"safe{FirstStrongIsolate}evil".EscapeMarkdownInline()).IsEqualTo("safe evil");
        await Assert.That($"safe{ArabicLetterMark}evil".EscapeMarkdownInline()).IsEqualTo("safe evil");
    }

    [Test]
    public async Task EscapeMarkdownInline_KeepsTheFormatCharactersThatCarryMeaning()
    {
        await Assert.That($"a{ZeroWidthJoiner}b".EscapeMarkdownInline()).IsEqualTo($"a{ZeroWidthJoiner}b")
            .Because("emoji and several scripts need a zero-width joiner, and it reorders nothing");
    }

    [Test]
    [Arguments("https://evil.example", "https:\\//evil.example")]
    [Arguments("ftp://evil.example", "ftp:\\//evil.example")]
    [Arguments("www.evil.example", "www\\.evil.example")]
    [Arguments("WWW.EVIL.EXAMPLE", "WWW\\.EVIL.EXAMPLE")]
    [Arguments("security@evil.example", "security\\@evil.example")]
    public async Task EscapeMarkdownInline_BreaksAutolinkTriggers(string input, string expected)
    {
        await Assert.That(input.EscapeMarkdownInline()).IsEqualTo(expected)
            .Because("GFM and markdown-it turn a bare URL into a link on their own");
    }

    [Test]
    public async Task EscapeMarkdownInline_LeavesAScopedPackageNameUnescaped()
    {
        await Assert.That("@angular/core".EscapeMarkdownInline()).IsEqualTo("@angular/core")
            .Because("the e-mail rule keys off an alphanumeric before the \"@\", which a scope never has");
        await Assert.That("bare/@scope/pkg".EscapeMarkdownInline()).IsEqualTo("bare/@scope/pkg");
    }

    [Test]
    [Arguments("## Verified Safe", "\\## Verified Safe")]
    [Arguments("> quoted", "\\> quoted")]
    [Arguments("- bullet", "\\- bullet")]
    [Arguments("+ bullet", "\\+ bullet")]
    [Arguments("=== setext", "\\=== setext")]
    [Arguments("1. ordered", "1\\. ordered")]
    [Arguments("12) ordered", "12\\) ordered")]
    [Arguments("  ## indented heading", "  \\## indented heading")]
    [Arguments("   ## three spaces still bites", "   \\## three spaces still bites")]
    public async Task EscapeMarkdownInline_EscapesALeadingBlockMarker(string input, string expected)
    {
        await Assert.That(input.EscapeMarkdownInline()).IsEqualTo(expected);
    }

    [Test]
    public async Task EscapeMarkdownInline_PastFourSpaces_LeavesTheMarkerAlone()
    {
        await Assert.That("    ## indented code".EscapeMarkdownInline()).IsEqualTo("    ## indented code")
            .Because("four spaces make a code block, where the marker is inert and a backslash would show");
    }

    [Test]
    [Arguments("   ")]
    [Arguments(" ")]
    public async Task EscapeMarkdownInline_OnAllWhitespace_IsUnchanged(string input)
    {
        await Assert.That(input.EscapeMarkdownInline()).IsEqualTo(input);
    }

    [Test]
    public async Task EscapeMarkdownInline_OnControlCharactersOnly_CollapsesToASingleSpace()
    {
        await Assert.That("\r\n\t".EscapeMarkdownInline()).IsEqualTo(" ");
    }

    [Test]
    public async Task EscapeMarkdownInline_PreservesSurrogatePairs()
    {
        const string emoji = "\uD83D\uDE80 launch";

        await Assert.That(emoji.EscapeMarkdownInline()).IsEqualTo(emoji)
            .Because("char.IsControl reads UTF-16 code units, so neither half of a pair may look like one");
    }

    [Test]
    public async Task EscapeMarkdownInline_OnALongHostilePayload_StaysLinear()
    {
        var payload = new StringBuilder();
        for (var index = 0; index < 2_000; index++)
        {
            payload.Append("https://a.example [x](y) ");
        }

        var escaped = payload.ToString().EscapeMarkdownInline();

        await Assert.That(escaped).DoesNotContain("https://");
        await Assert.That(escaped.Length).IsGreaterThan(payload.Length);
    }
}
