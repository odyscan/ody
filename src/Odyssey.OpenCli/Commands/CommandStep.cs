using System.Data.Common;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands;

/// <summary>
/// Runs the steps of one command that can fail: a store read or write, or a registry call. A failure is logged,
/// shown to the user as <c>ody &lt;label&gt;: …</c>, and returned as the command's exit code.
/// </summary>
internal sealed class CommandStep(ILogger logger, OutputContext context, string label)
{
    /// <summary>The command as the user typed it, e.g. <c>scan</c> or <c>search npm</c>.</summary>
    public string Label => label;

    /// <summary>Fails this command through <see cref="OutputContext.Fail"/>.</summary>
    public int Fail(int exitCode, string message, bool stderrOnly = false) =>
        context.Fail(label, exitCode, message, stderrOnly);

    /// <summary>
    /// <c>true</c> when <c>.ody/</c> exists. Otherwise tells the user to run <c>discover</c> and returns
    /// <c>false</c>. Every command but <c>discover</c> checks this first, because opening the store creates
    /// <c>.ody/</c>.
    /// </summary>
    public bool ExistsOrExplain(OdysseyWorkspace workspace)
    {
        if (workspace.Exists)
        {
            return true;
        }

        logger.LogInformation("No workspace at '{Workspace}'; {Command} reads nothing.", workspace.RepositoryRoot, label);
        context.Error.WriteLine($"{context.StderrInvocation(label)}: no ody workspace in '{workspace.RepositoryRoot}'. "
            + $"Run {context.QuotedStderrSuggestion("discover")} first.");
        return false;
    }

    /// <summary>
    /// Runs one store step. A store failure is logged, reported as <c>ody &lt;command&gt;: failed to
    /// &lt;step&gt;: &lt;message&gt;</c>, and fails with <see cref="ExitCodes.IoError"/>. Any other exception
    /// passes through.
    /// </summary>
    public Task<StepResult<bool>> TryStoreAsync(
        OdysseyWorkspace workspace, string step, Func<CancellationToken, Task> work, CancellationToken cancellationToken) =>
        TryStoreAsync(
            workspace,
            step,
            async ct =>
            {
                await work(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    public Task<StepResult<T>> TryStoreAsync<T>(
        OdysseyWorkspace workspace, string step, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        TryStoreAsync(workspace, step, work, stderrOnly: false, cancellationToken);

    /// <summary>
    /// Runs one store step after which the command still prints its result, so a failure goes to stderr only and
    /// stdout keeps one document.
    /// </summary>
    public Task<StepResult<T>> TryStoreBeforeResultAsync<T>(
        OdysseyWorkspace workspace, string step, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        TryStoreAsync(workspace, step, work, stderrOnly: true, cancellationToken);

    private async Task<StepResult<T>> TryStoreAsync<T>(
        OdysseyWorkspace workspace,
        string step,
        Func<CancellationToken, Task<T>> work,
        bool stderrOnly,
        CancellationToken cancellationToken)
    {
        try
        {
            return new StepResult<T>(null, await work(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (IsStoreFailure(ex))
        {
            logger.LogError(ex, "Store step '{Step}' failed for {Command} at '{Workspace}'.", step, label, workspace.RepositoryRoot);
            return new StepResult<T>(Fail(ExitCodes.IoError, $"failed to {step}: {ex.Message}", stderrOnly), default!);
        }
    }

    /// <summary>
    /// Returns what <paramref name="read"/> reads from the store: empty when there is no workspace, a failure
    /// when the store can't be read.
    /// </summary>
    public async Task<StepResult<IReadOnlyList<T>>> TryReadAsync<T>(
        OdysseyWorkspace workspace, Func<CancellationToken, Task<IReadOnlyList<T>>> read, CancellationToken cancellationToken)
    {
        if (!ExistsOrExplain(workspace))
        {
            return new StepResult<IReadOnlyList<T>>(null, []);
        }

        return await TryStoreAsync(workspace, "read local store", read, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs one registry call for <c>search</c> or <c>details</c>; <c>subject</c> is the query or package id. When
    /// the registry can't be reached it fails with <see cref="ExitCodes.NetworkError"/>; a <c>null</c> value is left
    /// for the caller to read as "not found". The call gets the token the failure mapping checks, so Ctrl+C never
    /// reads as a network failure.
    /// </summary>
    public async Task<StepResult<T>> TryReachAsync<T>(
        string registry, string subject, Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        var safeRegistry = registry.ToCredentialSafeUrl();
        try
        {
            return new StepResult<T>(null, await operation(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(ex.Message, ex, cancellationToken);
        }
        catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
        {
            return TimedOut<T>(ex, safeRegistry, subject);
        }
        catch (NuGetFeedCapabilityException ex)
        {
            return CannotUse<T>(ex, safeRegistry, subject);
        }
        catch (Exception ex) when (IsNetworkFailure(ex))
        {
            return Unreachable<T>(ex, safeRegistry, subject);
        }
    }

    private StepResult<T> TimedOut<T>(TaskCanceledException ex, string safeRegistry, string subject)
    {
        logger.LogError(ex, "ody {Command} timed out reaching {Registry} for {Subject}.", label, safeRegistry, subject);
        return new StepResult<T>(Fail(ExitCodes.NetworkError, $"timed out reaching {safeRegistry}."), default!);
    }

    private StepResult<T> CannotUse<T>(NuGetFeedCapabilityException ex, string safeRegistry, string subject)
    {
        var reason = ex.Message.ToCredentialSafeUrl();
        logger.LogError(
            "ody {Command} cannot use {Registry} for {Subject}: {Reason}",
            label, safeRegistry, subject, reason);
        return new StepResult<T>(Fail(ExitCodes.NetworkError, reason), default!);
    }

    private StepResult<T> Unreachable<T>(Exception ex, string safeRegistry, string subject)
    {
        var reason = ex.Message.ToCredentialSafeUrl();
        logger.LogError(
            "ody {Command} failed to reach {Registry} for {Subject}: {Failure}: {Reason}",
            label, safeRegistry, subject, ex.GetType().Name, reason);
        return new StepResult<T>(Fail(ExitCodes.NetworkError, $"failed to reach {safeRegistry}: {reason}"), default!);
    }

    private static bool IsNetworkFailure(Exception ex) =>
        ex is HttpRequestException
            or JsonException
            or NotSupportedException;

    private static bool IsStoreFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or DbException;
}
