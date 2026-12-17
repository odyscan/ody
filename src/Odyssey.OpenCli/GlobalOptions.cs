using System.CommandLine;
using Odyssey.OpenCli.Commands;

namespace Odyssey.OpenCli;

/// <summary>
/// Options shared by every <c>ody</c> command. Each <see cref="CommandHost"/> owns one instance,
/// which reads them for every command it runs.
/// </summary>
internal sealed class GlobalOptions
{
    /// <summary>One-line JSON on stdout.</summary>
    public Option<bool> Json { get; } = new("--json")
    {
        Description = "Print JSON instead of text.",
        Recursive = true,
    };

    /// <summary>Indented JSON. A separate flag so <c>--json</c> stays one line per document.</summary>
    public Option<bool> JsonPretty { get; } = new("--json-pretty")
    {
        Description = "Print indented JSON. Implies --json.",
        Recursive = true,
    };

    /// <summary>Plain text on a terminal, as <c>NO_COLOR</c> does.</summary>
    public Option<bool> NoColor { get; } = new("--no-color")
    {
        Description = "Print without color.",
        Recursive = true,
    };

    /// <summary>Lowers the engine log level to <c>Information</c>. Off by default, so routine runs are quiet.</summary>
    public Option<bool> Verbose { get; } = new("--verbose", "-v")
    {
        Description = "Print detailed logs on stderr.",
        Recursive = true,
    };
}
