namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// The GitHub page that compares two versions; <paramref name="Url"/> is empty when there is none.
/// <paramref name="CouldNotLook"/> is true when a lookup failed or was not made, so a link may still exist.
/// </summary>
public sealed record CompareLink(string Url, bool CouldNotLook)
{
    public static readonly CompareLink None = new(string.Empty, CouldNotLook: false);

    public static readonly CompareLink NotLookedUp = new(string.Empty, CouldNotLook: true);
}
