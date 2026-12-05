namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>What the transitive pass found this scan.</summary>
/// <param name="Checked">Pairs whose advisory check completed.</param>
/// <param name="Vulnerable">Checked pairs with at least one advisory.</param>
/// <param name="Written">Transitive reports this scan created, not counting ones it restated.</param>
/// <param name="NotChecked">Pairs whose check could not run; their earlier report, if any, stands.</param>
/// <param name="PrivateFeed">The part of <paramref name="NotChecked"/> held back because the feed is private.</param>
internal sealed record TransitiveScanResult(int Checked, int Vulnerable, int Written, int NotChecked, int PrivateFeed)
{
    public static TransitiveScanResult None { get; } = new(0, 0, 0, 0, 0);
}
