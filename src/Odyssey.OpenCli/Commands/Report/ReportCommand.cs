using System.CommandLine;

namespace Odyssey.OpenCli.Commands.Report;

/// <summary>The <c>ody report</c> parent command; it has no action of its own, so alone it prints help.</summary>
internal static class ReportCommand
{
    public const string Name = "report";

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var command = new Command(Name, "List and show the change reports in the local workspace.")
        {
            ReportListCommand.Create(host),
            ReportShowCommand.Create(host),
        };

        return command;
    }
}
