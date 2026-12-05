using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Parsing;
using Odyssey.ConsoleUi.Theming;
using PrettyPrompt;
using PrettyPrompt.Completion;
using PrettyPrompt.Consoles;
using PrettyPrompt.Documents;
using PrettyPrompt.Highlighting;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>Connects the command registry to PrettyPrompt: highlighting, completion and Ctrl-D to leave.</summary>
/// <remarks>
/// Enter always runs the line as typed and never accepts a completion. Tab accepts the selected item, or
/// opens the window when it is closed.
/// </remarks>
internal sealed class ReplCompletionCallbacks(CommandRegistry registry, ConsoleTheme theme) : PromptCallbacks
{
    private readonly CompletionSuggester _suggester = new(registry);

    protected override Task<IReadOnlyCollection<FormatSpan>> HighlightCallbackAsync(
        string text, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<FormatSpan>>(ReplSyntax.Highlight(text, registry, theme));

    protected override Task<TextSpan> GetSpanToReplaceByCompletionAsync(
        string text, int caret, CancellationToken cancellationToken) =>
        Task.FromResult(ReplCompletions.SpanToReplace(text, caret));

    protected override Task<IReadOnlyList<CompletionItem>> GetCompletionItemsAsync(
        string text, int caret, TextSpan spanToBeReplaced, CancellationToken cancellationToken) =>
        Task.FromResult(ReplCompletions.Items(text, caret, registry, _suggester));

    protected override Task<bool> ShouldOpenCompletionWindowAsync(
        string text, int caret, KeyPress keyPress, CancellationToken cancellationToken) =>
        Task.FromResult(ReplCompletions.Items(text, caret, registry, _suggester).Count > 0);

    /// <summary>
    /// PrettyPrompt accepts the selection on Enter, and the window is open while typing, so the user would
    /// have to press Enter twice. Refusing plain Enter here lets it submit the line. Shift+Enter and other
    /// combinations keep the default.
    /// </summary>
    protected override Task<bool> ConfirmCompletionCommit(
        string text, int caret, KeyPress keyPress, CancellationToken cancellationToken) =>
        Task.FromResult(keyPress.ObjectPattern is not ConsoleKey.Enter);

    /// <summary>
    /// Maps Tab to Ctrl+Space, which opens the completion window; stock PrettyPrompt ignores Tab when the
    /// window is closed. PrettyPrompt only calls this for keys that would not accept a selection, so a Tab
    /// that accepts never gets here. With text selected, Tab does nothing, like Ctrl+Space.
    /// </summary>
    protected override Task<KeyPress> TransformKeyPressAsync(
        string text, int caret, KeyPress keyPress, CancellationToken cancellationToken) =>
        Task.FromResult(keyPress.ObjectPattern is ConsoleKey.Tab
            ? new KeyPress(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, shift: false, alt: false, control: true))
            : keyPress);

    /// <summary>
    /// PrettyPrompt ships no exit key of its own, so the status bar's "exit: Ctrl-D" needs a binding
    /// here. Submitting the exit verb routes Ctrl-D through the same leave-the-session path as typing
    /// <c>exit</c>, discarding any half-typed line. Two patterns cover one key: Linux and macOS
    /// terminals map the Ctrl-D byte to the letter D key, Windows to the digit-4 key.
    /// </summary>
    protected override IEnumerable<(KeyPressPattern Pattern, KeyPressCallbackAsync Callback)> GetKeyPressCallbacks()
    {
        yield return (new KeyPressPattern(ConsoleModifiers.Control, ConsoleKey.D), SubmitExitVerb);
        yield return (new KeyPressPattern(ConsoleModifiers.Control, ConsoleKey.D4), SubmitExitVerb);

        static Task<KeyPressCallbackResult?> SubmitExitVerb(string text, int caret, CancellationToken cancellationToken) =>
            Task.FromResult<KeyPressCallbackResult?>(
                new KeyPressCallbackResult(ReplBuiltinCommands.Exit.Name, output: null));
    }
}
