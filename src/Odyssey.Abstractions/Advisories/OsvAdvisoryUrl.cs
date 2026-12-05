using Odyssey.Abstractions.Security;

namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// The osv.dev link for an advisory id. The id comes from the feed, so it is encoded: a raw <c>?</c>,
/// <c>#</c> or <c>/</c> would change where the link points.
/// </summary>
public static class OsvAdvisoryUrl
{
    /// <summary>The link for <paramref name="id"/>, or empty when it cannot be made inert.</summary>
    public static string For(string id) =>
        id.TryToUrlPathSegment(out var segment)
            ? $"https://osv.dev/vulnerability/{segment}"
            : string.Empty;
}
