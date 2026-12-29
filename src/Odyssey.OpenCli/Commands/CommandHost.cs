using System.CommandLine;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.ConsoleUi.Logging;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Commands.Discover;
using Odyssey.OpenCli.Logging;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Commands;

/// <summary>
/// Turns a parsed <c>ody</c> command line into a ready <see cref="CommandInvocation"/>: resolves <c>--path</c>,
/// builds the discovery filter, reads the global flags and picks the service provider.
/// </summary>
internal sealed class CommandHost
{
    private readonly GlobalOptions _globalOptions = new();
    private readonly bool _interactive;
    private readonly bool _noColor;
    private readonly bool _stdoutIsTerminal;
    private readonly string _userLogDirectory;
    private readonly Func<string?> _shellWorkspace;

    /// <param name="userLogDirectory">Where a run outside a workspace writes its log.</param>
    /// <param name="shellWorkspace">The workspace the REPL adds to a line with no <c>--path</c>; null outside the REPL.</param>
    /// <param name="verbose">Makes <c>--verbose</c> the default: <c>ody --verbose</c> reaches each REPL line.</param>
    /// <param name="interactive">The REPL's tree: every command may use colour and prompt.</param>
    /// <param name="stdoutIsTerminal">Stdout is a terminal that takes ANSI codes, so text output may be colored.</param>
    /// <param name="noColor">Turns color off for every command: from <c>NO_COLOR</c> or a bare <c>ody --no-color</c>.</param>
    public CommandHost(
        string userLogDirectory,
        Func<string?> shellWorkspace,
        bool verbose = false,
        bool interactive = false,
        bool stdoutIsTerminal = false,
        bool noColor = false)
    {
        _userLogDirectory = userLogDirectory;
        _interactive = interactive;
        _stdoutIsTerminal = stdoutIsTerminal;
        _noColor = noColor;
        _shellWorkspace = shellWorkspace;
        if (verbose)
        {
            _globalOptions.Verbose.DefaultValueFactory = _ => true;
        }
    }

    /// <summary>
    /// Adds the global flags to <paramref name="root"/>; being recursive, all commands get them. The JSON flags
    /// carry <see cref="JsonAwareParseErrorAction"/>, the one hook that runs before a parse error is printed.
    /// </summary>
    public void AddGlobalOptions(RootCommand root)
    {
        ArgumentNullException.ThrowIfNull(root);

        var parseErrorAction = new JsonAwareParseErrorAction(this);
        _globalOptions.Json.Action = parseErrorAction;
        _globalOptions.JsonPretty.Action = parseErrorAction;

        root.Options.Add(_globalOptions.Json);
        root.Options.Add(_globalOptions.JsonPretty);
        root.Options.Add(_globalOptions.NoColor);
        root.Options.Add(_globalOptions.Verbose);
    }

