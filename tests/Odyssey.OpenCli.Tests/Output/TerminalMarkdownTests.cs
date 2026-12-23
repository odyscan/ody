using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Tests.Commands.Scan;
using Odyssey.Reporting.Formatting;

namespace Odyssey.OpenCli.Tests.Output;

public sealed class TerminalMarkdownTests
{
    [Test]
    public async Task Render_AHeading_IsBoldWithoutItsMarker()
    {
        await Assert.That(TerminalMarkdown.Render("# npm · lodash 4.17.20 → 4.18.1"))
            .IsEqualTo(Ink.Strong.Ansi("npm · lodash 4.17.20 → 4.18.1"));
        await Assert.That(TerminalMarkdown.Render("### 4.18.0")).IsEqualTo(Ink.Strong.Ansi("4.18.0"));
    }

    [Test]
    [Arguments("Critical", "1;31")]
    [Arguments("High", "33")]
    [Arguments("Medium", "")]
    [Arguments("Low", "2")]
    public async Task Render_AHandoffEntryHeading_InksTheSeverityWordAndStaysBold(string severity, string code)
    {
        var lead = Ink.Strong.Ansi("npm zod 3.20.0 → 4.6.7 · ");

        await Assert.That(TerminalMarkdown.Render($"## npm zod 3.20.0 → 4.6.7 · {severity}"))
            .IsEqualTo(lead + Ink.Strong.Ansi(Inked(severity, code)));
        await Assert.That(TerminalMarkdown.Render($"## npm zod 3.20.0 → 4.6.7 · {severity} (suppressed)"))
            .IsEqualTo(lead + Ink.Strong.Ansi(Inked(severity, code)) + Ink.Strong.Ansi(" (suppressed)"));
    }

    [Test]
    public async Task Render_AReportHeadingWhoseVersionEndsLikeASeverity_HasNoSeverityColor()
    {
        await Assert.That(TerminalMarkdown.Render("# npm · lodash 4.17.20 → 4.18.1 · Critical"))
            .IsEqualTo(Ink.Strong.Ansi("npm · lodash 4.17.20 → 4.18.1 · Critical"))
            .Because("the version comes from the scanned repository, and only ody says how severe a report is");
    }

    [Test]
    [Arguments("Critical", "1;31")]
    [Arguments("High", "33")]
    [Arguments("Medium", "")]
    [Arguments("Low", "2")]
    public async Task Render_TheSeverityLine_InksTheSeverityWord(string severity, string code)
    {
        await Assert.That(TerminalMarkdown.Render($"**Severity:** {severity}"))
            .IsEqualTo($"{Ink.Strong.Ansi("Severity:")} {Inked(severity, code)}");
    }

    [Test]
    [Arguments("- **GHSA-29mw-wpgm-hmr9** (Medium) — ReDoS in lodash", "- [GHSA-29mw-wpgm-hmr9] (Medium) — ReDoS in lodash")]
    [Arguments("advisory CVE-2026-1234 (High), transitive", "advisory [CVE-2026-1234] (High), transitive")]
    [Arguments(
        "advisories GHSA-m95q-7qp3-xv42 (Medium), CVE-2026-1234 (High), 2 breaking changes (2.0.0)",
        "advisories [GHSA-m95q-7qp3-xv42] (Medium), [CVE-2026-1234] (High), 2 breaking changes (2.0.0)")]
    public async Task Render_AnAdvisoryIdOdyWrote_IsRed(string line, string expected)
    {
        var red = Ink.Error.Ansi("|").Split('|');

        await Assert.That(TerminalMarkdown.Render(line)).IsEqualTo(expected.Replace("[", red[0]).Replace("]", red[1]));
    }

    [Test]
    [Arguments(@"- 4.18.0: fixes GHSA-29mw-wpgm-hmr9, \*\*CVE-2026-1234\*\*", "- 4.18.0: fixes GHSA-29mw-wpgm-hmr9, **CVE-2026-1234**")]
    [Arguments("see GHSA-29mw-wpgm-hmr9** here", "see GHSA-29mw-wpgm-hmr9** here")]
    [Arguments(@"- 5.3.0: Injection via \`\_.template\`, \*\*methods removed\*\*: old", "- 5.3.0: Injection via `_.template`, **methods removed**: old")]
    public async Task Render_TextFromReleaseNotes_GetsNoStyle(string line, string expected)
    {
        await Assert.That(TerminalMarkdown.Render(line)).IsEqualTo(expected)
            .Because("a release note must not look like a label, a command or an advisory that ody wrote");
    }

