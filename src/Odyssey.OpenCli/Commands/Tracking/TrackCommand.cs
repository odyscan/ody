using System.CommandLine;

namespace Odyssey.OpenCli.Commands.Tracking;

/// <summary>The <c>ody track</c> subcommand: resumes scanning the integrations in scope.</summary>
internal static class TrackCommand
{
    public const string Name = "track";

    public static Command Create(CommandHost host)
        => TrackingCommandFactory.Create(
            host,
            Name,
            "Start checking the matching integrations for new versions again.",
            tracked: true);
}
