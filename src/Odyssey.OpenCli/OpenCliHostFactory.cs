using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.ConsoleUi.Logging;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli;

/// <summary>The composition root: builds the service provider for one <c>ody</c> command.</summary>
/// <remarks>
/// One provider per command, because <c>--path</c> and the run's log are known only after parsing.
/// The REPL builds one for each line it runs.
/// </remarks>
internal static class OpenCliHostFactory
{
    private static readonly AsyncLocal<Action<IServiceCollection>?> _hostConfigurationHook = new();

    /// <summary>
    /// Applied to every host before it is built: <see cref="OdyInProcess"/> and the tests swap services here.
    /// Static because argv cannot carry a delegate; async-local, so it stays on the flow that set it and leaves
    /// with the async method that set it.
    /// </summary>
    internal static Action<IServiceCollection>? HostConfigurationHook
    {
        get => _hostConfigurationHook.Value;
        set => _hostConfigurationHook.Value = value;
    }

    /// <summary>
    /// Builds the provider for a command that works on the repository at <paramref name="repositoryRoot"/>.
    /// <paramref name="allowedCredentialHosts"/> are the hosts approved with <c>--allow-credential-host</c>, merged
    /// with the environment variable and <c>~/.ody/trusted-hosts</c>. They are registered before the engines so the
    /// engines' fail-closed empty default does not win.
    /// </summary>
    public static ServiceProvider Build(
        string repositoryRoot,
        RunLog? log = null,
        IReadOnlyList<string>? allowedCredentialHosts = null,
        Action? onStoreReset = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

        var services = new ServiceCollection()
            .AddSingleton(sp => CredentialHostAllowlistSource.Compose(
                allowedCredentialHosts,
                sp.GetService<ILoggerFactory>()?.CreateLogger(typeof(CredentialHostAllowlist))))
            .AddOpenCliEngines(log)
            .AddOpenCliStore(repositoryRoot, onStoreReset)
            .AddOpenCliWorkspaceCommands()
            .AddOpenCliRegistryCommands();
        HostConfigurationHook?.Invoke(services);
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Builds the provider for the registry-only commands (<c>search</c>, <c>details</c>). Workspace handlers
    /// are left out, since their dependencies are not wired here.
    /// </summary>
    public static ServiceProvider BuildEngines(RunLog? log = null)
    {
        var services = new ServiceCollection()
            .AddOpenCliEngines(log)
            .AddOpenCliRegistryCommands();
        HostConfigurationHook?.Invoke(services);
        return services.BuildServiceProvider();
    }
}
