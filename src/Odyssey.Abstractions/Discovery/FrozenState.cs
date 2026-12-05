namespace Odyssey.Abstractions.Discovery;

/// <summary>Whether an integration's occurrences fix it to one exact version.</summary>
public enum FrozenState
{
    /// <summary>No occurrence fixes an exact version, or there are none.</summary>
    None,

    /// <summary>Some occurrences fix an exact version and some do not.</summary>
    Partial,

    /// <summary>Every occurrence fixes an exact version.</summary>
    Frozen,
}
