using Odyssey.ConsoleUi.Theming;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// Prints the <see cref="ReplStatusBar"/>, then reads the line with <see cref="ReplPrompt"/>. This source
/// disposes <paramref name="prompt"/>. <paramref name="hints"/> are the key hints on the left of the status bar;
/// <paramref name="rightLabel"/> gives its right label, read again before each line.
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

        ReplStatusBar.Render(console, theme, hints, rightLabel());

        return await prompt.ReadLineAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync() => prompt.DisposeAsync();
}
