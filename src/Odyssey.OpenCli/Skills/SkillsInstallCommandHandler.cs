using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Skills;

/// <summary>Runs <c>ody skills install</c> and prints a line per skill, as text or JSON.</summary>
/// <remarks>A pure file operation, so it builds no service provider.</remarks>
internal sealed class SkillsInstallCommandHandler(ILogger<SkillsInstallCommandHandler> logger)
{
    public Task<int> RunAsync(
        string skillsRoot,
        bool force,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var skills = BundledSkillCatalog.Load();
        IReadOnlyList<SkillInstallOutcome> outcomes;
        try
        {
            outcomes = SkillsInstaller.Install(skillsRoot, skills, force);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogInformation(ex, "Could not install the skills into {SkillsRoot}.", skillsRoot);
            return Task.FromResult(context.Fail(
                SkillsInstallCommand.CommandLabel,
                ExitCodes.IoError,
                $"failed to install skills into '{skillsRoot}': {ex.Message}"));
        }

        if (context.Format == OutputFormat.Json)
        {
            WriteJson(context.Out, skillsRoot, outcomes, context.Pretty);
        }
        else
        {
            WriteText(context.Out, skillsRoot, outcomes);
        }

        return Task.FromResult(ExitCodes.Success);
    }

    private static void WriteJson(
        TextWriter output,
        string skillsRoot,
        IReadOnlyList<SkillInstallOutcome> outcomes,
        bool pretty)
    {
        var array = new JsonArray();
        foreach (var outcome in outcomes)
        {
            array.Add(new JsonObject
            {
                ["name"] = outcome.SkillName,
                ["path"] = outcome.TargetPath,
                ["action"] = outcome.Action.ToString().ToLowerInvariant(),
            });
        }

        var document = new JsonObject
        {
            ["command"] = SkillsInstallCommand.CommandLabel,
            ["skillsRoot"] = skillsRoot,
            ["skills"] = array,
        };

        output.WriteLine(document.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
    }

    private static void WriteText(TextWriter output, string skillsRoot, IReadOnlyList<SkillInstallOutcome> outcomes)
    {
        output.WriteLine($"Installed Odyssey skills into {skillsRoot}");
        foreach (var outcome in outcomes)
        {
            var action = outcome.Action.ToString().ToLowerInvariant();
            var hint = outcome.Action == SkillInstallAction.Skipped
                ? " (use --force to overwrite)"
                : string.Empty;
            output.WriteLine($"  {outcome.SkillName,-14} {action}{hint}");
        }
    }
}
