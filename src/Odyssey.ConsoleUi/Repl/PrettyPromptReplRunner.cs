namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// Builds the interactive REPL: a registry from the command tree, the PrettyPrompt reader, the status bar
/// and the <see cref="ReplSession"/> loop.
/// </summary>
public static class PrettyPromptReplRunner
{
    /// <summary>Runs the REPL until the user exits or input ends, and returns its exit code.</summary>
    public static async Task<int> RunAsync(ReplRunOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Console);
        ArgumentNullException.ThrowIfNull(options.Root);

        var registry = CommandRegistryFactory.Create(options.Root, options.IncludeWorkspaceCommands);
        registry.ArgumentValues = options.ArgumentValues ?? registry.ArgumentValues;
        var prompt = new ReplPrompt(registry, options.Theme);

        await using var input = new StatusBarReplInputSource(
            prompt, options.Console, options.Theme, options.Hints, options.RightLabel);

        var config = new ReplSessionConfig
        {
            Root = options.Root,
            Registry = registry,
            Theme = options.Theme,
            Logger = options.Logger,
            ParserConfiguration = options.ParserConfiguration,
            RenderBanner = options.RenderBanner,
            WorkspaceOption = options.WorkspaceOption,
            ActivityIndicator = options.ActivityIndicator,
            ReportException = options.ReportException,
        };

        var context = new ReplSessionContext(options.Console, options.Error, config, options.State);
        return await ReplSession.RunAsync(input, context, cancellationToken).ConfigureAwait(false);
    }
}
