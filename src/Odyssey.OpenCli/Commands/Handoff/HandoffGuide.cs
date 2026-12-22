using Odyssey.Abstractions.Scanner;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Formatting;

namespace Odyssey.OpenCli.Commands.Handoff;

/// <summary>One migration guide in the handoff index, with every package it applies to as <c>ecosystem:name</c>.</summary>
internal sealed record HandoffGuide(MigrationGuide Guide, IReadOnlyList<string> Packages)
{
    /// <summary>The packages named in the text; the JSON names them all.</summary>
    private const int PackagesShown = 3;

    /// <summary>Each guide once, in the order <paramref name="reports"/> first show it.</summary>
    public static IReadOnlyList<HandoffGuide> Of(IReadOnlyList<ChangeReportRecord> reports) =>
    [
        .. reports
            .SelectMany(r => r.Content.MigrationGuides, (report, guide) => (report.Package, Guide: guide))
            .GroupBy(x => x.Guide, x => x.Package)
            .Select(g => new HandoffGuide(g.Key, [.. g.Distinct(StringComparer.OrdinalIgnoreCase)])),
    ];

    public string ToMarkdown() => $"- {Guide.ToMarkdown()} ({AppliesTo()})";

    private string AppliesTo()
    {
        var names = string.Join(", ", Packages.Take(PackagesShown).Select(p => p.EscapeMarkdownInline()));
        if (Packages.Count == 1)
        {
            return names;
        }

        var more = Packages.Count > PackagesShown ? ", …" : "";
        return $"{Counted.Of(Packages.Count, "package")}: {names}{more}";
    }
}
