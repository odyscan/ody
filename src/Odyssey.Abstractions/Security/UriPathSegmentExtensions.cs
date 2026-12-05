using System.Diagnostics;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Security;

/// <summary>
/// Turns an untrusted identifier into one inert URL path segment. Every engine that builds a URL from a
/// scanned identifier uses this, so no copy of the rule can fall out of date.
/// </summary>
public static class UriPathSegmentExtensions
{
    extension(string value)
    {
        /// <summary>
        /// Percent-encodes the value into exactly one path segment, or returns <c>false</c>, so one hostile entry skips
        /// a package instead of failing the source. Everything outside the RFC 3986 unreserved set is escaped,
        /// including <c>! * ' ( )</c>. <c>.</c> and <c>..</c> are refused, not encoded: <see cref="Uri"/> decodes
        /// <c>%2E%2E</c> back to <c>..</c> and climbs a directory.
        /// </summary>
        public bool TryToUrlPathSegment(out string segment)
        {
            if (!value.IsUsableAsUrlPathSegment)
            {
                segment = string.Empty;
                return false;
            }

            segment = Uri.EscapeDataString(value);
            return true;
        }

        /// <summary>
        /// Percent-encodes each <c>/</c>-separated part of a path, keeping the slashes, for a file path or a
        /// ref such as <c>release/1.0</c>. A part like <c>%2e%2e</c> or <c>?</c> still cannot escape.
        /// </summary>
        /// <exception cref="ArgumentException">A part is <c>.</c> or <c>..</c>.</exception>
        public string ToUrlPath()
        {
            ArgumentNullException.ThrowIfNull(value);

            if (!value.IsUsableAsUrlPath)
            {
                throw new ArgumentException(UnusableSegmentMessage(value), nameof(value));
            }

            return EncodePath(value);
        }

        /// <summary>The form of <see cref="ToUrlPath"/> that returns <c>false</c> instead of throwing.</summary>
        public bool TryToUrlPath(out string path)
        {
            if (!value.IsUsableAsUrlPath)
            {
                path = string.Empty;
                return false;
            }

            path = EncodePath(value);
            return true;
        }

        /// <summary>Whether every <c>/</c>-separated part can be made an inert segment.</summary>
        public bool IsUsableAsUrlPath
        {
            get
            {
                if (value is null)
                    return false;

                foreach (var component in value.Split('/'))
                {
                    if (!component.IsUsableAsUrlPathSegment)
                        return false;
                }

                return true;
            }
        }

        /// <summary>
        /// Whether <paramref name="value"/> can be made an inert segment: false only for <c>null</c>,
        /// <c>.</c> and <c>..</c>. Names that just contain dots, such as <c>a..b</c>, pass. A refusal is
        /// recorded here, so every caller is counted.
        /// </summary>
        public bool IsUsableAsUrlPathSegment
        {
            get
            {
                if (value is null or "." or "..")
                {
                    RecordRejection();
                    return false;
                }

                return true;
            }
        }
    }

    /// <summary>The message for a refused identifier. Log this rather than writing your own.</summary>
    public static string UnusableSegmentMessage(string? value) =>
        $"'{value}' has a '.' or '..' part, so it cannot be used safely in a URL path.";

    private static void RecordRejection()
    {
        OdysseyMetrics.UnsafeIdentifierRejections.Add(1);
        Activity.Current?.SetTag("odyssey.identifier.rejected", true);
    }

    private static string EncodePath(string value) =>
        string.Join('/', value.Split('/').Select(Uri.EscapeDataString));
}
