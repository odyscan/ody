using System.CommandLine;
using Odyssey.OpenCli.Commands;

namespace Odyssey.OpenCli.Skills;

/// <summary>The <c>ody skills</c> group. With no subcommand it prints help.</summary>
internal static class SkillsCommand
{
    public const string Name = "skills";

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        return new Command(Name, "Manage the bundled Odyssey agent skills.")
        {
            SkillsInstallCommand.Create(host),
        };
    }
}
