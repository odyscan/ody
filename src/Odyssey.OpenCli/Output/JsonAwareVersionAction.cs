using System.CommandLine;
using System.CommandLine.Invocation;
using System.Reflection;
using System.Text.Json.Nodes;
using Odyssey.OpenCli.Commands;

namespace Odyssey.OpenCli.Output;

/// <summary>The <c>--version</c> action; writes <c>{"version":"..."}</c> under <c>--json</c>.</summary>
internal sealed class JsonAwareVersionAction(
    CommandHost host) : SynchronousCommandLineAction
{
    public override int Invoke(ParseResult parseResult)
    {
        var assembly = typeof(JsonAwareVersionAction).Assembly;
        var version = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "0.0.0";

        var output = parseResult.InvocationConfiguration.Output;

        if (host.Format(parseResult) == OutputFormat.Json)
        {
            var payload = new JsonObject { ["version"] = version };
            var pretty = host.Pretty(parseResult);
            output.WriteLine(payload.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        }
        else
        {
            output.WriteLine(version);
        }

        return ExitCodes.Success;
    }
}
