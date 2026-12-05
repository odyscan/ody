using System.CommandLine;

namespace Odyssey.OpenCli.Commands.Tracking;

/// <summary>
/// The <c>ody untrack</c> subcommand: stops scanning the integrations in scope. They stay in the store.
/// </summary>
internal static class UntrackCommand
{
    public const string Name = "untrack";

    public static Command Create(CommandHost host)
        => TrackingCommandFactory.Create(
            host,
            Name,
            "Stop checking the matching integrations for new versions.",
            tracked: false);
}
