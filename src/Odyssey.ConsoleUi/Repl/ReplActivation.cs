namespace Odyssey.ConsoleUi.Repl;

/// <summary>Decides whether a bare CLI call should start the REPL.</summary>
public static class ReplActivation
{
    /// <summary>
    /// Only when stdin and stdout are both terminals. A redirect such as <c>ody &gt; status.txt</c> wants
    /// status output, not a prompt. Stderr is ignored, because the prompt renders to stdout.
    /// </summary>
    public static bool ShouldOfferRepl(bool inputRedirected, bool outputRedirected) =>
        !inputRedirected && !outputRedirected;
}
