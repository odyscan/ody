using System.Globalization;
using System.Text;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Formatting;

namespace Odyssey.OpenCli.Commands.Handoff;

/// <summary>
/// The index <c>ody handoff</c> writes: a title, a short preamble, the migration guides, then one entry per report,
/// most urgent first.
/// Past <see cref="TokenLimit"/>, upgrades with no finding and no breaking change shrink, from the last, to
/// names in one closing line. Findings and unsafe names always keep their entries, even past the limit.
/// </summary>
internal sealed record HandoffDocument(
    string Text, IReadOnlyList<HandoffGuide> Guides, IReadOnlyList<HandoffEntry> Entries, IReadOnlyList<HandoffEntry> Shrunk)
{
    public const string NothingToHandOff = "Nothing to hand off.";

    /// <summary>The size the index keeps to, counted as four characters to a token, as the output checks count it.</summary>
    public const int TokenLimit = 4000;

    private const int MaxCharacters = TokenLimit * 4;

    /// <summary>The guides shown in the text, so they leave room for the entries; the JSON has them all.</summary>
    private const int GuidesShown = 10;

    /// <summary>
    /// Room kept for the closing line once anything shrinks, besides the command in it: its words, counts and at least
    /// one name.
    /// </summary>
    private const int TailReserve = 180;

    /// <summary>
    /// The index of <paramref name="reports"/>, which come most urgent first. <paramref name="includeSuppressed"/> is
    /// whether <c>--all</c> was given, which the closing line's hint repeats. <paramref name="command"/> turns an ody
    /// command into the line an agent runs, or null when the workspace's path is not safe to paste.
    /// </summary>
    public static HandoffDocument Build(
        IReadOnlyList<ChangeReportRecord> reports,
        DiscoveryFilter scope,
        bool includeSuppressed,
        DateTime preparedAt,
        Func<string, string?> command)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(scope);

        if (reports.Count == 0)
        {
            return new(NothingToHandOff + Environment.NewLine, [], [], []);
        }

        var hint = Shown(HandoffJsonCommand(scope, includeSuppressed), command);
        var guides = HandoffGuide.Of(reports);
        var refresh = command("discover") is { } discover && command("scan") is { } scan
            ? $"{discover} && {scan}".ToMarkdownCodeSpan()
            : OutputContext.InWords("discover and scan");
        var top = Top(reports, scope, preparedAt, refresh, guides.Count > 0 ? GuidesNote(hint) : "") + GuidesBlock(guides, hint);
        var entries = reports
            .Select(r => new HandoffEntry(r, command))
            .Select(e => (Entry: e, Markdown: Environment.NewLine + e.ToMarkdown()))
            .ToList();
        var shrink = ToShrink(entries, top.Length + entries.Sum(e => e.Markdown.Length), TailReserve + hint.Length);
        var kept = entries.Where(e => !shrink.Contains(e.Entry)).ToList();
        HandoffEntry[] shrunk = [.. entries.Select(e => e.Entry).Where(shrink.Contains)];

        var sb = new StringBuilder(top);
        foreach (var (_, markdown) in kept)
        {
            sb.Append(markdown);
        }

        if (shrunk.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine(Tail(shrunk, hint, room: MaxCharacters - sb.Length - Environment.NewLine.Length));
        }

        return new(sb.ToString(), guides, [.. kept.Select(e => e.Entry)], shrunk);
    }

    private static string Shown(string odyCommand, Func<string, string?> command) =>
        command(odyCommand)?.ToMarkdownCodeSpan() ?? OutputContext.InWords(odyCommand).EscapeMarkdownInline();

    private static string GuidesNote(string hint) =>
        " Migration guides come first, by the major version they move to; "
        + $"{hint} names every package a guide applies to.";

    private static string GuidesBlock(IReadOnlyList<HandoffGuide> guides, string hint)
    {
        if (guides.Count == 0)
        {
            return "";
        }

        var sb = new StringBuilder();
        sb.AppendLine().AppendLine("## Migration guides");
        foreach (var guide in guides.Take(GuidesShown))
        {
            sb.AppendLine(guide.ToMarkdown());
        }

        if (guides.Count > GuidesShown)
        {
            sb.AppendLine();
            sb.AppendLine($"+{Counted.Of(guides.Count - GuidesShown, "more guide")}; {hint} lists them.");
        }

        return sb.ToString();
    }

    /// <summary>
    /// The entries to shrink, from the last: once the index is over the limit, enough that it fits with room for
    /// the closing line.
    /// </summary>
    private static HashSet<HandoffEntry> ToShrink(
        IReadOnlyList<(HandoffEntry Entry, string Markdown)> entries, int length, int reserve)
    {
        var shrink = new HashSet<HandoffEntry>();
        if (length <= MaxCharacters)
        {
            return shrink;
        }

        for (var i = entries.Count - 1; i >= 0 && length + reserve > MaxCharacters; i--)
        {
            if (entries[i].Entry.CanShrink)
            {
                length -= entries[i].Markdown.Length;
                shrink.Add(entries[i].Entry);
            }
        }

        return shrink;
    }

    /// <summary>
    /// The closing line: the shrunk upgrades by <c>ecosystem:name</c> while <paramref name="room"/> characters
    /// last, then a count of the rest and the command that lists them all.
    /// </summary>
    private static string Tail(IReadOnlyList<HandoffEntry> shrunk, string hint, int room)
    {
        var upgrades = $"+{Counted.Of(shrunk.Count, "upgrade")} with no known breaking change";
        string[] names = [.. shrunk.Select(e => e.Report.Package.EscapeMarkdownInline())];
        var all = $"{upgrades}: {string.Join(", ", names)}.";
        if (all.Length <= room)
        {
            return all;
        }

        var head = upgrades + ": ";
        var shown = 0;
        var used = head.Length;
        while (shown < names.Length && used + names[shown].Length + 2 + Rest(names.Length - shown - 1, hint).Length <= room)
        {
            used += names[shown].Length + 2;
            shown++;
        }

        return shown == 0
            ? $"{upgrades}; {hint} lists them."
            : head + string.Concat(names.Take(shown).Select(n => n + ", ")) + Rest(names.Length - shown, hint);
    }

    private static string Rest(int count, string hint) => $"… and {count} more; {hint} lists them.";

    /// <summary><c>handoff --json</c> in the same scope, which names every guide and every shrunk upgrade.</summary>
    private static string HandoffJsonCommand(DiscoveryFilter scope, bool includeSuppressed)
    {
        var sb = new StringBuilder("handoff --json");
        foreach (var ecosystem in scope.Ecosystems)
        {
            sb.Append(" -e ").Append(ecosystem);
        }

        foreach (var pattern in scope.IdentifierPatterns)
        {
            sb.Append(" -i '").Append(pattern).Append('\'');
        }

        return includeSuppressed ? sb.Append(" --all").ToString() : sb.ToString();
    }

    private static string Top(
        IReadOnlyList<ChangeReportRecord> reports, DiscoveryFilter scope, DateTime preparedAt, string refresh, string guidesNote)
    {
        var sb = new StringBuilder();
        sb.Append("# Handoff: ").AppendLine(Title(reports));
        sb.AppendLine();
        sb.Append("Prepared by `ody handoff` on ")
          .Append(preparedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
          .Append(" UTC for ")
          .Append(Describe(scope))
          .Append('.')
          .Append(guidesNote)
          .AppendLine(" Each entry below is one open change report, most urgent first. When you take one on, run "
              + "its `ody report show` command, if it has one, to read its digest. Apply them as the `ody-apply` skill "
              + "describes: one dependency per branch and pull request. This document changes nothing; the next "
              + $"{refresh} replaces it.");
        return sb.ToString();
    }

    private static string Title(IReadOnlyList<ChangeReportRecord> reports)
    {
        var suppressed = reports.Count(r => r.IsSuppressed);
        var noun = reports.Count == 1 ? "report" : "reports";
        return suppressed == 0
            ? $"{reports.Count} open {noun}"
            : $"{reports.Count} open {noun} ({suppressed} suppressed)";
    }

    private static string Describe(DiscoveryFilter scope)
    {
        if (scope.IsUnrestricted)
        {
            return "every integration";
        }

        var parts = new List<string>(2);
        if (scope.Ecosystems.Count > 0)
        {
            parts.Add("ecosystem " + string.Join(", ", scope.Ecosystems.Select(e => e.EscapeMarkdownInline())));
        }
        if (scope.IdentifierPatterns.Count > 0)
        {
            parts.Add("identifier " + string.Join(" or ", scope.IdentifierPatterns.Select(p => p.EscapeMarkdownInline())));
        }
        return string.Join(", ", parts);
    }
}
