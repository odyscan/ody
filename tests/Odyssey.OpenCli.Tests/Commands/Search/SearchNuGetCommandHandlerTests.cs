using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.NuGet.Scanner;
using Odyssey.OpenCli.Commands.Search;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Tests.Commands.Search;

public sealed class SearchNuGetCommandHandlerTests : IDisposable
{
    private readonly FakeNuGetSearchClient _searchClient = new();
    private readonly FakeNuGetServiceIndex _serviceIndex;
    private readonly ServiceProvider _provider;
    private readonly SearchNuGetCommandHandler _handler;

    public SearchNuGetCommandHandlerTests()
    {
        _serviceIndex = new FakeNuGetServiceIndex(_searchClient);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<INuGetServiceIndex>(_serviceIndex);
        services.AddSingleton<SearchNuGetCommandHandler>();

        _provider = services.BuildServiceProvider();
        _handler = _provider.GetRequiredService<SearchNuGetCommandHandler>();
    }

    public void Dispose() => _provider.Dispose();

    [Test]
    public async Task Run_HappyPathTextMode_RendersTableWithPackageRows()
    {
        _searchClient.WithSearchResults(
            new NuGetPackageSearchResult(
                "FluentValidation",
                "Validation library",
                "12.3.0",
                TotalDownloads: 123_456_789,
                Authors: ["Jeremy Skinner"],
                IconUrl: null,
                ProjectUrl: "https://github.com/FluentValidation/FluentValidation",
                Tags: ["validation", "fluent"]));

        var (exit, stdout, _) = await InvokeSearchAsync("FluentValidation", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("FluentValidation");
        await Assert.That(stdout).Contains("12.3.0");
        await Assert.That(_searchClient.LastSearchQuery).IsEqualTo("FluentValidation");
        await Assert.That(_searchClient.LastSearchTake).IsEqualTo(20);
        await Assert.That(_serviceIndex.LastServiceIndexUrl)
            .IsEqualTo("https://api.nuget.org/v3/index.json");

        await Assert.That(_serviceIndex.LastClientFactory).IsEqualTo("GetSearchClientAsync")
            .Because("a metadata-only client's SearchAsync throws");
    }

    [Test]
    public async Task Run_JsonMode_EmitsEnvelopeWithResults()
    {
        _searchClient.WithSearchResults(
            new NuGetPackageSearchResult(
                "Polly",
                "Resilience and transient-fault library",
                "8.5.0",
                TotalDownloads: 99,
                Authors: ["App vNext"],
                IconUrl: null,
                ProjectUrl: "https://github.com/App-vNext/Polly",
                Tags: ["resilience"]));

        var (exit, stdout, _) = await InvokeSearchAsync("Polly", take: 5, format: OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("search nuget");
        await Assert.That(root.GetProperty("query").GetString()).IsEqualTo("Polly");
        await Assert.That(root.GetProperty("registry").GetString())
            .IsEqualTo("https://api.nuget.org/v3/index.json");

        var results = root.GetProperty("results");
        await Assert.That(results.GetArrayLength()).IsEqualTo(1);
        await Assert.That(results[0].GetProperty("packageId").GetString()).IsEqualTo("Polly");
        await Assert.That(results[0].GetProperty("version").GetString()).IsEqualTo("8.5.0");
        await Assert.That(results[0].GetProperty("totalDownloads").GetInt64()).IsEqualTo(99);
    }

    [Test]
    public async Task Run_NetworkFailure_LogsAndReturnsNetworkError()
    {
        _searchClient.FailSearchWith(new HttpRequestException("DNS failure"));

        var (exit, _, stderr) = await InvokeSearchAsync("anything", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError);
        await Assert.That(stderr).Contains("DNS failure");
    }

    [Test]
    public async Task Run_MalformedJsonResponse_ReturnsNetworkError()
    {
        _searchClient.FailSearchWith(new JsonException("unexpected character at line 1"));

        var (exit, _, stderr) = await InvokeSearchAsync("anything", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError)
            .Because("a feed serving broken JSON is a network failure, not a CLI bug");
        await Assert.That(stderr).Contains("unexpected character");
    }

    [Test]
    public async Task Run_HttpClientTimeout_ReturnsNetworkError()
    {
        _searchClient.FailSearchWith(new TaskCanceledException(
            "The operation was canceled.",
            new TimeoutException("The request was canceled due to the configured HttpClient.Timeout.")));

        var (exit, _, stderr) = await InvokeSearchAsync("anything", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError);
        await Assert.That(stderr).Contains("timed out");
    }

    [Test]
    public async Task Run_CustomRegistry_IsForwardedToServiceIndex()
    {
        _searchClient.WithSearchResults();

        var (exit, _, _) = await InvokeSearchAsync(
            "FluentValidation",
            take: 20,
            registry: "https://internal-mirror.example/v3/index.json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_serviceIndex.LastServiceIndexUrl)
            .IsEqualTo("https://internal-mirror.example/v3/index.json");
    }

    [Test]
    public async Task Run_NoResultsTextMode_PrintsEmptyHint()
    {
        _searchClient.WithSearchResults();

        var (exit, stdout, _) = await InvokeSearchAsync("noresults", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("No packages");
    }

    [Test]
    public async Task Run_DescriptionContainsMarkupCharacters_DoesNotCrashSpectre()
    {
        _searchClient.WithSearchResults(
            new NuGetPackageSearchResult(
                "Tricky.Package",
                Description: "[bold]Bad markup[/] description",
                Version: "1.0.0",
                TotalDownloads: 1,
                Authors: ["dev"],
                IconUrl: null,
                ProjectUrl: null,
                Tags: []));

        var (exit, stdout, _) = await InvokeSearchAsync("tricky", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("Tricky.Package");
        await Assert.That(stdout).Contains("[bold]")
            .Because("Spectre reads table cells as markup, so they are escaped");
    }

    [Test]
    public async Task Run_JsonMode_WritesEveryFieldInOrder()
    {
        _searchClient.WithSearchResults(
            new NuGetPackageSearchResult(
                "FluentValidation",
                "Validation library",
                "12.3.0",
                TotalDownloads: 123_456_789,
                Authors: ["Jeremy Skinner", "Team"],
                IconUrl: null,
                ProjectUrl: "https://github.com/FluentValidation/FluentValidation",
                Tags: ["validation", "fluent"]));

        var (_, stdout, _) = await InvokeSearchAsync("fluent", take: 5, format: OutputFormat.Json);

        await Assert.That(stdout.TrimEnd()).IsEqualTo(
            """{"command":"search nuget","query":"fluent","registry":"https://api.nuget.org/v3/index.json","results":[{"packageId":"FluentValidation","description":"Validation library","version":"12.3.0","totalDownloads":123456789,"authors":["Jeremy Skinner","Team"],"iconUrl":null,"projectUrl":"https://github.com/FluentValidation/FluentValidation","tags":["validation","fluent"]}],"summary":{"total":1}}""");
    }

    private async Task<(int Exit, string Stdout, string Stderr)> InvokeSearchAsync(
        string query,
        int take,
        string registry = "https://api.nuget.org/v3/index.json",
        OutputFormat format = OutputFormat.Text)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = await _handler.RunAsync(
            query,
            registry,
            take,
            OutputContext.Text(stdout, stderr) with { Format = format },
            CancellationToken.None);
        return (exit, stdout.ToString(), stderr.ToString());
    }
}
