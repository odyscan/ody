using System.Text.RegularExpressions;
using Odyssey.ConsoleUi.Output;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Output;

/// <summary>
/// Styles the Markdown <c>report show</c> and <c>handoff</c> write, for a person at a terminal: headings and labels
/// bold, code spans in the accent, severities and advisory IDs in their colors, and no markers or backslash
/// escapes. It styles only what those commands write themselves. Text they escaped came from release notes: it
/// loses its backslashes and gets no style, and a fenced block stays as it is.
/// </summary>
internal static partial class TerminalMarkdown
{
    private const string Severities = "Critical|High|Medium|Low";

    private const string AdvisoryId = @"(?:GHSA(?:-[0-9a-z]{4}){3}|CVE-\d{4}-\d{4,})";

    private const string Escaped = @"\\(?<escaped>[!-/:-@\[-`{-~])";

    public static string Render(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        var lines = markdown.Split('\n');
        string? fence = null;
        for (var index = 0; index < lines.Length; index++)
        {
            var carriageReturn = lines[index].EndsWith('\r') ? "\r" : string.Empty;
            lines[index] = RenderLine(lines[index][..^carriageReturn.Length], ref fence) + carriageReturn;
        }

        return string.Join('\n', lines);
    }

    private static string RenderLine(string line, ref string? fence)
    {
        if (fence is null)
        {
            fence = FenceStart().Match(line) is { Success: true } start ? start.Value : null;
            return fence is null ? RenderProse(line) : Ink.Dim.Ansi(line);
        }

        if (line != fence)
        {
            return line;
        }

        fence = null;
        return Ink.Dim.Ansi(line);
    }

    private static string RenderProse(string line)
    {
        if (Heading().Match(line) is { Success: true } heading)
        {
            return RenderHeading(Unescaped(heading.Groups["text"].Value));
        }

        if (SeverityLine().Match(line) is { Success: true } severity)
        {
            return $"{Ink.Strong.Ansi("Severity:")} {InkSeverity(severity.Groups["severity"].Value)}";
        }

        var advisories = HandoffAdvisories().Match(line);
        return BareAdvisoryId().Replace(advisories.Value, id => Ink.Error.Ansi(id.Value))
            + Token().Replace(line[advisories.Length..], RenderToken);
    }

    private static string RenderHeading(string text)
    {
        if (HandoffSeverity().Match(text) is not { Success: true } ending)
        {
            return Ink.Strong.Ansi(text);
        }

        var severity = ending.Groups["severity"];
        var suppressed = ending.Groups["suppressed"];
        return Ink.Strong.Ansi(text[..severity.Index])
            + Ink.Strong.Ansi(InkSeverity(severity.Value))
            + (suppressed.Success ? Ink.Strong.Ansi(suppressed.Value) : string.Empty);
    }

    private static string Unescaped(string text) => Escape().Replace(text, escape => escape.Groups["escaped"].Value);

    private static string RenderToken(Match token) => token.Groups switch
    {
        var groups when groups["escaped"].Success => groups["escaped"].Value,
        var groups when groups["code"].Success => Ink.Accent.Ansi(groups["code"].Value),
        var groups when groups["advisory"].Success => Ink.Error.Ansi(groups["advisory"].Value),
        var groups => Ink.Strong.Ansi(Unescaped(groups["strong"].Value)),
    };

    private static string InkSeverity(string word) => Ink.For(Enum.Parse<Severity>(word))?.Ansi(word) ?? word;

    [GeneratedRegex("^`{3,}")]
    private static partial Regex FenceStart();

    [GeneratedRegex("^#{1,6} (?<text>.*)$")]
    private static partial Regex Heading();

    [GeneratedRegex($@"^\*\*Severity:\*\* (?<severity>{Severities})$")]
    private static partial Regex SeverityLine();

    /// <summary>
    /// The end of a handoff entry's heading. A report's own heading has a separator after its ecosystem too, so
    /// a version that ends like a severity does not match.
    /// </summary>
    [GeneratedRegex($@"^(?:(?! · ).)* · (?<severity>{Severities})(?<suppressed> \(suppressed\))?$")]
    private static partial Regex HandoffSeverity();

    /// <summary>The advisories a handoff entry's reason line starts with, which are the only bare IDs ody writes.</summary>
    [GeneratedRegex($@"^(?:advisory|advisories) (?:{AdvisoryId} \([A-Za-z]+\)(?:, )?)+")]
    private static partial Regex HandoffAdvisories();

    [GeneratedRegex(AdvisoryId)]
    private static partial Regex BareAdvisoryId();

    [GeneratedRegex(Escaped)]
    private static partial Regex Escape();

    /// <summary>
    /// A backslash escape; a code span closed by as many backticks as open it; an advisory ID in bold, as a
    /// report lists it; or a bold run.
    /// </summary>
    [GeneratedRegex(
        Escaped
        + @"|(?<!`)(?>(?<ticks>`+)) ?(?<code>.+?) ?(?<!`)\k<ticks>(?!`)"
        + $@"|\*\*(?<advisory>{AdvisoryId})\*\*"
        + @"|\*\*(?<strong>.+?)\*\*")]
    private static partial Regex Token();
}
