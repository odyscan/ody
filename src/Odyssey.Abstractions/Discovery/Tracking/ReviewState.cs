namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>How a reviewed integration relates to the stored baseline.</summary>
public enum ReviewState
{
    /// <summary>Found and in the baseline, with the same resolved version.</summary>
    Unchanged,

    /// <summary>Found, but not in the baseline.</summary>
    New,

    /// <summary>Found and in the baseline, but the resolved version changed.</summary>
    Updated,

    /// <summary>In the baseline, but no longer declared in code.</summary>
    Removed,
}
