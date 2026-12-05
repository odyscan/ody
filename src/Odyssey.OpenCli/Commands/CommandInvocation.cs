using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Discovery;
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
    Func<ServiceProvider> buildServices) : IAsyncDisposable
{
    private ServiceProvider? _services;

    /// <summary>The absolute repository root; empty for a command without a workspace.</summary>
    public string RepositoryRoot { get; } = repositoryRoot;

    /// <summary>The <c>--ecosystem</c> / <c>--identifier</c> scope.</summary>
    public DiscoveryFilter Filter { get; } = filter;

    public OutputContext Context { get; } = context;

    public IServiceProvider Services => _services ??= buildServices();

    public ValueTask DisposeAsync() => _services?.DisposeAsync() ?? ValueTask.CompletedTask;
}
