using System.Diagnostics;

namespace Odyssey.ConsoleUi;

/// <summary>The console UI's source: one span per command a CLI runs.</summary>
public static class ConsoleUiTelemetry
{
    public const string Name = "Odyssey.ConsoleUi";

    internal static readonly ActivitySource Source = new(Name);
}
