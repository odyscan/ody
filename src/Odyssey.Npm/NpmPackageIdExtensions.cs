using Odyssey.Abstractions.Security;

namespace Odyssey.Npm;

/// <summary>
/// Rules on an npm package id. Its registry path segment adds only the scope marker to
/// <see cref="UriPathSegmentExtensions"/>.
/// </summary>
public static class NpmPackageIdExtensions
{
    private const string EncodedAt = "%40";

    extension(string packageId)
    {
        /// <summary>
        /// Percent-encodes the id to one registry path segment and restores a leading <c>@</c>:
        /// <c>@angular/core</c> → <c>@angular%2Fcore</c>. An inner <c>@</c> stays encoded, since it would
        /// smuggle in a version. False for <c>null</c>, <c>.</c> and <c>..</c>, which cannot be made inert.
        /// </summary>
        public bool TryToNpmRegistryPathSegment(out string segment)
        {
            if (!packageId.TryToUrlPathSegment(out var escaped))
            {
                segment = string.Empty;
                return false;
            }

            segment = escaped.StartsWith(EncodedAt, StringComparison.Ordinal)
                ? $"@{escaped[EncodedAt.Length..]}"
                : escaped;
            return true;
        }

        /// <summary><c>angular</c> for <c>@angular/core</c>; null for <c>lodash</c>.</summary>
        internal string? NpmScope()
        {
            if (!packageId.StartsWith('@'))
                return null;

            var slash = packageId.IndexOf('/');
            return slash > 1 ? packageId[1..slash] : null;
        }
    }
}
