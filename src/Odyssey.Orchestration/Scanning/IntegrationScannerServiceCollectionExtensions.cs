using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm.Scanner;
using Odyssey.NuGet.Scanner;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Orchestration.ReleasePages;
using Odyssey.Orchestration.Scanning.Probers;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Orchestration.Scanning;

public static class IntegrationScannerServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>Adds the scanner, the scan pipeline, the NuGet and npm scanners and the GitHub enrichers.</summary>
        public IServiceCollection AddIntegrationScanner()
        {
            services.AddOdysseyTelemetry(OrchestrationTelemetry.Source, OrchestrationTelemetry.Meter);
            services.TryAddSingleton(TimeProvider.System);
            services.AddHttpClient(GitHubReleasesEnricher.HttpClientName, client =>
            {
                client.BaseAddress = new Uri("https://api.github.com/");
                client.DefaultRequestHeaders.Add("User-Agent", "Odyssey-IntegrationScanner");
                client.Timeout = TimeSpan.FromSeconds(30);
            }).AddCredentialSafeRedirects(HostNamedBy.Operator);

            services.AddHttpClient(GitHubChangelogEnricher.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
            }).AddCredentialSafeRedirects(HostNamedBy.Tenant);

            services.AddHttpClient(ReleasePageReader.HttpClientName, client =>
            {
                client.DefaultRequestHeaders.Add("User-Agent", "Odyssey-IntegrationScanner");
                client.Timeout = TimeSpan.FromSeconds(30);
            })
                .AddCredentialSafeRedirects(
                    HostNamedBy.Feed,
                    automaticDecompression: DecompressionMethods.All,
                    maxResponseBytes: ReleasePageReader.MaxPageBytes)
                .AddHttpMessageHandler(() => new ReleasePageHopGuard());

            services.AddEnrichmentProber();

            services.AddNuGetScanner();
            services.AddNpmScanner();
            services.AddKeyedSingleton<IVersionEnricher, GitHubChangelogEnricher>(ScanSourceType.Changelog);
            services.AddSingleton<ReleasePageReader>();
            services.AddSingleton<ILinkedNotesReader, LinkedNotesReader>();
            services.AddSingleton<GitHubReleasesEnricher>();
            services.AddKeyedSingleton<IVersionEnricher>(
                ScanSourceType.GitHubReleases, (sp, _) => sp.GetRequiredService<GitHubReleasesEnricher>());
            services.AddKeyedSingleton<IPackageChangelogLocator, NpmPackageChangelogLocator>(ScanSourceType.Npm);

            services.AddSingleton<VersionSourceFactory>();

            services.TryAddSingleton<ISavedAnswerStore, NoSavedAnswerStore>();
            services.AddSingleton<IIntegrationScanner, IntegrationScannerService>();
            services.AddSingleton<IPrereleaseNotesReader, PrereleaseNotesReader>();
            services.AddSingleton<ICompareLinkFinder, CompareLinkFinder>();

            services.AddScanPipeline();

            return services;
        }

        /// <summary>
        /// Adds the scan pipeline and its steps. The host supplies the scanner, the store, the report writer
        /// and any seams the steps run.
        /// </summary>
        internal IServiceCollection AddScanPipeline()
        {
            services.AddScoped<ScanPlanner>();
            services.AddScoped<TransitionRecorder>();
            services.AddScoped<RunVersionCatchUp>();
            services.AddScoped<ScanConcluder>();
            services.AddScoped<ScanOutcomeRecorder>();
            services.AddScoped<ScanPipeline>();

            return services;
        }
    }
}
