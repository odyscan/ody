namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// Where the listed ranges come from. A host whose list can change while it runs registers its own; with none
/// registered, nothing is listed.
/// </summary>
public interface IInternalScanTargetsSource
{
    /// <summary>Read for every check, so it must answer from memory.</summary>
    InternalScanTargets Current { get; }
}
