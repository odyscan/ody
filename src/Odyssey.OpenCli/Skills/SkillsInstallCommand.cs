using System.CommandLine;
using Microsoft.Extensions.Logging;
using Odyssey.OpenCli.Commands;

namespace Odyssey.OpenCli.Skills;

/// <summary>
/// <c>ody skills install</c>: writes the bundled agent skills into the repository's <c>.agents/skills/</c>.
/// </summary>
internal static class SkillsInstallCommand
{
    public const string Name = "install";

    /// <summary>The command name in error messages and the JSON envelope.</summary>
    public const string CommandLabel = "skills install";

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var forceOption = new Option<bool>("--force")
        {
            Description = "Overwrite an existing SKILL.md. By default an existing skill is kept.",
        };

        var command = new Command(Name, "Install the bundled Odyssey agent skills into this repository's .agents/skills/ directory.")
        {
            forceOption,
        };

        host.SetInvocation(command, CommandLabel, workspace: true, async (invocation, parseResult, cancellationToken) =>
        {
            var force = parseResult.GetValue(forceOption);

            var skillsRoot = Path.Combine(invocation.RepositoryRoot, ".agents", "skills");
            using var loggerFactory = host.CreateLoggerFactory(parseResult);
            var handler = new SkillsInstallCommandHandler(loggerFactory.CreateLogger<SkillsInstallCommandHandler>());
            return await handler
                .RunAsync(skillsRoot, force, invocation.Context, cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }
}
