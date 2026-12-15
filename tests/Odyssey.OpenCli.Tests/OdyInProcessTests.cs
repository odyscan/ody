namespace Odyssey.OpenCli.Tests;

public sealed class OdyInProcessTests : IDisposable
{
    private readonly TempWorkspace _repo = TempWorkspace.Create("odyssey-in-process");

    public void Dispose() => _repo.Dispose();

    [Test]
    public async Task InvokeAsync_WorkspaceCommand_AppliesTheCallersChangesToItsServices()
    {
        var builds = 0;

        await OdyInProcess.InvokeAsync(
            ["report", "list", "--path", _repo.Root], TextWriter.Null, TextWriter.Null, _ => builds++);

        await Assert.That(builds).IsGreaterThan(0);
    }

    [Test]
    public async Task InvokeAsync_WritesToTheCallersWriters()
    {
        var stdout = new StringWriter();

        var exit = await OdyInProcess.InvokeAsync(
            ["report", "list", "--path", _repo.Root, "--json"], stdout, TextWriter.Null, _ => { });

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout.ToString()).IsNotEmpty();
    }

    [Test]
    public async Task InvokeAsync_Returned_RemovesTheCallersChanges()
    {
        await OdyInProcess.InvokeAsync(
            ["report", "list", "--path", _repo.Root], TextWriter.Null, TextWriter.Null, _ => { });

        await Assert.That(OpenCliHostFactory.HostConfigurationHook).IsNull()
            .Because("the caller's changes must not reach a command it did not run");
    }
}
