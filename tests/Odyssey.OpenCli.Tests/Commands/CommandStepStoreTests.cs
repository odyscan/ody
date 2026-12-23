using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Tests.Common;

namespace Odyssey.OpenCli.Tests.Commands;

public sealed class CommandStepStoreTests
{
    private readonly OdysseyWorkspace _workspace = new(Path.Combine(Path.GetTempPath(), "odyssey-guard"));

    public static IEnumerable<Func<Exception>> StoreFailures() =>
    [
        () => new IOException("disk gone"),
        () => new UnauthorizedAccessException("disk gone"),
        () => new SqliteException("disk gone", 1),
    ];

    [Test]
    [MethodDataSource(nameof(StoreFailures))]
    public async Task TryStoreAsync_StoreFailure_ReportsTheStepAndFails(Exception failure)
    {
        var error = new StringWriter();

        var result = await new CommandStep(NullLogger.Instance, OutputContext.Text(TextWriter.Null, error), "scan").TryStoreAsync(
            _workspace, "read inventory", _ => throw failure, CancellationToken.None);
        var succeeded = result.Failure is null;

        await Assert.That(succeeded).IsFalse();
        await Assert.That(error.ToString().TrimEnd()).IsEqualTo("ody scan: failed to read inventory: disk gone");
    }

    [Test]
    public async Task TryStoreAsync_StoreFailure_LogsTheStepCommandAndWorkspace()
    {
        var logger = new CapturingLogger();
        var failure = new IOException("disk gone");

        await new CommandStep(logger, OutputContext.Text(TextWriter.Null), "scan").TryStoreAsync(
            _workspace, "read inventory", _ => throw failure, CancellationToken.None);

        var entry = logger.Entries.Single();
        await Assert.That(entry.Level).IsEqualTo(LogLevel.Error);
        await Assert.That(entry.Message)
            .IsEqualTo($"Store step 'read inventory' failed for scan at '{_workspace.RepositoryRoot}'.");
        await Assert.That(entry.Exception).IsSameReferenceAs(failure);
    }

    [Test]
    public async Task TryStoreAsync_StepCompletes_SucceedsAndWritesNothing()
    {
        var error = new StringWriter();

        var result = await new CommandStep(NullLogger.Instance, OutputContext.Text(TextWriter.Null, error), "scan").TryStoreAsync(
            _workspace, "read inventory", _ => Task.CompletedTask, CancellationToken.None);
        var succeeded = result.Failure is null;

        await Assert.That(succeeded).IsTrue();
        await Assert.That(error.ToString()).IsEmpty();
    }

    [Test]
    public async Task TryStoreAsync_StepReturnsAValue_ReturnsItWithSuccess()
    {
        var (failure, value) = await new CommandStep(NullLogger.Instance, OutputContext.Text(TextWriter.Null), "scan").TryStoreAsync(
            _workspace, "read inventory", _ => Task.FromResult(42), CancellationToken.None);
        var succeeded = failure is null;

        await Assert.That(succeeded).IsTrue();
        await Assert.That(value).IsEqualTo(42);
    }

    [Test]
    public async Task TryStoreAsync_ValueStepFails_ReportsTheStepAndFails()
    {
        var error = new StringWriter();

        var (failure, _) = await new CommandStep(NullLogger.Instance, OutputContext.Text(TextWriter.Null, error), "scan").TryStoreAsync<int>(
            _workspace, "read inventory", _ => throw new IOException("disk gone"), CancellationToken.None);
        var succeeded = failure is null;

        await Assert.That(succeeded).IsFalse();
        await Assert.That(error.ToString().TrimEnd()).IsEqualTo("ody scan: failed to read inventory: disk gone");
    }

