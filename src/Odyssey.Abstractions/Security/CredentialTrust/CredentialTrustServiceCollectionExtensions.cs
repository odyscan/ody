using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Odyssey.Abstractions.Security.CredentialTrust;

public static class CredentialTrustServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers <see cref="CredentialTrustPolicy"/> with an empty allowlist, unless one is already registered.
        /// Empty, because the credential readers are registered even where no credential is resolved, and a permissive
        /// default would fail open there.
        /// </summary>
        public IServiceCollection AddCredentialTrustPolicy()
        {
            ArgumentNullException.ThrowIfNull(services);

            services.TryAddSingleton(CredentialHostAllowlist.Empty);
            services.TryAddSingleton<CredentialTrustPolicy>();
            return services;
        }
    }
}
