using Odyssey.Abstractions.Security;

namespace Odyssey.NuGet;

/// <summary>
/// Turns a NuGet package id into the one path segment the V3 registration and flat-container endpoints
/// expect. Adds only the lowercasing to <see cref="UriPathSegmentExtensions"/>.
/// </summary>
public static class NuGetPackageIdExtensions
{
    extension(string packageId)
    {
        /// <summary>
        /// Lowercases the id, since NuGet 404s a mixed-case one, then percent-encodes it to one path segment.
        /// Lowercasing comes first so the escapes keep their uppercase hex digits. False for <c>null</c>,
        /// <c>.</c> and <c>..</c>, which cannot be made safe.
        /// </summary>
        public bool TryToRegistrationPathSegment(out string segment)
        {
            if (packageId is null)
            {
                segment = string.Empty;
                return false;
            }

            return packageId.ToLowerInvariant().TryToUrlPathSegment(out segment);
        }
    }
}
