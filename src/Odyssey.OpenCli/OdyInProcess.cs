using Microsoft.Extensions.DependencyInjection;

namespace Odyssey.OpenCli;

/// <summary>
/// Runs an <c>ody</c> command line in-process, as the binary would, with the caller's changes to the services
/// each command builds. For tools that drive ody over recorded HTTP. Logs still go to the process's stderr.
/// </summary>
public static class OdyInProcess
{
    public static async Task<int> InvokeAsync(
        string[] args, TextWriter stdout, TextWriter stderr, Action<IServiceCollection> configureServices)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        ArgumentNullException.ThrowIfNull(configureServices);

        OpenCliHostFactory.HostConfigurationHook = configureServices;
        return await CliBootstrapper.InvokeAsync(CliBootstrapper.BuildRootCommand(), args, stdout, stderr)
            .ConfigureAwait(false);
    }
}
