using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Odyssey.Abstractions;

public static class EcosystemServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers <typeparamref name="TEcosystem"/>'s facts and the <see cref="Ecosystems"/> that reads them.
        /// An engine's discovery and scanner setup may both call it.
        /// </summary>
        public IServiceCollection AddEcosystem<TEcosystem>() where TEcosystem : class, IEcosystem
        {
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IEcosystem, TEcosystem>());
            services.TryAddSingleton<Ecosystems>();
            return services;
        }
    }
}
