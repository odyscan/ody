using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Commands.Details;

/// <summary>Runs <c>ody details nuget</c>; exits <see cref="ExitCodes.NotFound"/> for a missing package.</summary>
internal sealed class DetailsNuGetCommandHandler(
    ILogger<DetailsNuGetCommandHandler> logger,
    INuGetServiceIndex serviceIndex)
{
    /// <summary>The <c>command</c> value in the JSON envelope.</summary>
    public const string CommandLabel = "details nuget";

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
                async token =>
                {
                    var client = await serviceIndex.GetMetadataClientAsync(
                        registry, AuthCredential.None, token).ConfigureAwait(false);
                    return await client.GetPackageDetailsAsync(packageId, token).ConfigureAwait(false);
                },
                cancellationToken)
            .ConfigureAwait(false);

        if (reach.Failed(out var exitCode))
        {
            return exitCode;
        }

        var details = reach.Value;

        if (context.Format == OutputFormat.Json)
        {
            DetailsNuGetJsonWriter.Write(context.Out, packageId, registry, details, context.Pretty);
            return details is null ? ExitCodes.NotFound : ExitCodes.Success;
        }

        if (details is null)
        {
            return steps.Fail(ExitCodes.NotFound, $"package '{packageId}' not found on {registry}.");
        }

        DetailsNuGetTextWriter.Write(context, packageId, registry, details);
        return ExitCodes.Success;
    }
}
