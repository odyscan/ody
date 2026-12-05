namespace Odyssey.NuGet.Scanner;

/// <summary>The feed answered but lacks the resource asked for, such as a mirror with no search.</summary>
/// <remarks>
/// It tells a feed's gap from our own <see cref="InvalidOperationException"/> bugs; callers that catch the base
/// type keep working.
/// </remarks>
public sealed class NuGetFeedCapabilityException(string message) : InvalidOperationException(message);
