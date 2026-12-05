using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Npm.Scanner;
using Odyssey.OpenCli.Commands.Search;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Tests.Commands.Search;

public sealed class SearchNpmCommandHandlerTests : IDisposable
{
    private readonly FakeNpmSearchClient _searchClient = new();
    private readonly ServiceProvider _provider;
    private readonly SearchNpmCommandHandler _handler;

    public SearchNpmCommandHandlerTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<INpmSearchClient>(_searchClient);
        services.AddSingleton<SearchNpmCommandHandler>();

        _provider = services.BuildServiceProvider();
        _handler = _provider.GetRequiredService<SearchNpmCommandHandler>();
    }

    public void Dispose() => _provider.Dispose();

    [Test]
    public async Task Run_HappyPathTextMode_RendersTableWithPackageRows()
    {
        _searchClient.WithSearchResults(
            new NpmPackageSearchResult(
                "lodash",
                Scope: null,
                Description: "Modular utilities",
                Version: "4.17.21",
                Keywords: ["util"],
                Author: "John-David Dalton",
                NpmUrl: "https://www.npmjs.com/package/lodash",
                HomepageUrl: "https://lodash.com",
                RepositoryUrl: "https://github.com/lodash/lodash"));

        var (exit, stdout, _) = await InvokeSearchAsync("lodash", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("lodash");
        await Assert.That(stdout).Contains("4.17.21");
        await Assert.That(_searchClient.LastSearchQuery).IsEqualTo("lodash");
        await Assert.That(_searchClient.LastSearchTake).IsEqualTo(20);
        await Assert.That(_searchClient.LastSearchRegistry)
            .IsEqualTo("https://registry.npmjs.org");
    }

    [Test]
    public async Task Run_JsonMode_EmitsEnvelopeWithResults()
    {
        _searchClient.WithSearchResults(
            new NpmPackageSearchResult(
                "@angular/core",
                Scope: "angular",
                Description: "Angular - the core framework",
                Version: "19.1.0",
                Keywords: ["angular"],
                Author: "angular",
                NpmUrl: "https://www.npmjs.com/package/@angular/core",
                HomepageUrl: "https://angular.dev",
                RepositoryUrl: "https://github.com/angular/angular"));

        var (exit, stdout, _) = await InvokeSearchAsync("@angular/core", take: 5, format: OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("search npm");
        await Assert.That(root.GetProperty("query").GetString()).IsEqualTo("@angular/core");
        await Assert.That(root.GetProperty("registry").GetString())
            .IsEqualTo("https://registry.npmjs.org");

        var results = root.GetProperty("results");
        await Assert.That(results.GetArrayLength()).IsEqualTo(1);
        await Assert.That(results[0].GetProperty("packageId").GetString()).IsEqualTo("@angular/core");
        await Assert.That(results[0].GetProperty("scope").GetString()).IsEqualTo("angular");
        await Assert.That(results[0].GetProperty("version").GetString()).IsEqualTo("19.1.0");
    }

    [Test]
    public async Task Run_NetworkFailure_LogsAndReturnsNetworkError()
    {
        _searchClient.FailSearchWith(new HttpRequestException("connection refused"));

        var (exit, _, stderr) = await InvokeSearchAsync("anything", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError);
        await Assert.That(stderr).Contains("connection refused");
    }

    [Test]
    public async Task Run_MalformedJsonResponse_ReturnsNetworkError()
    {
        _searchClient.FailSearchWith(new JsonException("unexpected character at line 1"));

        var (exit, _, stderr) = await InvokeSearchAsync("anything", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.NetworkError)
            .Because("registries sometimes serve HTML or partial JSON during outages");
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
    public async Task Run_CustomRegistry_IsForwardedToClient()
    {
        _searchClient.WithSearchResults();

        var (exit, _, _) = await InvokeSearchAsync(
            "lodash",
            take: 20,
            registry: "https://internal-npm.example");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_searchClient.LastSearchRegistry).IsEqualTo("https://internal-npm.example");
    }

    [Test]
    public async Task Run_NoResultsTextMode_PrintsEmptyHint()
    {
        _searchClient.WithSearchResults();

        var (exit, stdout, _) = await InvokeSearchAsync("nothing", take: 20);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("No packages");
    }

    [Test]
    public async Task Run_JsonMode_WritesEveryFieldInOrder()
    {
        _searchClient.WithSearchResults(
            new NpmPackageSearchResult(
                "lodash",
                Scope: null,
                Description: "Lodash modular utilities.",
                Version: "4.17.21",
                Keywords: ["modules", "stdlib"],
                Author: "jdalton",
                NpmUrl: "https://www.npmjs.com/package/lodash",
                HomepageUrl: "https://lodash.com/",
                RepositoryUrl: null));

        var (_, stdout, _) = await InvokeSearchAsync("lodash", take: 5, format: OutputFormat.Json);

        await Assert.That(stdout.TrimEnd()).IsEqualTo(
            """{"command":"search npm","query":"lodash","registry":"https://registry.npmjs.org","results":[{"packageId":"lodash","scope":null,"description":"Lodash modular utilities.","version":"4.17.21","keywords":["modules","stdlib"],"author":"jdalton","npmUrl":"https://www.npmjs.com/package/lodash","homepageUrl":"https://lodash.com/","repositoryUrl":null}],"summary":{"total":1}}""");
    }

    private async Task<(int Exit, string Stdout, string Stderr)> InvokeSearchAsync(
        string query,
        int take,
        string registry = "https://registry.npmjs.org",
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
