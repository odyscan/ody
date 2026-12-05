using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Commands.Search;

internal sealed class SearchNuGetCommandHandler(
    ILogger<SearchNuGetCommandHandler> logger,
    INuGetServiceIndex serviceIndex)
{
    /// <summary>The <c>command</c> value in the JSON envelope.</summary>
    public const string CommandLabel = "search nuget";

    public async Task<int> RunAsync(
        string query,
        string registry,
        int take,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var reach = await new CommandStep(logger, context, CommandLabel)
            .TryReachAsync(
                registry,
                query,
                async token =>
                {
                    var client = await serviceIndex.GetSearchClientAsync(
                        registry, AuthCredential.None, token).ConfigureAwait(false);
                    return await client.SearchAsync(query, skip: 0, take, token).ConfigureAwait(false);
                },
                cancellationToken)
            .ConfigureAwait(false);

        if (reach.Failed(out var exitCode))
        {
            return exitCode;
        }

        var results = reach.Value;

        if (context.Format == OutputFormat.Json)
        {
            SearchNuGetJsonWriter.Write(context.Out, query, registry, results, context.Pretty);
        }
        else
        {
            SearchNuGetTextWriter.Write(context, query, registry, results);
        }

        return ExitCodes.Success;
    }
}
