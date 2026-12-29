using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.OpenCli.Store;

internal static class StoreServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the workspace, <see cref="ILocalStore"/> and the advisory, change report, transitive package
        /// and version stores as singletons over one connection to <paramref name="repositoryRoot"/>'s database,
        /// and <see cref="IScanStore"/> as scoped, matching the scope <c>ScanCommandHandler</c> builds per integration.
        /// </summary>
        public IServiceCollection AddOpenCliStore(string repositoryRoot, Action? onReset = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

            services.AddSingleton(new OdysseyWorkspace(repositoryRoot));
            services.AddSingleton(provider => new SqliteWorkspaceConnection(
                provider.GetRequiredService<OdysseyWorkspace>())
            {
                OnReset = onReset ?? (static () => { }),
            });
            services.AddSingleton<ILocalStore>(provider =>
                new SqliteLocalStore(provider.GetRequiredService<SqliteWorkspaceConnection>()));
            services.AddSingleton<AdvisoryStore>();
            services.AddSingleton<ChangeReportStore>();
            services.AddSingleton<TransitivePackageStore>();
            services.AddSingleton<IntegrationVersionStore>();
            services.AddSingleton<MigrationGuideStore>();
            services.AddSingleton<PublicApiStore>();
            services.AddSingleton<ISavedAnswerStore, SavedAnswerStore>();
            services.AddSingleton<FeedCredentialResolver>();
            services.AddSingleton(provider => new AmbientGitHubTokenReader(
                provider.GetRequiredService<ILogger<AmbientGitHubTokenReader>>(),
                scannedRepository: RepositoryTrustRoot.Resolve(repositoryRoot)));
            services.AddScoped<IScanStore, LocalScanStore>();
            return services;
        }
    }
}
