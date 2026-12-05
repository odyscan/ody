using Microsoft.Extensions.DependencyInjection;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.OpenCli.Commands.Details;
using Odyssey.OpenCli.Commands.Discover;
using Odyssey.OpenCli.Commands.Handoff;
using Odyssey.OpenCli.Commands.Manage;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Commands.Search;
using Odyssey.OpenCli.Commands.Tracking;
using Spectre.Console;

namespace Odyssey.OpenCli.Commands;

/// <summary>
/// Registers <c>ody</c> command handlers in two groups, so a command without a workspace wires only the
/// registry handlers.
/// </summary>
internal static class CommandsServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>Registers the handlers that need a workspace; call <c>AddOpenCliStore</c> too.</summary>
        public IServiceCollection AddOpenCliWorkspaceCommands()
        {
            ArgumentNullException.ThrowIfNull(services);

            services.AddSingleton<FeedResolverFactory>();
            services.AddSingleton<DiscoveryPersistence>();
            services.AddSingleton<DiscoverCommandHandler>();
            services.AddSingleton<ITrackingReviewPrompt>(_ => new SpectreTrackingReviewPrompt(AnsiConsole.Console));
            services.AddSingleton<TrackingReviewPresenter>();
            services.AddSingleton<ManageCommandHandler>();
            services.AddSingleton<EnrichmentSourceBackfill>();
            services.AddSingleton<ReportPruner>();
            services.AddSingleton<TransitiveReportPass>();
            services.AddSingleton<TrackedIntegrationScan>();
            services.AddSingleton<ScanCommandHandler>();
            services.AddSingleton<TrackingCommandHandler>();
            services.AddSingleton<ReportListCommandHandler>();
            services.AddSingleton<ReportShowCommandHandler>();
            services.AddSingleton<HandoffCommandHandler>();

            return services;
        }

        /// <summary>Registers the search and details handlers, which need no workspace.</summary>
        public IServiceCollection AddOpenCliRegistryCommands()
        {
            ArgumentNullException.ThrowIfNull(services);

            services.AddSingleton<SearchNuGetCommandHandler>();
            services.AddSingleton<SearchNpmCommandHandler>();
            services.AddSingleton<DetailsNuGetCommandHandler>();
            services.AddSingleton<DetailsNpmCommandHandler>();

            return services;
        }
    }
}
