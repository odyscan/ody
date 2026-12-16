using Microsoft.Extensions.DependencyInjection;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests;

public sealed class OdyInProcessTests : IDisposable
{
    private readonly TempWorkspace _repo = TempWorkspace.Create("odyssey-in-process");
    private readonly TempWorkspace _replacement = TempWorkspace.Create("odyssey-in-process-replacement");

    public void Dispose()
    {
        _repo.Dispose();
        _replacement.Dispose();
    }

    [Test]
    public async Task InvokeAsync_ReplacedService_IsTheOneTheCommandUses()
    {
        var stdout = new StringWriter();
        _repo.Workspace.EnsureCreated();

        var exit = await OdyInProcess.InvokeAsync(
            ["report", "list", "--path", _repo.Root, "--json"], stdout, TextWriter.Null,
            services => services.AddSingleton(new OdysseyWorkspace(_replacement.Root)));

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout.ToString()).Contains(_replacement.Root.Replace("\\", "\\\\", StringComparison.Ordinal));
    }
}
