using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Logging;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Commands;

/// <summary>
/// One run of an <c>ody</c> command. The service provider is built on first use and disposed with the
/// invocation.
/// </summary>
internal sealed class CommandInvocation(
    string repositoryRoot,
    DiscoveryFilter filter,
    OutputContext context,
    RunLog log,
    Func<ServiceProvider> buildServices) : IAsyncDisposable
{
    private ServiceProvider? _services;

    /// <summary>The absolute repository root; empty for a command without a workspace.</summary>
    public string RepositoryRoot { get; } = repositoryRoot;

    /// <summary>The <c>--ecosystem</c> / <c>--identifier</c> scope.</summary>
    public DiscoveryFilter Filter { get; } = filter;

    public OutputContext Context { get; } = context;

    /// <summary>Logging to this run's log, for work done without the service provider.</summary>
    public ILoggerFactory CreateLoggerFactory() => LoggerFactory.Create(logging => logging.AddOpenCliLog(log));

    public IServiceProvider Services => _services ??= buildServices();

    public ValueTask DisposeAsync() => _services?.DisposeAsync() ?? ValueTask.CompletedTask;
}
