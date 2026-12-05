using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Commands.Search;

internal sealed class SearchNpmCommandHandler(
    ILogger<SearchNpmCommandHandler> logger,
    INpmSearchClient searchClient)
{
    /// <summary>The <c>command</c> value in the JSON envelope.</summary>
    public const string CommandLabel = "search npm";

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
                token => searchClient.SearchAsync(registry, query, take, AuthCredential.None, token),
                cancellationToken)
            .ConfigureAwait(false);

        if (reach.Failed(out var exitCode))
        {
            return exitCode;
        }

        var results = reach.Value;

        if (context.Format == OutputFormat.Json)
        {
            SearchNpmJsonWriter.Write(context.Out, query, registry, results, context.Pretty);
        }
        else
        {
            SearchNpmTextWriter.Write(context, query, registry, results);
        }

        return ExitCodes.Success;
    }
}
