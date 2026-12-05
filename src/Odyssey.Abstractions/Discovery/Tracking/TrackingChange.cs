namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>
/// One tracking flip the user made in the review, for the caller to save. Only real changes are emitted.
/// <paramref name="IsTracked"/> is the tracking state after the change.
/// </summary>
public sealed record TrackingChange(string Ecosystem, string Identifier, bool IsTracked);
