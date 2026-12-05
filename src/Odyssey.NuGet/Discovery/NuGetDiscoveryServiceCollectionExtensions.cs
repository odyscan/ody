using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.NuGet.Discovery;

public static class NuGetDiscoveryServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddNuGetDiscovery()
        {
            services.AddOdysseyTelemetry(NuGetTelemetry.Source);
            services.AddEcosystem<NuGetEcosystem>();
            services.AddKeyedSingleton<IProjectFileDiscoverer, SdkProjectFileDiscoverer>(NuGetEcosystem.Key);
            services.AddKeyedSingleton<IProjectFileDiscoverer, PackagesConfigDiscoverer>(NuGetEcosystem.Key);
            services.AddKeyedSingleton<IProjectFileDiscoverer, DirectoryPackagesPropsDiscoverer>(NuGetEcosystem.Key);
            services.AddKeyedSingleton<IProjectFileDiscoverer, DotnetToolsManifestDiscoverer>(NuGetEcosystem.Key);
            services.AddKeyedSingleton<IProjectFileDiscoverer, PackagesLockDiscoverer>(NuGetEcosystem.Key);
            services.AddKeyedSingleton<IProjectFileDiscoverer, TargetFrameworkMonikerContextDiscoverer>(NuGetEcosystem.Key);
            services.AddSingleton<IEcosystemDiscoverer, NuGetEcosystemDiscoverer>();
            services.TryAddSingleton<IFileSystem, RealFileSystem>();
            services.TryAddSingleton<NuGetConfigReader>();
            services.AddCredentialTrustPolicy();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IFeedCredentialReader, NuGetCredentialReader>());

            return services;
        }
    }
}
