using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>URL-level screening on top of <see cref="IPublicAddressGuard.ScreenAsync"/>.</summary>
public static class PublicAddressGuardExtensions
{
    extension(IPublicAddressGuard guard)
    {
        /// <summary>
        /// What screening concludes about <paramref name="url"/>'s host; a non-http(s) URL is blocked. Unlike
        /// <see cref="IPublicAddressGuard.SurvivesScreeningAsync"/>, it keeps a failed lookup apart.
        /// </summary>
        public async ValueTask<AddressScreeningOutcome> ScreenUrlAsync(
            string url, ScreeningLevel level, CancellationToken cancellationToken)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsHttpOrHttps())
                return AddressScreeningOutcome.Blocked;

            var verdict = await guard.ScreenAsync(uri.IdnHost, level, cancellationToken);
            return verdict.Outcome;
        }
    }
}
