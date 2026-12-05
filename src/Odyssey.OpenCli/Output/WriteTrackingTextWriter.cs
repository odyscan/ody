using System.Text;

namespace Odyssey.OpenCli.Output;

/// <summary>Passes everything to <paramref name="inner"/> and records whether anything was written.</summary>
internal sealed class WriteTrackingTextWriter(TextWriter inner) : TextWriter
{
    public bool HasWritten { get; private set; }

    public override Encoding Encoding => inner.Encoding;

    public override IFormatProvider FormatProvider => inner.FormatProvider;

    public override void Write(char value)
    {
        HasWritten = true;
        inner.Write(value);
    }

    public override void Write(char[] buffer, int index, int count)
    {
        HasWritten |= count > 0;
        inner.Write(buffer, index, count);
    }

    public override void Write(string? value)
    {
        HasWritten |= !string.IsNullOrEmpty(value);
        inner.Write(value);
    }

    public override void Flush() => inner.Flush();
}
