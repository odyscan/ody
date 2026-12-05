namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>What <c>discover</c> does with stored integrations inside the filter that this walk did not find.</summary>
public enum AbsentResolution
{
    /// <summary>Leave them tracked. Zero, so an accidental default does nothing.</summary>
    Ignore = 0,

    /// <summary>Keep them but stop tracking them (<c>--untrack-absent</c>).</summary>
    Untrack,

    /// <summary>Delete them (<c>--prune</c>).</summary>
    Prune,
}
