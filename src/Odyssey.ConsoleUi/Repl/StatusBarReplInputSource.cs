using Odyssey.ConsoleUi.Theming;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// Prints the <see cref="ReplStatusBar"/>, reads the line with <see cref="ReplPrompt"/>, then erases the bar so
/// only the line stays in the scrollback. This source disposes <paramref name="prompt"/>.
/// <paramref name="hints"/> are the key hints on the left of the status bar; <paramref name="rightLabel"/>
/// gives its right label, read again before each line.
/// </summary>
internal sealed class StatusBarReplInputSource(
    ReplPrompt prompt,
    IAnsiConsole console,
    ConsoleTheme theme,
    string hints,
    Func<string> rightLabel) : IReplInputSource, IAsyncDisposable
{
    public async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        var drawnWidth = console.Profile.Width;
        ReplStatusBar.Render(console, theme, hints, rightLabel());

        var line = await prompt.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (line is not null && console.Profile.Capabilities.Ansi)
        {
            var terminal = console.Profile.Out.Writer;
            var screen = (console.Profile.Width, console.Profile.Height);
            terminal.Write(ReplStatusBar.EraseAbove(line, ReplPrompt.Width, drawnWidth, screen));
            terminal.Flush();
        }

        return line;
    }

    public ValueTask DisposeAsync() => prompt.DisposeAsync();
}
