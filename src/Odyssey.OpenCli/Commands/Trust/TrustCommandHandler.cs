using System.Text.Json.Nodes;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Spectre.Console;

namespace Odyssey.OpenCli.Commands.Trust;

/// <summary>Runs <c>ody trust add | list | remove</c> against <c>~/.ody/trusted-hosts</c>.</summary>
internal sealed class TrustCommandHandler(
    TrustedHostsFile file,
    Func<string, string?>? environmentLookup = null)
{
    private readonly Func<string, string?> _environment = environmentLookup ?? Environment.GetEnvironmentVariable;

    public int Add(string entry, OutputContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var host = entry.Trim();
        var outcome = file.Add(host);

        if (Refuse(outcome, TrustCommand.AddLabel, host, context) is { } refusal)
        {
            return refusal;
        }

        var permitsCleartext = file.PermitsCleartext(host);

        if (context.Format == OutputFormat.Json)
        {
            WriteJson(context.Out, context.Pretty, TrustCommand.AddLabel, new JsonObject
            {
                ["entry"] = host,
                ["outcome"] = JsonOutcome(outcome),
                ["permitsCleartext"] = permitsCleartext,
            });
            return ExitCodes.Success;
        }

        var console = context.CreateConsole();
        console.WriteLine(outcome == TrustedHostsOutcome.Added
            ? $"Trusted {host}. Credentials set in a scanned repository can now be sent to it."
            : $"{host} is already trusted.");

        if (permitsCleartext)
        {
            console.WriteLine(
                "  ⚠ this entry uses http://, so the credential goes to that host unencrypted.");
        }

        WriteFileFooter(console, context.Out);
        return ExitCodes.Success;
    }

    public int Remove(string entry, OutputContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var host = entry.Trim();
        var outcome = file.Remove(host);

        if (Refuse(outcome, TrustCommand.RemoveLabel, host, context) is { } refusal)
        {
            return refusal;
        }

        var exitCode = outcome == TrustedHostsOutcome.Removed ? ExitCodes.Success : ExitCodes.NotFound;

        if (context.Format == OutputFormat.Json)
        {
            WriteJson(context.Out, context.Pretty, TrustCommand.RemoveLabel, new JsonObject
            {
                ["entry"] = host,
                ["outcome"] = JsonOutcome(outcome),
            });
            return exitCode;
        }

        var console = context.CreateConsole();
        console.WriteLine(outcome == TrustedHostsOutcome.Removed
            ? $"Removed {host}. Credentials set in a scanned repository will no longer be sent to it."
            : $"{host} is not trusted, so there was nothing to remove.");
        WriteFileFooter(console, context.Out);
        return exitCode;
    }

    public int List(OutputContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var entries = EffectiveEntries();

        if (context.Format == OutputFormat.Json)
        {
            var array = new JsonArray();
            foreach (var (entry, source, honoured) in entries)
            {
                array.Add(new JsonObject
                {
                    ["entry"] = entry,
                    ["source"] = source,
                    ["honoured"] = honoured,
                });
            }

            WriteJson(context.Out, context.Pretty, TrustCommand.ListLabel, new JsonObject { ["entries"] = array });
            return ExitCodes.Success;
        }

        var console = context.CreateConsole();
        if (entries.Count == 0)
        {
            console.WriteLine("No hosts are trusted.");
            console.WriteLine($"  add one with '{context.Invocation(TrustCommand.AddLabel)} <host>' ({file.FilePath})");
            context.Out.Flush();
            return ExitCodes.Success;
        }

        var table = context.NewTable("Host", "Source", "Status");
        foreach (var (entry, source, honoured) in entries)
        {
            table.AddTextRow(entry, source, honoured ? "trusted" : "ignored");
        }

        console.Write(table);

        if (entries.Any(e => !e.Honoured))
        {
            console.WriteLine(
                "  ignored entries are not [http://]host[:port]. An entry has no path, credentials or wildcards.");
        }

        if (entries.Any(e => e.Source == CredentialHostAllowlistSource.EnvironmentSource))
        {
            console.WriteLine($"  environment: {CredentialHostAllowlistSource.EnvironmentVariableName}");
        }

        WriteFileFooter(console, context.Out);
        return ExitCodes.Success;
    }

    /// <summary>
    /// The trust the next scan will see, with each entry's source and whether it parses. Entries the parser
    /// drops are kept, so the user can see why a host isn't trusted.
    /// </summary>
    private List<(string Entry, string Source, bool Honoured)> EffectiveEntries() =>
    [
        .. CredentialHostAllowlistSource
            .EnumerateEntries(homeDirectory: file.HomeDirectory, environmentLookup: _environment)
            .Select(e => (e.Entry, e.Source, CredentialHostAllowlist.TryParseEntry(e.Entry, out _, out _))),
    ];

    /// <summary>
    /// Reports an edit that never reached the file and returns its exit code, or <see langword="null"/> when
    /// the edit stands.
    /// </summary>
    private int? Refuse(TrustedHostsOutcome outcome, string label, string entry, OutputContext context)
    {
        var message = outcome switch
        {
            TrustedHostsOutcome.Invalid =>
                $"'{entry.ToCredentialSafeUrl()}' is not a valid entry. Expected [http://]host[:port], "
                + "with no path, credentials or wildcards.",
            TrustedHostsOutcome.NoHomeDirectory =>
                "no home directory found, so there is no "
                + $"{CredentialHostAllowlistSource.TrustedHostsFileName} file to edit.",
            TrustedHostsOutcome.IoFailure =>
                $"failed to update '{file.FilePath}'; the trusted hosts are unchanged.",
            _ => null,
        };

        return message is null
            ? null
            : context.Fail(
                label, outcome == TrustedHostsOutcome.Invalid ? ExitCodes.InvalidUsage : ExitCodes.IoError, message);
    }

    private static string JsonOutcome(TrustedHostsOutcome outcome) => outcome switch
    {
        TrustedHostsOutcome.Added => "added",
        TrustedHostsOutcome.Removed => "removed",
        TrustedHostsOutcome.AlreadyPresent => "already-present",
        TrustedHostsOutcome.NotFound => "not-found",
        _ => throw new ArgumentOutOfRangeException(
            nameof(outcome), outcome, "Refused edits go to stderr, never into the JSON output."),
    };

    private bool HasHomeDirectory => file.FilePath.Length > 0;

    private void WriteFileFooter(IAnsiConsole console, TextWriter output)
    {
        if (HasHomeDirectory)
        {
            console.WriteLine($"  file: {file.FilePath}");
        }

        output.Flush();
    }

    private static void WriteJson(TextWriter output, bool pretty, string command, JsonObject body)
    {
        body.Insert(0, "command", command);
        output.WriteLine(body.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        output.Flush();
    }
}
