using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Npm;
using Odyssey.NuGet;

namespace Odyssey.OpenCli.Commands.Search;

/// <summary>The <c>ody search</c> parent command; it has no action of its own, so alone it prints help.</summary>
internal static class SearchCommand
{
    public const string Name = "search";

    private static readonly Subcommand NuGet = new()
    {
        Name = NuGetEcosystem.Key,
        Label = SearchNuGetCommandHandler.CommandLabel,
        DefaultRegistry = NuGetEcosystem.DefaultRegistryUrl,
        Description = "Search a NuGet V3 feed for packages matching a query.",
        QueryHelp = "Search terms for the NuGet feed (e.g. 'FluentValidation').",
        RegistryHelp = "V3 Service Index URL of the NuGet feed. Defaults to nuget.org.",
        Run = (invocation, query, registry, take, cancellationToken) => invocation.Services
            .GetRequiredService<SearchNuGetCommandHandler>()
            .RunAsync(query, registry, take, invocation.Context, cancellationToken),
    };

    private static readonly Subcommand Npm = new()
    {
        Name = NpmEcosystem.Key,
        Label = SearchNpmCommandHandler.CommandLabel,
        DefaultRegistry = NpmEcosystem.DefaultRegistryUrl,
        Description = "Search an npm registry for packages matching a query.",
        QueryHelp = "Search terms for the npm registry (e.g. 'lodash').",
        RegistryHelp = "Base URL of the npm registry. Defaults to registry.npmjs.org.",
        Run = (invocation, query, registry, take, cancellationToken) => invocation.Services
            .GetRequiredService<SearchNpmCommandHandler>()
            .RunAsync(query, registry, take, invocation.Context, cancellationToken),
    };

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var command = new Command(Name, "Search a public package registry (NuGet or npm) for packages matching a query.")
        {
            CreateSubcommand(host, NuGet),
            CreateSubcommand(host, Npm),
        };

        return command;
    }

    private static Command CreateSubcommand(CommandHost host, Subcommand subcommand)
    {
        var queryArgument = new Argument<string>("query")
        {
            Description = subcommand.QueryHelp,
        };
        var takeOption = PackageRegistryOptions.Take();
        var registryOption = PackageRegistryOptions.Registry(subcommand.RegistryHelp, subcommand.DefaultRegistry);

        var command = new Command(subcommand.Name, subcommand.Description)
        {
            queryArgument,
            takeOption,
            registryOption,
        };

        host.SetInvocation(command, subcommand.Label, workspace: false, async (invocation, parseResult, cancellationToken) =>
        {
            if (!PackageRegistryOptions.TryGetRequired(parseResult, queryArgument, "a query", out var query, out var problem)
                || !PackageRegistryOptions.TryGetTake(parseResult, takeOption, out var take, out problem))
            {
                return invocation.Context.Fail(subcommand.Label, ExitCodes.InvalidUsage, problem);
            }

            var registry = parseResult.GetValue(registryOption) ?? subcommand.DefaultRegistry;

            return await subcommand.Run(invocation, query, registry, take, cancellationToken).ConfigureAwait(false);
        });

        return command;
    }

    /// <summary>What sets one ecosystem's <c>ody search</c> subcommand apart.</summary>
    private sealed record Subcommand
    {
        public required string Name { get; init; }

        /// <summary>The <c>command</c> value in the JSON envelope and the prefix of usage errors.</summary>
        public required string Label { get; init; }

        public required string DefaultRegistry { get; init; }

        public required string Description { get; init; }

        public required string QueryHelp { get; init; }

        public required string RegistryHelp { get; init; }

        /// <summary>Runs the ecosystem's handler with the query, registry and result count.</summary>
        public required Func<CommandInvocation, string, string, int, CancellationToken, Task<int>> Run { get; init; }
    }
}
