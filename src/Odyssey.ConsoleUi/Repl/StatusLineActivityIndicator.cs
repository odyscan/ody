using Odyssey.ConsoleUi.Output;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// Shows a running command on the <see cref="StatusLineWriter"/> its progress also goes to, so the two share
/// one line. Stopping only erases the line: the command's next status draws again, on the same clock.
/// </summary>
public sealed class StatusLineActivityIndicator(StatusLineWriter status) : IReplActivityIndicator, IReplActivity
{
    public IReplActivity Start(string label)
    {
        ArgumentNullException.ThrowIfNull(label);

        status.Begin(label);
        return this;
    }

    public void Stop() => status.Clear();
}
