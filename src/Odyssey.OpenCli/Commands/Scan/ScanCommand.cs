using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// The <c>ody scan</c> subcommand (alias <c>check</c>): polls each tracked integration's feed for new versions
/// and writes one change report per upgrade into the workspace database.
/// </summary>
internal static class ScanCommand
{
    public const string Name = "scan";

    public const string Alias = "check";

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var noEnrichmentOption = new Option<bool>("--no-enrichment")
        {
            Description = "Skip the security advisory checks, and do not look online for missing release-note sources, "
                + "migration guides, compare links or public API changes. Off by default. "
                + "Release-note sources found earlier are still used.",
        };

        var allowCredentialHostOption = new Option<string[]>("--allow-credential-host")
        {
            Description = "Allow a host to receive registry credentials set in the scanned repository, "
                + "as [http://]host[:port]. A bare host allows every port; host:port allows only that port. "
                + $"Only the http:// form allows sending a credential unencrypted. Repeatable. Merged with "
                + $"{CredentialHostAllowlistSource.EnvironmentVariableName} and "
                + $"~/{CredentialHostAllowlistSource.UserConfigFolderName}/"
                + $"{CredentialHostAllowlistSource.TrustedHostsFileName}.",
            AllowMultipleArgumentsPerToken = true,
        };

        var filterOptions = DiscoveryFilterOptions.Create(
            "Only scan these ecosystems (e.g. nuget, npm). Repeatable. Omit to scan all tracked integrations.",
            "Only scan integrations whose identifier matches a glob (* and ?, any case), e.g. \"Microsoft.*\".");

        var command = new Command(Name, "Check the tracked NuGet and npm dependencies for new versions and write change reports. "
            + $"Set {AmbientGitHubToken.VariableSummary}, or sign in with gh, to read GitHub release notes "
            + $"past the limit of {AmbientGitHubToken.AnonymousHourlyLimit} requests an hour without a token.")
        {
            noEnrichmentOption,
            allowCredentialHostOption,
            filterOptions.Ecosystem,
            filterOptions.Identifier,
        };
        command.Aliases.Add(Alias);

        host.SetInvocation(
            command,
            Name,
            workspace: true,
            async (invocation, parseResult, cancellationToken) =>
            {
                var noEnrichment = parseResult.GetValue(noEnrichmentOption);

                var handler = invocation.Services.GetRequiredService<ScanCommandHandler>();
                return await handler
                    .RunAsync(noEnrichment, invocation.Filter, invocation.Context, cancellationToken)
                    .ConfigureAwait(false);
            },
            filterOptions,
            credentialHosts: parseResult => parseResult.GetValue(allowCredentialHostOption));

        return command;
    }
}
