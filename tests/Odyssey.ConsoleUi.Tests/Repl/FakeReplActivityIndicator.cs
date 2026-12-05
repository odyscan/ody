using System.Text;
using Odyssey.ConsoleUi.Repl;

namespace Odyssey.ConsoleUi.Tests.Repl;

/// <summary>
/// Logs <c>start:&lt;label&gt;</c> and <c>stop</c> to an event list that <see cref="LoggingWriter"/> also
/// logs <c>output</c> to, so tests can check the order.
/// </summary>
internal sealed class FakeReplActivityIndicator(List<string> events) : IReplActivityIndicator, IReplActivity
{
    private bool _running;

    public IReplActivity Start(string label)
    {
        events.Add($"start:{label}");
        _running = true;
        return this;
    }

    /// <summary>Safe to call twice, like the real activity.</summary>
    public void Stop()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        events.Add("stop");
    }

    internal sealed class LoggingWriter(List<string> events, StringWriter inner) : TextWriter
    {
        private bool _logged;

        public override Encoding Encoding => inner.Encoding;

        public override void Write(char value)
        {
            Log();
            inner.Write(value);
        }

        public override void Write(string? value)
        {
            Log();
            inner.Write(value);
        }

        public override string ToString() => inner.ToString();

        private void Log()
        {
            if (_logged)
            {
                return;
            }

            _logged = true;
            events.Add("output");
        }
    }
}
