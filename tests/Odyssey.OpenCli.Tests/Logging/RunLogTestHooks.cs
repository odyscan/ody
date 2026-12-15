using Odyssey.OpenCli.Logging;

namespace Odyssey.OpenCli.Tests.Logging;

public static class RunLogTestHooks
{
    [Before(Assembly)]
    public static void KeepLogsOutOfTheUsersHome() =>
        RunLogFolder.UserDirectory = Path.Combine(Path.GetTempPath(), "ody-test-logs-" + Environment.ProcessId);
}
