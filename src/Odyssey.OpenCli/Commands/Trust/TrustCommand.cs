using System.CommandLine;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Trust;

/// <summary>The <c>ody trust</c> parent command, with <c>add</c>, <c>list</c> and <c>remove</c>.</summary>
/// <remarks>
/// It manages host names only. Odyssey never stores a credential: they come from the developer's own
/// <c>.npmrc</c> / <c>nuget.config</c>, read fresh on every scan.
/// </remarks>
internal static class TrustCommand
{
    public const string Name = "trust";

    public const string AddLabel = "trust add";

    public const string ListLabel = "trust list";

    public const string RemoveLabel = "trust remove";

    private const string HostDescription =
        "A host allowed to receive registry credentials set in a scanned repository, as "
        + "[http://]host[:port]. A bare host allows every port; host:port allows only that port. "
        + "Only the http:// form allows sending a credential unencrypted.";

    /// <summary>
    /// The <c>trust</c> command, which keeps its hosts in <c>.ody/trusted-hosts</c> under
    /// <paramref name="homeDirectory"/>; <see langword="null"/> means the user's home. Tests pass their own.
    /// </summary>
    public static Command Create(CommandHost host, string? homeDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(host);

        return new Command(
            Name,
            $"Manage the hosts allowed to receive registry credentials ({CredentialHostAllowlistSource.TrustedHostsFileName}).")
        {
            CreateHostCommand(
                "add",
                AddLabel,
                "Allow a host to receive registry credentials.",
                host,
                homeDirectory,
                handler => handler.Add),
            CreateList(host, homeDirectory),
            CreateHostCommand(
                "remove",
                RemoveLabel,
                "Stop allowing a host to receive registry credentials.",
                host,
                homeDirectory,
                handler => handler.Remove),
        };
    }

    private static Command CreateHostCommand(
        string name,
        string label,
        string description,
        CommandHost host,
        string? homeDirectory,
        Func<TrustCommandHandler, Func<string, OutputContext, int>> select)
    {
        var hostArgument = new Argument<string>("host") { Description = HostDescription };
        var command = new Command(name, description) { hostArgument };

        host.SetInvocation(command, label, workspace: false, (invocation, parseResult, _) => Task.FromResult(
            select(Handler(homeDirectory))(parseResult.GetValue(hostArgument) ?? string.Empty, invocation.Context)));

        return command;
    }

    private static Command CreateList(CommandHost host, string? homeDirectory)
    {
        var command = new Command(
            "list",
            $"Show the trusted hosts a scan would see, from the file and {CredentialHostAllowlistSource.EnvironmentVariableName}.");

        host.SetInvocation(command, ListLabel, workspace: false, (invocation, _, _) => Task.FromResult(
            Handler(homeDirectory).List(invocation.Context)));

        return command;
    }

    private static TrustCommandHandler Handler(string? homeDirectory) =>
        new(new TrustedHostsFile(NullLogger.Instance, homeDirectory));
}
