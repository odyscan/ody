using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.NuGet.Scanner;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Discovery.Tests;

internal static class NuGetEnrichmentSourceDiscovererSetup
{
    internal const string FeedUrl = "https://api.nuget.org/v3/index.json";
    internal const string RegistrationBaseUrl = "https://api.nuget.org/v3/registration5/";

    internal static string ServiceIndexJson(string registrationBaseUrl) => $$"""
        {
          "version": "3.0.0",
          "resources": [
            {
              "@id": "{{registrationBaseUrl}}",
              "@type": "RegistrationsBaseUrl/3.6.0"
            }
          ]
        }
        """;

    internal static string RegistrationIndexWithProjectUrl(string projectUrl) => $$"""
        {
          "items": [
            {
              "items": [
                {
                  "catalogEntry": {
                    "projectUrl": "{{projectUrl}}"
                  }
                }
              ]
            }
          ]
        }
        """;

    private static string JsonStringOrNull(string? value) =>
        value is null ? "null" : $"\"{value}\"";

    internal static string RegistrationIndexWithSummaryLeaf(
        string leafUrl, string? projectUrl = null) => $$"""
        {
          "items": [
            {
              "items": [
                {
                  "catalogEntry": {
                    "@id": "{{leafUrl}}",
                    "projectUrl": {{JsonStringOrNull(projectUrl)}}
                  }
                }
              ]
            }
          ]
        }
        """;

    internal static string CatalogLeafWithRepository(
        string repositoryUrl, string? projectUrl = null) => $$"""
        {
          "@id": "https://catalog.example/leaf.json",
          "projectUrl": {{JsonStringOrNull(projectUrl)}},
          "repository": {
            "url": "{{repositoryUrl}}"
          }
        }
        """;

    internal static string RegistrationIndexOlderHasUrlNewerDoesNot(
        string olderProjectUrl, string? newerLeafUrl = null) => $$"""
        {
          "items": [
            {
              "items": [
                { "catalogEntry": { "projectUrl": "{{olderProjectUrl}}" } },
                { "catalogEntry": { "@id": {{JsonStringOrNull(newerLeafUrl)}}, "projectUrl": null } }
              ]
            }
          ]
        }
        """;

    internal static string PagedRegistrationIndex(params string[] pageIds) =>
        $$"""{ "items": [ {{string.Join(", ", pageIds.Select(id => $$"""{ "@id": "{{id}}" }"""))}} ] }""";

    internal static string RegistrationPageWithProjectUrl(string projectUrl) => $$"""
        {
          "items": [
            {
              "catalogEntry": {
                "projectUrl": "{{projectUrl}}"
              }
            }
          ]
        }
        """;

    internal static (NuGetEnrichmentSourceDiscoverer Discoverer, FakeHttpMessageHandler Handler) Create() =>
        Create(new CapturingLogger<NuGetEnrichmentSourceDiscoverer>());

    internal static (NuGetEnrichmentSourceDiscoverer Discoverer, FakeHttpMessageHandler Handler) Create(
        CapturingLogger<NuGetEnrichmentSourceDiscoverer> logger)
    {
        var handler = new FakeHttpMessageHandler();
        var factory = new SingleClientHttpClientFactory(new HttpClient(handler));
        var serviceIndex = new NuGetServiceIndex(factory, TimeProvider.System, NullLogger<NuGetServiceIndex>.Instance);
        var discoverer = new NuGetEnrichmentSourceDiscoverer(serviceIndex, factory, logger);
        return (discoverer, handler);
    }

    internal static string RegistrationIndexFromLeaves(IEnumerable<string> leaves) =>
        $$"""{ "items": [ { "items": [ {{string.Join(",\n", leaves)}} ] } ] }""";

    internal const string VmrUrl = "https://github.com/dotnet/dotnet";
    internal const string RuntimeUrl = "https://github.com/dotnet/runtime";
    internal const string DotnetCoreUrl = "https://github.com/dotnet/core";
    internal const string DotnetSiteUrl = "https://dot.net/";
    internal const string FxLeafPrefix = "https://api.nuget.org/v3/catalog0/data/fx.";

    internal static string VersionLeaf(string version) =>
        $$"""{ "catalogEntry": { "@id": "{{FxLeafPrefix}}{{version}}.json", "version": "{{version}}", "projectUrl": "{{DotnetSiteUrl}}" } }""";

    internal static string RegistrationIndexWithVersions(params string[] versions) =>
        RegistrationIndexFromLeaves(versions.Select(VersionLeaf));

    internal static string RegistrationPageWithVersions(params string[] versions) =>
        $$"""{ "items": [ {{string.Join(", ", versions.Select(VersionLeaf))}} ] }""";

    internal static readonly string[] FxVersions =
    [
        "9.0.0", "9.0.8",
        "10.0.0-preview.1", "10.0.0-rc.1", "10.0.0", "10.0.1", "10.0.2",
        "11.0.0-preview.1", "11.0.0-preview.2",
    ];

    internal const string ProjectUrlOnlyLeaf = $$"""{ "projectUrl": "{{DotnetSiteUrl}}" }""";
    internal const string VmrLeaf = $$"""{ "projectUrl": "{{DotnetSiteUrl}}", "repository": { "url": "{{VmrUrl}}" } }""";
}
