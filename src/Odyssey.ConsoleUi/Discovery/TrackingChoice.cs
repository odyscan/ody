using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Discovery;

/// <summary>
/// One entry in the tracking selector: an ecosystem header (<see cref="Row"/> is null) or an integration.
/// <see cref="Label"/> is Spectre markup with every value escaped.
/// </summary>
internal sealed record TrackingChoice(string Label, ReviewRow? Row)
{
    public static TrackingChoice ForGroup(EcosystemGroup group) =>
        new(
            $"[bold]{Markup.Escape(group.Ecosystem)}[/]  [grey]— {group.Found} found · {group.New} new · " +
            $"{group.Updated} updated · {group.Removed} removed[/]",
            Row: null);

    public static TrackingChoice ForRow(ReviewRow row) =>
        new(RowLabel(row), row);

    private static string RowLabel(ReviewRow row)
    {
        var version = Markup.Escape(row.ResolvedVersion ?? "-");
        var frozen = row.FrozenState switch
        {
            FrozenState.Frozen => " ●",
            FrozenState.Partial => " ◐",
            _ => string.Empty,
        };
        var state = row.State switch
        {
            ReviewState.New => "  [green]new[/]",
            ReviewState.Updated => "  [yellow]updated[/]",
            ReviewState.Removed => "  [red]removed[/]",
            _ => string.Empty,
        };
        var scope = string.IsNullOrEmpty(row.Scope)
            ? string.Empty
            : $"  [grey][[{Markup.Escape(row.Scope)}]][/]";
        var manifests = row.Manifests.Count == 1 ? "1 manifest" : $"{row.Manifests.Count} manifests";

        return $"[bold]{Markup.Escape(row.Identifier)}[/]  [grey]{version}[/]{frozen}{state}{scope}  [grey]({manifests})[/]";
    }
}
