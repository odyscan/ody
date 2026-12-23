using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Theming;
using PrettyPrompt;
using PrettyPrompt.Consoles;
using PrettyPrompt.Highlighting;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>Reads a REPL line with PrettyPrompt, which handles editing, history and the completion window.</summary>
/// <remarks>
/// The PrettyPrompt <see cref="Prompt"/> is built on the first read, so no console state is touched before
/// then. Its read takes no <see cref="CancellationToken"/> and handles Ctrl-C itself, so a token is only
/// checked before each read. The <c>console</c> parameter lets tests script the real PrettyPrompt loop.
/// </remarks>
internal sealed class ReplPrompt(
    CommandRegistry registry,
    ConsoleTheme theme,
    string? historyFilePath = null,
    IConsole? console = null)
    : IAsyncDisposable
{
    private const string Glyph = "⟩ ";

    private Prompt? _readline;

    /// <summary>The columns the prompt takes before the typed text.</summary>
    public static int Width => ConsoleText.DisplayWidth(Glyph);

    /// <summary>
    /// Returns the next line — the <c>exit</c> line on Ctrl-D — or <see langword="null"/> on Ctrl-C,
    /// closed input or a cancelled token.
    /// </summary>
    public async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        var glyph = new FormattedString(Glyph, new FormatSpan(0, 1, ReplSyntax.ToColor(theme.CommandColor)));
        _readline ??= new Prompt(
            persistentHistoryFilepath: historyFilePath,
            callbacks: new ReplCompletionCallbacks(registry, theme),
            console: console,
            configuration: new PromptConfiguration(prompt: glyph));

        var response = await _readline.ReadLineAsync().ConfigureAwait(false);
        return response.IsSuccess ? response.Text : null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_readline is not null)
        {
            await _readline.DisposeAsync().ConfigureAwait(false);
        }
    }
}
