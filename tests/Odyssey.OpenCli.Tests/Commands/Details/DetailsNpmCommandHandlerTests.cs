using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Npm.Scanner;
using Odyssey.OpenCli.Commands.Details;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Tests.Commands.Search;

namespace Odyssey.OpenCli.Tests.Commands.Details;

public sealed class DetailsNpmCommandHandlerTests : IDisposable
{
    private readonly FakeNpmSearchClient _searchClient = new();
    private readonly ServiceProvider _provider;
    private readonly DetailsNpmCommandHandler _handler;

    public DetailsNpmCommandHandlerTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<INpmSearchClient>(_searchClient);
        services.AddSingleton<DetailsNpmCommandHandler>();

        _provider = services.BuildServiceProvider();
        _handler = _provider.GetRequiredService<DetailsNpmCommandHandler>();
    }

    public void Dispose() => _provider.Dispose();

    [Test]
    public async Task Run_KnownPackageTextMode_RendersAllFields()
    {
        _searchClient.WithDetails(new NpmPackageDetailsResult(
            "@angular/core",
            Scope: "angular",
            Description: "Angular core",
            Version: "19.1.0",
            License: "MIT",
            Keywords: ["angular"],
            Author: "angular",
            HomepageUrl: "https://angular.dev",
            RepositoryUrl: "https://github.com/angular/angular",
            RepositoryType: "git",
            NpmUrl: "https://www.npmjs.com/package/@angular/core",
            Engines: new Dictionary<string, string> { ["node"] = ">=18" }));

        var (exit, stdout, _) = await InvokeDetailsAsync("@angular/core");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("@angular/core");
        await Assert.That(stdout).Contains("19.1.0");
        await Assert.That(stdout).Contains("MIT");
        await Assert.That(_searchClient.LastDetailsPackageId).IsEqualTo("@angular/core");
    }

    [Test]
    public async Task Run_KnownPackageJsonMode_EmitsPackageObject()
    {
        _searchClient.WithDetails(new NpmPackageDetailsResult(
            "lodash",
            Scope: null,
            Description: "Utilities",
            Version: "4.17.21",
            License: "MIT",
            Keywords: ["util"],
            Author: "John-David Dalton",
            HomepageUrl: "https://lodash.com",
            RepositoryUrl: "https://github.com/lodash/lodash",
            RepositoryType: "git",
            NpmUrl: "https://www.npmjs.com/package/lodash",
            Engines: null));

        var (exit, stdout, _) = await InvokeDetailsAsync("lodash", format: OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("details npm");
        await Assert.That(root.GetProperty("packageId").GetString()).IsEqualTo("lodash");
        await Assert.That(root.GetProperty("registry").GetString())
            .IsEqualTo("https://registry.npmjs.org");

        var package = root.GetProperty("package");
        await Assert.That(package.GetProperty("version").GetString()).IsEqualTo("4.17.21");
        await Assert.That(package.GetProperty("license").GetString()).IsEqualTo("MIT");
    }

    [Test]
    public async Task Run_UnknownPackage_ReturnsNotFoundExitCode()
    {
        _searchClient.WithDetails(null);

        var (exit, _, stderr) = await InvokeDetailsAsync("nonexistent-zzz");

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);
        await Assert.That(stderr).Contains("nonexistent-zzz");
    }

    [Test]
    public async Task Run_UnknownPackageJsonMode_EmitsNullPackage()
    {
        _searchClient.WithDetails(null);

        var (exit, stdout, stderr) = await InvokeDetailsAsync("nonexistent-zzz", format: OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("package").ValueKind)
            .IsEqualTo(JsonValueKind.Null);
        await Assert.That(document.RootElement.GetProperty("summary").GetProperty("found").GetBoolean()).IsFalse();

        await Assert.That(stderr).IsEmpty().Because("the envelope and the exit code already report the miss");
    }

    [Test]
    public async Task Run_NetworkFailure_LogsAndReturnsNetworkError()
    {
        _searchClient.FailDetailsWith(new HttpRequestException("timeout"));

        var (exit, _, stderr) = await InvokeDetailsAsync("anything");

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError);
        await Assert.That(stderr).Contains("timeout");
    }

    [Test]
    public async Task Run_MalformedJsonResponse_ReturnsNetworkError()
    {
        _searchClient.FailDetailsWith(new JsonException("unexpected character at line 1"));

        var (exit, _, stderr) = await InvokeDetailsAsync("anything");

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError);
        await Assert.That(stderr).Contains("unexpected character");
    }

    [Test]
    public async Task Run_HttpClientTimeout_ReturnsNetworkError()
    {
        _searchClient.FailDetailsWith(new TaskCanceledException(
            "The operation was canceled.",
            new TimeoutException("The request was canceled due to the configured HttpClient.Timeout.")));

        var (exit, _, stderr) = await InvokeDetailsAsync("anything");

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError);
        await Assert.That(stderr).Contains("timed out");
    }

    [Test]
    public async Task Run_CustomRegistry_IsForwardedToClient()
    {
        _searchClient.WithDetails(null);

        await InvokeDetailsAsync("@scope/pkg", registry: "https://internal-npm.example");

        await Assert.That(_searchClient.LastDetailsRegistry).IsEqualTo("https://internal-npm.example");
    }

    [Test]
    public async Task Run_KnownPackageJsonMode_WritesEveryFieldInOrder()
    {
        _searchClient.WithDetails(new NpmPackageDetailsResult(
            "@angular/core",
            Scope: "angular",
            Description: "Angular core",
            Version: "19.1.0",
            License: "MIT",
            Keywords: ["angular", "framework"],
            Author: null,
            HomepageUrl: "https://angular.dev",
            RepositoryUrl: "https://github.com/angular/angular",
            RepositoryType: "git",
            NpmUrl: "https://www.npmjs.com/package/@angular/core",
            Engines: new Dictionary<string, string> { ["node"] = "18 || 20" }));

        var (_, stdout, _) = await InvokeDetailsAsync("@angular/core", format: OutputFormat.Json);

        await Assert.That(stdout.TrimEnd()).IsEqualTo(
            """{"command":"details npm","packageId":"@angular/core","registry":"https://registry.npmjs.org","package":{"packageId":"@angular/core","scope":"angular","description":"Angular core","version":"19.1.0","license":"MIT","keywords":["angular","framework"],"author":null,"homepageUrl":"https://angular.dev","repositoryUrl":"https://github.com/angular/angular","repositoryType":"git","npmUrl":"https://www.npmjs.com/package/@angular/core","engines":{"node":"18 || 20"}},"summary":{"found":true}}""");
    }

    private async Task<(int Exit, string Stdout, string Stderr)> InvokeDetailsAsync(
        string packageId,
        string registry = "https://registry.npmjs.org",
        OutputFormat format = OutputFormat.Text)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = await _handler.RunAsync(
            packageId,
            registry,
            OutputContext.Text(stdout, stderr) with { Format = format },
            CancellationToken.None);
        return (exit, stdout.ToString(), stderr.ToString());
    }
}
