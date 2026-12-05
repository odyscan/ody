using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.NuGet.Scanner;
using Odyssey.OpenCli.Commands.Details;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Tests.Commands.Search;

namespace Odyssey.OpenCli.Tests.Commands.Details;

public sealed class DetailsNuGetCommandHandlerTests : IDisposable
{
    private readonly FakeNuGetSearchClient _searchClient = new();
    private readonly FakeNuGetServiceIndex _serviceIndex;
    private readonly ServiceProvider _provider;
    private readonly DetailsNuGetCommandHandler _handler;

    public DetailsNuGetCommandHandlerTests()
    {
        _serviceIndex = new FakeNuGetServiceIndex(_searchClient);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<INuGetServiceIndex>(_serviceIndex);
        services.AddSingleton<DetailsNuGetCommandHandler>();

        _provider = services.BuildServiceProvider();
        _handler = _provider.GetRequiredService<DetailsNuGetCommandHandler>();
    }

    public void Dispose() => _provider.Dispose();

    [Test]
    public async Task Run_KnownPackageTextMode_RendersAllFields()
    {
        _searchClient.WithDetails(new NuGetPackageDetailsResult(
            "FluentValidation",
            Description: "Validation library",
            Version: "12.3.0",
            Authors: ["Jeremy Skinner"],
            IconUrl: null,
            ProjectUrl: "https://github.com/FluentValidation/FluentValidation",
            RepositoryUrl: "https://github.com/FluentValidation/FluentValidation",
            RepositoryType: "git",
            LicenseExpression: "Apache-2.0",
            Tags: ["validation"],
            TargetFrameworks: ["net8.0", "net10.0"]));

        var (exit, stdout, _) = await InvokeDetailsAsync("FluentValidation");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("FluentValidation");
        await Assert.That(stdout).Contains("Apache-2.0");
        await Assert.That(stdout).Contains("net10.0");
        await Assert.That(stdout).DoesNotContain("Total downloads");
        await Assert.That(_searchClient.LastDetailsPackageId).IsEqualTo("FluentValidation");
    }

    [Test]
    public async Task Run_KnownPackageJsonMode_EmitsPackageObject()
    {
        _searchClient.WithDetails(new NuGetPackageDetailsResult(
            "Polly",
            Description: "Resilience",
            Version: "8.5.0",
            Authors: ["App vNext"],
            IconUrl: null,
            ProjectUrl: "https://github.com/App-vNext/Polly",
            RepositoryUrl: "https://github.com/App-vNext/Polly",
            RepositoryType: "git",
            LicenseExpression: "BSD-3-Clause",
            Tags: ["resilience"],
            TargetFrameworks: ["net8.0"]));

        var (exit, stdout, _) = await InvokeDetailsAsync("Polly", format: OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("details nuget");
        await Assert.That(root.GetProperty("packageId").GetString()).IsEqualTo("Polly");
        await Assert.That(root.GetProperty("registry").GetString())
            .IsEqualTo("https://api.nuget.org/v3/index.json");

        var package = root.GetProperty("package");
        await Assert.That(package.GetProperty("version").GetString()).IsEqualTo("8.5.0");
        await Assert.That(package.GetProperty("licenseExpression").GetString()).IsEqualTo("BSD-3-Clause");
        await Assert.That(package.GetProperty("targetFrameworks").GetArrayLength()).IsEqualTo(1);
        await Assert.That(package.TryGetProperty("totalDownloads", out _)).IsFalse();
    }

    [Test]
    public async Task Run_UnknownPackage_ReturnsNotFoundExitCode()
    {
        _searchClient.WithDetails(null);

        var (exit, _, stderr) = await InvokeDetailsAsync("Nonexistent.Package");

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);
        await Assert.That(stderr).Contains("Nonexistent.Package");
    }

    [Test]
    public async Task Run_UnknownPackageJsonMode_EmitsNullPackage()
    {
        _searchClient.WithDetails(null);

        var (exit, stdout, stderr) = await InvokeDetailsAsync("Nonexistent.Package", format: OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("packageId").GetString()).IsEqualTo("Nonexistent.Package");
        await Assert.That(root.GetProperty("package").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(root.GetProperty("summary").GetProperty("found").GetBoolean()).IsFalse();

        await Assert.That(stderr).IsEmpty().Because("the envelope and the exit code already report the miss");
    }

    [Test]
    public async Task Run_NetworkFailure_LogsAndReturnsNetworkError()
    {
        _searchClient.FailDetailsWith(new HttpRequestException("DNS failure"));

        var (exit, _, stderr) = await InvokeDetailsAsync("anything");

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError);
        await Assert.That(stderr).Contains("DNS failure");
    }

    [Test]
    public async Task Run_MalformedJsonResponse_ReturnsNetworkError()
    {
        _searchClient.FailDetailsWith(new JsonException("unexpected character at line 1"));

        var (exit, _, stderr) = await InvokeDetailsAsync("anything");

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError)
            .Because("a feed serving broken JSON is a network failure, not a CLI bug");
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
    public async Task Run_CustomRegistry_IsForwardedToServiceIndex()
    {
        _searchClient.WithDetails(null);

        await InvokeDetailsAsync(
            "FluentValidation",
            registry: "https://internal-mirror.example/v3/index.json");

        await Assert.That(_serviceIndex.LastServiceIndexUrl)
            .IsEqualTo("https://internal-mirror.example/v3/index.json");
    }

    [Test]
    public async Task Run_ResolvesClientViaGetMetadataClientAsync_NotGetSearchClientAsync()
    {
        _searchClient.WithDetails(new NuGetPackageDetailsResult(
            "Anything",
            Description: null,
            Version: "1.0.0",
            Authors: [],
            IconUrl: null,
            ProjectUrl: null,
            RepositoryUrl: null,
            RepositoryType: null,
            LicenseExpression: null,
            Tags: [],
            TargetFrameworks: []));

        await InvokeDetailsAsync("Anything");

        await Assert.That(_serviceIndex.LastClientFactory).IsEqualTo("GetMetadataClientAsync")
            .Because("a feed with registration metadata but no search endpoint must still work");
    }

    [Test]
    public async Task Run_KnownPackageJsonMode_WritesEveryFieldInOrder()
    {
        _searchClient.WithDetails(new NuGetPackageDetailsResult(
            "Polly",
            Description: "Resilience",
            Version: "8.5.0",
            Authors: ["App vNext", "Joel Hulen"],
            IconUrl: null,
            ProjectUrl: "https://github.com/App-vNext/Polly",
            RepositoryUrl: null,
            RepositoryType: "git",
            LicenseExpression: "BSD-3-Clause",
            Tags: ["resilience", "retry"],
            TargetFrameworks: ["net8.0", "netstandard2.0"]));

        var (_, stdout, _) = await InvokeDetailsAsync("Polly", format: OutputFormat.Json);

        await Assert.That(stdout.TrimEnd()).IsEqualTo(
            """{"command":"details nuget","packageId":"Polly","registry":"https://api.nuget.org/v3/index.json","package":{"packageId":"Polly","description":"Resilience","version":"8.5.0","authors":["App vNext","Joel Hulen"],"iconUrl":null,"projectUrl":"https://github.com/App-vNext/Polly","repositoryUrl":null,"repositoryType":"git","licenseExpression":"BSD-3-Clause","tags":["resilience","retry"],"targetFrameworks":["net8.0","netstandard2.0"]},"summary":{"found":true}}""");
    }

    private async Task<(int Exit, string Stdout, string Stderr)> InvokeDetailsAsync(
        string packageId,
        string registry = "https://api.nuget.org/v3/index.json",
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
