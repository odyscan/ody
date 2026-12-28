using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanCommandTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly string _repoRoot;

    public ScanCommandTests()
    {
        _temp = TempWorkspace.Create("odyssey-scan-cli");
        _repoRoot = _temp.Root;
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task Scan_HelpFlag_ExitsZeroWithDescription()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("scan", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("Check the tracked");
        await Assert.That(stdout).Contains("--path");
    }

    [Test]
    public async Task Scan_HelpFlag_ListsFilterOptions()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("scan", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--ecosystem");
        await Assert.That(stdout).Contains("--identifier");
    }

    [Test]
    public async Task Scan_HelpFlag_SaysNoEnrichmentSkipsTheAdvisoryChecks()
    {
        var (_, stdout, _) = await OdyCli.InvokeAsync("scan", "--help");

        await Assert.That(string.Join(' ', stdout.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Contains("Skip the security advisory checks");
    }

    [Test]
    public async Task Scan_BlankIdentifier_ReturnsInvalidUsage()
    {
        var (exit, _, stderr) = await OdyCli.InvokeAsync("scan", "--path", _repoRoot, "--identifier", "");

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage)
            .Because("a blank --identifier would otherwise collapse to \"no scope\"");
        await Assert.That(stderr).Contains("--identifier");
    }

    [Test]
    public async Task Scan_PathDoesNotExist_ReturnsInvalidUsage()
    {
        var missing = Path.Combine(Path.GetTempPath(), "odyssey-scan-missing-" + Guid.NewGuid().ToString("N"));

        var (exit, _, stderr) = await OdyCli.InvokeAsync("scan", "--path", missing);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains(missing);
    }

    [Test]
    public async Task Scan_NoWorkspace_SaysSoAndCreatesNothing()
    {
        var (exit, _, stderr) = await OdyCli.InvokeAsync("scan", "--path", _repoRoot);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stderr).Contains("ody scan: no ody workspace in");
        await Assert.That(Directory.Exists(Path.Combine(_repoRoot, ".ody"))).IsFalse();
    }

    [Test]
    public async Task Scan_JsonFlagOnEmptyInventory_EmitsExpectedShape()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("scan", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("scan");
        await Assert.That(root.GetProperty("path").GetString()).IsEqualTo(Path.GetFullPath(_repoRoot));
        await Assert.That(root.GetProperty("results").GetArrayLength()).IsEqualTo(0);
        await Assert.That(root.GetProperty("summary").GetProperty("scanned").GetInt32()).IsEqualTo(0);
    }

    [Test]
    public async Task Scan_CheckAlias_IsRecognisedAsScanCommand()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("check", "--path", _repoRoot, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("command").GetString()).IsEqualTo("scan")
            .Because("the envelope says 'scan' whichever alias was typed");
    }

    [Test]
    public async Task Scan_HelpFlag_DocumentsTheCredentialHostFlagAndItsCleartextMeaning()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("scan", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--allow-credential-host");
        await Assert.That(stdout).Contains("http://")
            .Because("the scheme prefix can't be guessed and has a security cost, so the help explains it");
    }

    /// <summary>
    /// Like --ecosystem: arity alone does not let one token take two values, so both spellings are pinned.
    /// </summary>
    [Test]
    public async Task Scan_AllowCredentialHost_IsRepeatableAndAcceptsTwoValuesAfterOneToken()
    {
        var repeated = CliBootstrapper.BuildRootCommand(TestLogFolder.Path).Parse(
            ["scan", "--path", _repoRoot, "--allow-credential-host", "a.corp", "--allow-credential-host", "b.corp"]);
        var oneToken = CliBootstrapper.BuildRootCommand(TestLogFolder.Path).Parse(
            ["scan", "--path", _repoRoot, "--allow-credential-host", "a.corp", "b.corp"]);

        await Assert.That(repeated.Errors).IsEmpty();
        await Assert.That(oneToken.Errors).IsEmpty();

        await Assert.That(repeated.GetValue<string[]>("--allow-credential-host"))
            .IsEquivalentTo(new[] { "a.corp", "b.corp" })
            .Because("an option read back through another instance would parse cleanly and yield nothing");
        await Assert.That(oneToken.GetValue<string[]>("--allow-credential-host"))
            .IsEquivalentTo(new[] { "a.corp", "b.corp" });
    }

    [Test]
    public async Task Scan_AllowCredentialHost_ReachesTheAllowlistTheTrustGateConsults()
    {
        var parsed = CliBootstrapper.BuildRootCommand(TestLogFolder.Path).Parse(
            ["scan", "--path", _repoRoot, "--allow-credential-host", "http://nexus.corp:8081"]);

        await using var provider = OpenCliHostFactory.Build(
            _repoRoot, allowedCredentialHosts: parsed.GetValue<string[]>("--allow-credential-host"));

        var allowlist = provider.GetRequiredService<CredentialHostAllowlist>();

        await Assert.That(allowlist.Allows("nexus.corp", 8081)).IsTrue();
        await Assert.That(allowlist.PermitsCleartext("nexus.corp", 8081)).IsTrue();
        await Assert.That(allowlist.Allows("nexus.corp", 443)).IsFalse();
    }

    [Test]
    public async Task Scan_WithoutAllowCredentialHost_DoesNotFault()
    {
        var parsed = CliBootstrapper.BuildRootCommand(TestLogFolder.Path).Parse(["scan", "--path", _repoRoot]);

        await Assert.That(parsed.Errors).IsEmpty();
    }
}