    [Test]
    public async Task ExistsOrExplain_NoWorkspace_LogsAndTellsTheUserToRunDiscover()
    {
        var logger = new CapturingLogger();
        var error = new StringWriter();

        var exists = new CommandStep(logger, OutputContext.Text(TextWriter.Null, error), "scan").ExistsOrExplain(_workspace);

        await Assert.That(exists).IsFalse();
        var entry = logger.Entries.Single();
        await Assert.That(entry.Level).IsEqualTo(LogLevel.Information);
        await Assert.That(entry.Message)
            .IsEqualTo($"No workspace at '{_workspace.RepositoryRoot}'; scan reads nothing.");
        await Assert.That(error.ToString().TrimEnd()).IsEqualTo(
            $"ody scan: no ody workspace in '{_workspace.RepositoryRoot}'. Run 'ody discover' first.");
    }

    [Test]
    public async Task ExistsOrExplain_NoWorkspaceInTheShell_NamesCommandsWithoutOdy()
    {
        var error = new StringWriter();
        var shell = OutputContext.Text(TextWriter.Null, error) with { Interactive = true };

        new CommandStep(NullLogger.Instance, shell, "scan").ExistsOrExplain(_workspace);

        await Assert.That(error.ToString().TrimEnd()).IsEqualTo(
            $"scan: no ody workspace in '{_workspace.RepositoryRoot}'. Run 'discover' first.");
    }

    [Test]
    public async Task TryReadAsync_NoWorkspace_ReturnsEmptyWithoutReading()
    {
        var read = false;

        var (failure, value) = await new CommandStep(NullLogger.Instance, OutputContext.Text(TextWriter.Null), "report list").TryReadAsync(
            _workspace,
            _ =>
            {
                read = true;
                return Task.FromResult<IReadOnlyList<int>>([1]);
            },
            CancellationToken.None);
        var rows = failure is null ? value : null;

        await Assert.That(rows).IsNotNull();
        await Assert.That(rows!).IsEmpty();
        await Assert.That(read).IsFalse();
    }

    [Test]
    public async Task TryReadAsync_StoreFailure_ReportsTheReadAndFails()
    {
        var root = Directory.CreateTempSubdirectory("odyssey-guard-").FullName;
        try
        {
            var workspace = new OdysseyWorkspace(root);
            Directory.CreateDirectory(workspace.WorkspaceDirectory);
            var error = new StringWriter();

            var (failure, value) = await new CommandStep(NullLogger.Instance, OutputContext.Text(TextWriter.Null, error), "report list").TryReadAsync<int>(
                workspace, _ => throw new IOException("disk gone"), CancellationToken.None);
            var rows = failure is null ? value : null;

            await Assert.That(rows).IsNull();
            await Assert.That(error.ToString().TrimEnd())
                .IsEqualTo("ody report list: failed to read local store: disk gone");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task TryStoreAsync_OtherFailure_PassesThrough()
    {
        await Assert.That(() => new CommandStep(NullLogger.Instance, OutputContext.Text(TextWriter.Null), "scan").TryStoreAsync(
                _workspace, "read inventory",
                _ => throw new InvalidOperationException("a bug"), CancellationToken.None))
            .Throws<InvalidOperationException>();
    }

    [Test]
    [MethodDataSource(nameof(StoreFailures))]
    public async Task TryStoreAsync_StoreFailure_FailsWithIoError(Exception failure)
    {
        var (failed, _) = await new CommandStep(NullLogger.Instance, OutputContext.Text(TextWriter.Null), "scan").TryStoreAsync<int>(
            _workspace, "read inventory", _ => throw failure, CancellationToken.None);

        await Assert.That(failed).IsEqualTo(ExitCodes.IoError);
    }

    [Test]
    [MethodDataSource(nameof(StoreFailures))]
    public async Task TryReadAsync_StoreFailure_FailsWithIoError(Exception failure)
    {
        var root = Directory.CreateTempSubdirectory("odyssey-guard-").FullName;
        try
        {
            var workspace = new OdysseyWorkspace(root);
            Directory.CreateDirectory(workspace.WorkspaceDirectory);

            var (failed, _) = await new CommandStep(NullLogger.Instance, OutputContext.Text(TextWriter.Null), "report list")
                .TryReadAsync<int>(workspace, _ => throw failure, CancellationToken.None);

            await Assert.That(failed).IsEqualTo(ExitCodes.IoError);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
