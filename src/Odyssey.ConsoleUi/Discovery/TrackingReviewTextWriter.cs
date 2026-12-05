using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Discovery;

/// <summary>
/// Writes a <see cref="TrackingReview"/> as a summary table and one detail table per ecosystem. A console
/// without colour prints plain text.
/// </summary>
public static class TrackingReviewTextWriter
{
    public static void Write(IAnsiConsole console, TrackingReview review)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(review);

        if (review.Groups.Count == 0)
        {
            console.WriteLine("No integrations to display.");
            return;
        }

        WriteSummary(console, review);

        var showScope = review.Groups.Any(g => g.Rows.Any(r => !string.IsNullOrEmpty(r.Scope)));
        var columns = DetailColumns(showScope);

        foreach (var group in review.Groups)
        {
            console.WriteLine();
            console.MarkupLine($"[bold]{Markup.Escape(group.Ecosystem)}[/]");
            WriteSection(console, group, columns);
        }
    }

    /// <summary>Writes only the summary table. The interactive prompt shows it above the selector.</summary>
    internal static void WriteSummary(IAnsiConsole console, TrackingReview review)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(review);

        var table = new Table();
        table.AddColumns("Ecosystem", "Found", "New", "Updated", "Removed", "Tracked");

        foreach (var group in review.Groups)
        {
            table.AddRow(
                Markup.Escape(group.Ecosystem),
                group.Found.ToString(),
                group.New.ToString(),
                group.Updated.ToString(),
                group.Removed.ToString(),
                group.Tracked.ToString());
        }

        console.Write(table);
    }

    private static void WriteSection(IAnsiConsole console, EcosystemGroup group, IReadOnlyList<DetailColumn> columns)
    {
        var table = new Table();
        table.AddColumns([.. columns.Select(c => c.Header)]);

        foreach (var row in group.Rows)
            table.AddRow([.. columns.Select(c => c.Cell(row))]);

        console.Write(table);
    }

    private static IReadOnlyList<DetailColumn> DetailColumns(bool showScope)
    {
        var columns = new List<DetailColumn>
        {
            new("Tracked", row => row.IsTracked ? "[[x]]" : "[[ ]]"),
            new("Name", row => Markup.Escape(row.Identifier)),
            new("Version", row => Markup.Escape(row.ResolvedVersion ?? "-")),
        };
        if (showScope)
            columns.Add(new("Scope", row => Markup.Escape(string.IsNullOrEmpty(row.Scope) ? "-" : row.Scope)));
        columns.Add(new("State", row => StateLabel(row.State)));
        columns.Add(new("Frozen", row => FrozenGlyph(row.FrozenState)));
        columns.Add(new("Manifests", row => Markup.Escape(row.Manifests.Count > 0 ? string.Join(", ", row.Manifests) : "-")));
        return columns;
    }

    private readonly record struct DetailColumn(string Header, Func<ReviewRow, string> Cell);

    private static string StateLabel(ReviewState state) => state switch
    {
        ReviewState.New => "new",
        ReviewState.Updated => "updated",
        ReviewState.Removed => "removed",
        _ => "-",
    };

    private static string FrozenGlyph(FrozenState state) => state switch
    {
        FrozenState.Frozen => "●",
        FrozenState.Partial => "◐",
        _ => "-",
    };
}
