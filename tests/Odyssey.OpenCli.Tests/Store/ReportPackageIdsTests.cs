using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Repl;
using Odyssey.OpenCli.Store;
using Odyssey.OpenCli.Tests.Commands.Report;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class ReportPackageIdsTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-report-ids");

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task TryRead_AScannedWorkspace_GivesEachPackageThatIsSafeToTypeOnce()
    {
        await ReportRows.SeedAsync(_temp.Root, "npm", "zod", ("3.20.0", "4.6.7"));
        await ReportRows.SeedAsync(_temp.Root, "npm", "@scope/name", ("1.0.0", "1.1.0"));
        await ReportRows.SeedAsync(_temp.Root, "npm", "x; rm -rf ~", ("1.0.0", "1.1.0"));

        var found = ReportPackageIds.TryRead(_temp.Workspace, out var packages);

        await Assert.That(found).IsTrue();
        await Assert.That(packages).IsEquivalentTo(new[] { "npm:@scope/name", "npm:zod" })
            .Because("the name comes from the scanned repository, and the shell puts a completion on the command line");
    }

    [Test]
    public async Task ReportIdsFor_TheNameTheShellKnowsReportShowBy_GivesItsPackages()
    {
        await ReportRows.SeedAsync(_temp.Root, "npm", "zod", ("3.20.0", "4.6.7"));
        var shellCommands = CommandRegistryFactory.Create(CliBootstrapper.BuildRootCommand(TestLogFolder.Path), includeWorkspaceCommands: true);

        await Assert.That(shellCommands.TryGet(ReportShowCommand.CommandLabel, out var reportShow)).IsTrue();
        await Assert.That(PrettyPromptReplLauncher.ReportIdsFor(reportShow.Name, _temp.Root)).IsEquivalentTo(new[] { "npm:zod" });
        await Assert.That(PrettyPromptReplLauncher.ReportIdsFor("report list", _temp.Root)).IsEmpty();
    }

    [Test]
    public async Task TryRead_AFolderNeverScanned_GivesNothingAndCreatesNoStore()
    {
        var found = ReportPackageIds.TryRead(_temp.Workspace, out var packages);

        await Assert.That(found).IsFalse();
        await Assert.That(packages).IsEmpty();
        await Assert.That(Directory.Exists(_temp.Workspace.WorkspaceDirectory)).IsFalse()
            .Because("pressing Tab in a folder must not leave a store behind");
    }
}
