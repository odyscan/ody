using System.Text.Json;

namespace Odyssey.Abstractions.Discovery;

/// <summary>The limits every manifest parser holds an untrusted document to.</summary>
/// <remarks>
/// One depth for every document format, since there is no reason for two to differ.
/// </remarks>
public static class ManifestBounds
{
    /// <summary>
    /// Deepest nesting a manifest may reach. Set on every reader explicitly, not left to its default.
    /// </summary>
    public const int MaxDepth = 64;

    /// <summary>The options every JSON manifest discoverer parses with.</summary>
    public static readonly JsonDocumentOptions Json = new() { MaxDepth = MaxDepth };

    /// <summary>
    /// Largest manifest read into memory. Depth stops a few KB of brackets overflowing the stack; this stops
    /// a huge file filling the heap. The largest real lock files are a few megabytes.
    /// </summary>
    public const int MaxBytes = 32 * 1024 * 1024;
}
