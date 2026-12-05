using System.Text;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// Passes writes through to <paramref name="inner"/> and calls <paramref name="stop"/> on every write, so
/// the activity line comes off at the first byte.
/// </summary>
internal sealed class ActivityStoppingTextWriter(TextWriter inner, Action stop) : TextWriter
{
    public override Encoding Encoding => inner.Encoding;

    public override IFormatProvider FormatProvider => inner.FormatProvider;

    public static TextWriter Wrap(TextWriter writer, IReplActivity? activity) =>
        activity is null ? writer : new ActivityStoppingTextWriter(writer, activity.Stop);

    public override void Write(char value)
    {
        stop();
        inner.Write(value);
    }

    public override void Write(string? value)
    {
        stop();
        inner.Write(value);
    }

    public override void Write(char[] buffer, int index, int count)
    {
        stop();
        inner.Write(buffer, index, count);
    }

    public override void WriteLine(string? value)
    {
        stop();
        inner.WriteLine(value);
    }

    public override void Flush() => inner.Flush();

    public override Task FlushAsync() => inner.FlushAsync();
}