    [Test]
    public async Task Render_AGlobFromReleaseNotes_KeepsEveryCharacter()
    {
        const string Glob = "src/**/test/**/*.js";

        await Assert.That(TerminalMarkdown.Render(Glob.EscapeMarkdownInline())).IsEqualTo(Glob);
    }

    [Test]
    [Arguments("→ `ody report show npm:zod`", "ody report show npm:zod")]
    [Arguments("→ `` a`b ``", "a`b")]
    public async Task Render_ACodeSpan_IsInTheAccentWithoutItsBackticks(string line, string code)
    {
        await Assert.That(TerminalMarkdown.Render(line)).IsEqualTo($"→ {Ink.Accent.Ansi(code)}");
    }

    [Test]
    public async Task Render_BackslashEscapes_ShowTheCharacterTheyProtect()
    {
        await Assert.That(TerminalMarkdown.Render(@"- 4.18.0: a \` alone, \<b\> and \#top"))
            .IsEqualTo("- 4.18.0: a ` alone, <b> and #top");
    }

    [Test]
    public async Task Render_SeveralSpansOnOneLine_AreEachStyled()
    {
        await Assert.That(TerminalMarkdown.Render(@"`a` then `b`, **c \* d** and **e**"))
            .IsEqualTo($"{Ink.Accent.Ansi("a")} then {Ink.Accent.Ansi("b")}, {Ink.Strong.Ansi("c * d")} and {Ink.Strong.Ansi("e")}");
    }

    [Test]
    public async Task Render_ALongRunOfUnclosedBackticks_ComesBackAsItIs()
    {
        var line = "a " + new string('`', 2000) + " b";

        await Assert.That(TerminalMarkdown.Render(line)).IsEqualTo(line);
    }

    [Test]
    public async Task Render_AFenceThatNeverCloses_KeepsTheRestAsItIs()
    {
        await Assert.That(TerminalMarkdown.Render("```text\n**x**")).IsEqualTo($"{Ink.Dim.Ansi("```text")}\n**x**");
    }

    [Test]
    public async Task Render_AFencedBlock_KeepsItsLinesAsTheyAreAndDimsTheFence()
    {
        var markdown = "````text\n## v4.18.0\n**Full Changelog**: \\`x\\`\n```\nstill inside\n````\n**after:** done";

        var rendered = TerminalMarkdown.Render(markdown);

        await Assert.That(rendered).IsEqualTo(
            $"{Ink.Dim.Ansi("````text")}\n## v4.18.0\n**Full Changelog**: \\`x\\`\n```\nstill inside\n{Ink.Dim.Ansi("````")}\n{Ink.Strong.Ansi("after:")} done")
            .Because("release notes are someone else's text, and a shorter fence inside them does not end the block");
    }

    [Test]
    public async Task Render_KeepsEachLineEnding()
    {
        await Assert.That(TerminalMarkdown.Render("a\r\n\r\n**b**\n")).IsEqualTo($"a\r\n\r\n{Ink.Strong.Ansi("b")}\n");
    }

    [Test]
    public async Task Render_ADigest_ReadsAsPlainTextWithoutItsColor()
    {
        var markdown = string.Join('\n',
            "# npm · lodash 4.17.20 → 4.18.1",
            "",
            "**Severity:** High",
            "**Declared in:** package.json",
            "",
            "## Migration guides",
            "- 5: `https://expressjs.com/en/guide/migrating-5/`",
            "",
            "Left out: 13 new features. Full report: `ody report show --full npm:lodash`");

        await Assert.That(ScanColorTests.WithoutColor(TerminalMarkdown.Render(markdown))).IsEqualTo(string.Join('\n',
            "npm · lodash 4.17.20 → 4.18.1",
            "",
            "Severity: High",
            "Declared in: package.json",
            "",
            "Migration guides",
            "- 5: https://expressjs.com/en/guide/migrating-5/",
            "",
            "Left out: 13 new features. Full report: ody report show --full npm:lodash"));
    }

    private static string Inked(string word, string code) => code.Length == 0 ? word : $"\u001b[{code}m{word}\u001b[0m";
}
