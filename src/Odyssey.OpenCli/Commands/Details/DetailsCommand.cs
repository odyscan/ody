using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Npm;
using Odyssey.NuGet;

namespace Odyssey.OpenCli.Commands.Details;

/// <summary>The <c>ody details</c> parent command; it has no action of its own, so alone it prints help.</summary>
internal static class DetailsCommand
{
    public const string Name = "details";

    private static readonly Subcommand NuGet = new()
    {
        Name = NuGetEcosystem.Key,
        Label = DetailsNuGetCommandHandler.CommandLabel,
        DefaultRegistry = NuGetEcosystem.DefaultRegistryUrl,
        Description = "Get full details for one NuGet package.",
        PackageHelp = "Exact NuGet package ID (e.g. 'FluentValidation').",
        RegistryHelp = "V3 Service Index URL of the NuGet feed. Defaults to nuget.org.",
        Run = (invocation, packageId, registry, cancellationToken) => invocation.Services
            .GetRequiredService<DetailsNuGetCommandHandler>()
            .RunAsync(packageId, registry, invocation.Context, cancellationToken),
    };

    private static readonly Subcommand Npm = new()
    {
        Name = NpmEcosystem.Key,
        Label = DetailsNpmCommandHandler.CommandLabel,
        DefaultRegistry = NpmEcosystem.DefaultRegistryUrl,
        Description = "Get full details for one npm package.",
        PackageHelp = "Full npm package name, including any scope (e.g. 'lodash' or '@angular/core').",
        RegistryHelp = "Base URL of the npm registry. Defaults to registry.npmjs.org.",
        Run = (invocation, packageId, registry, cancellationToken) => invocation.Services
            .GetRequiredService<DetailsNpmCommandHandler>()
            .RunAsync(packageId, registry, invocation.Context, cancellationToken),
    };

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var command = new Command(Name, "Get full details for one package from a public registry (NuGet or npm).")
        {
            CreateSubcommand(host, NuGet),
            CreateSubcommand(host, Npm),
        };

        return command;
    }

    private static Command CreateSubcommand(CommandHost host, Subcommand subcommand)
    {
        var packageArgument = new Argument<string>("packageId")
        {
            Description = subcommand.PackageHelp,
        };
        var registryOption = PackageRegistryOptions.Registry(subcommand.RegistryHelp, subcommand.DefaultRegistry);

        var command = new Command(subcommand.Name, subcommand.Description)
        {
            packageArgument,
            registryOption,
        };

        host.SetInvocation(command, subcommand.Label, workspace: false, async (invocation, parseResult, cancellationToken) =>
        {
            if (!PackageRegistryOptions.TryGetRequired(parseResult, packageArgument, "a package id", out var packageId, out var problem))
            {
                return invocation.Context.Fail(subcommand.Label, ExitCodes.InvalidUsage, problem);
            }

            var registry = parseResult.GetValue(registryOption) ?? subcommand.DefaultRegistry;

            return await subcommand.Run(invocation, packageId, registry, cancellationToken).ConfigureAwait(false);
        });

        return command;
    }

    /// <summary>What sets one ecosystem's <c>ody details</c> subcommand apart.</summary>
    private sealed record Subcommand
    {
        public required string Name { get; init; }

        /// <summary>The <c>command</c> value in the JSON envelope and the prefix of usage errors.</summary>
        public required string Label { get; init; }

        public required string DefaultRegistry { get; init; }

        public required string Description { get; init; }

        public required string PackageHelp { get; init; }

        public required string RegistryHelp { get; init; }

        /// <summary>Runs the ecosystem's handler with the package id and registry.</summary>
        public required Func<CommandInvocation, string, string, CancellationToken, Task<int>> Run { get; init; }
    }
}
