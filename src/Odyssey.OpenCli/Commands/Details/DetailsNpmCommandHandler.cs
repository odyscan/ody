using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Commands.Details;

/// <summary>Runs <c>ody details npm</c>; exits <see cref="ExitCodes.NotFound"/> when the package is missing.</summary>
internal sealed class DetailsNpmCommandHandler(
    ILogger<DetailsNpmCommandHandler> logger,
    INpmSearchClient searchClient)
{
    /// <summary>The <c>command</c> value in the JSON envelope.</summary>
    public const string CommandLabel = "details npm";

    public async Task<int> RunAsync(
        string packageId,
        string registry,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var steps = new CommandStep(logger, context, CommandLabel);
        var reach = await steps
            .TryReachAsync(
                registry,
                packageId,
                token => searchClient.GetPackageDetailsAsync(
                    packageId, registry, AuthCredential.None, token),
                cancellationToken)
            .ConfigureAwait(false);

        if (reach.Failed(out var exitCode))
        {
            return exitCode;
        }

        var details = reach.Value;

        if (context.Format == OutputFormat.Json)
        {
            DetailsNpmJsonWriter.Write(context.Out, packageId, registry, details, context.Pretty);
            return details is null ? ExitCodes.NotFound : ExitCodes.Success;
        }

        if (details is null)
        {
            return steps.Fail(ExitCodes.NotFound, $"package '{packageId}' not found on {registry}.");
        }

        DetailsNpmTextWriter.Write(context, packageId, registry, details);
        return ExitCodes.Success;
    }
}