    public OutputFormat Format(ParseResult parseResult)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        return parseResult.GetValue(_globalOptions.Json) || parseResult.GetValue(_globalOptions.JsonPretty)
            ? OutputFormat.Json
            : OutputFormat.Text;
    }

    public bool Pretty(ParseResult parseResult)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        return parseResult.GetValue(_globalOptions.JsonPretty);
    }

    public bool NoColor(ParseResult parseResult)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        return _noColor || parseResult.GetValue(_globalOptions.NoColor);
    }

    public bool Verbose(ParseResult parseResult)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        return parseResult.GetValue(_globalOptions.Verbose);
    }

    /// <summary>
    /// Sets <paramref name="command"/>'s action. A workspace command gets a <c>--path</c> option and the full
    /// provider; any other gets the engines-only provider. <paramref name="label"/> is the words a user types to
    /// reach the command, e.g. <c>report list</c>, and prefixes its usage errors. <paramref name="credentialHosts"/>
    /// reads the hosts approved on the command line to receive registry credentials.
    /// </summary>
    public void SetInvocation(
        Command command,
        string label,
        bool workspace,
        Func<CommandInvocation, ParseResult, CancellationToken, Task<int>> run,
        DiscoveryFilterOptions? filterOptions = null,
        Func<ParseResult, IReadOnlyList<string>?>? credentialHosts = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrEmpty(label);
        ArgumentNullException.ThrowIfNull(run);

        WorkspaceOption? pathOption = null;
        if (workspace)
        {
            pathOption = new WorkspaceOption();
            command.Options.Insert(0, pathOption);
        }

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var context = WithWorkspacePath(CreateContext(parseResult), pathOption is null ? null : parseResult.GetValue(pathOption));
            var repositoryRoot = string.Empty;
            var log = new RunLog(
                () => RunLogFolder.For(repositoryRoot, _userLogDirectory),
                $"{OutputContext.RootCommand} {label}",
                Verbose(parseResult),
                context.Error,
                TimeProvider.System);
            try
            {
                var filter = DiscoveryFilter.None;
                string problem;

                if (pathOption is not null)
                {
                    using var loggerFactory = LoggerFactory.Create(logging => logging.AddOpenCliLog(log));
                    if (!WorkspacePathResolver.TryResolve(
                            label, parseResult.GetValue(pathOption),
                            loggerFactory.CreateLogger(typeof(WorkspacePathResolver)), out repositoryRoot, out problem))
                    {
                        return context.Fail(label, ExitCodes.InvalidUsage, problem);
                    }
                }

                if (filterOptions is not null && !filterOptions.TryBuildFilter(parseResult, out filter, out problem))
                {
                    return context.Fail(label, ExitCodes.InvalidUsage, problem);
                }

                await using var invocation = new CommandInvocation(
                    repositoryRoot,
                    filter,
                    context,
                    log,
                    () => workspace
                        ? OpenCliHostFactory.Build(
                            repositoryRoot, log, credentialHosts?.Invoke(parseResult), () => WriteStoreReset(context, label))
                        : OpenCliHostFactory.BuildEngines(log));
                return await run(invocation, parseResult, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                WriteClosingLine(log, context.Error);
            }
        });
    }

    private static void WriteStoreReset(OutputContext context, string label)
    {
        var scan = context.QuotedStderrSuggestion("scan");
        var refill = label == DiscoverCommand.Name
            ? $"run {scan} next"
            : $"run {context.QuotedStderrSuggestion("discover")}, then {scan}";
        context.Error.WriteLine(
            $"{context.StderrInvocation(label)}: emptied the workspace database, because this version of ody uses another "
            + $"format. Untracked packages stay untracked. To fill it again, {refill}.");
    }

    /// <summary>
    /// Runs after the services are disposed, so the count holds every line the run logged, and also when the
    /// command throws or fails early.
    /// </summary>
    private static void WriteClosingLine(RunLog log, TextWriter error)
    {
        log.Dispose();
        if (log.ClosingLine() is { Length: > 0 } line)
        {
            error.WriteLine(line);
        }
    }

    /// <summary>Each stream is colored on its own: stdout when it is a terminal, stderr when it is a status line.</summary>
    public OutputContext CreateContext(ParseResult parseResult)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        var format = Format(parseResult);
        var colorAllowed = format == OutputFormat.Text && !NoColor(parseResult);
        var error = parseResult.InvocationConfiguration.Error;
        if (error is StatusLineWriter terminal)
        {
            terminal.Colored = colorAllowed;
        }

        return new(
            Out: parseResult.InvocationConfiguration.Output,
            Error: error,
            Format: format,
            Pretty: Pretty(parseResult),
            Color: colorAllowed && (_interactive || _stdoutIsTerminal),
            Interactive: _interactive);
    }

    private OutputContext WithWorkspacePath(OutputContext context, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return context;
        }

        if (!_interactive)
        {
            return context with { WorkspacePath = path };
        }

        return context with
        {
            WorkspacePath = Path.GetFullPath(path) == Environment.CurrentDirectory ? string.Empty : path,
            ShellWorkspacePath = path == _shellWorkspace() ? string.Empty : path,
        };
    }

    /// <summary>The option that takes the REPL's <c>cd</c> workspace, or <c>null</c> if the command has none.</summary>
    public static Option? WorkspaceOptionFor(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);

        return command.Options.OfType<WorkspaceOption>().FirstOrDefault();
    }

    /// <summary>A type of its own, so the REPL finds the workspace option by type, not by spelling.</summary>
    private sealed class WorkspaceOption : Option<string>
    {
        public WorkspaceOption()
            : base("--path", "-p") => Description = "Repository root. Defaults to the current directory.";
    }
}
