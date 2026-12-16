namespace Odyssey.OpenCli.Tests;

/// <summary>Where a test run outside a workspace writes its log, so tests keep out of the user's home.</summary>
internal static class TestLogFolder
{
    public static string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ody-test-logs-" + Environment.ProcessId);
}
