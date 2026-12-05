using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace Odyssey.OpenCli.E2E.Tests;

/// <summary>
/// Installs <see cref="FakeRegistryHttpMessageHandler"/> into every host the CLI builds during a test. The
/// version lists are mutable so a test can add versions between scans.
/// </summary>
internal sealed class HermeticRegistries : IDisposable
{
    private readonly FakeRegistryHttpMessageHandler _httpHandler;

    /// <summary>Kept so Dispose can compare by reference: a new method-group conversion is a new delegate.</summary>
    private readonly Action<IServiceCollection> _installHook;

    public List<(string Version, string PublishedIso)> LodashVersions { get; } =
    [
        ("4.17.20", "2020-11-20T15:23:33.000Z"),
    ];

    public List<(string Version, DateTimeOffset Published)> SerilogVersions { get; } =
    [
        ("2.12.0", new DateTimeOffset(2022, 10, 5, 0, 0, 0, TimeSpan.Zero)),
    ];

    public HermeticRegistries()
    {
        _httpHandler = new FakeRegistryHttpMessageHandler(this);
        _installHook = Install;
        OpenCliHostFactory.HostConfigurationHook = _installHook;
    }

    public IReadOnlyList<string> UnexpectedRequests => _httpHandler.UnexpectedRequests;

    public IReadOnlyList<string> Requests => _httpHandler.Requests;

    private void Install(IServiceCollection services)
    {
        services.ConfigureAll<HttpClientFactoryOptions>(options =>
            options.HttpMessageHandlerBuilderActions.Add(builder =>
                builder.PrimaryHandler = _httpHandler));
    }

    public string BuildLodashPackument()
    {
        var latest = LodashVersions[^1].Version;
        var versions = new Dictionary<string, object>();
        var time = new Dictionary<string, string>
        {
            ["created"] = LodashVersions[0].PublishedIso,
            ["modified"] = LodashVersions[^1].PublishedIso,
        };
        foreach (var (version, published) in LodashVersions)
        {
            versions[version] = new Dictionary<string, object>
            {
                ["name"] = "lodash",
                ["version"] = version,
                ["license"] = "MIT",
            };
            time[version] = published;
        }

        var packument = new Dictionary<string, object>
        {
            ["name"] = "lodash",
            ["dist-tags"] = new Dictionary<string, string> { ["latest"] = latest },
            ["time"] = time,
            ["versions"] = versions,
        };
        return JsonSerializer.Serialize(packument);
    }

    public const string NuGetRegistrationsPath = "/v3/registration5-gz-semver2/";

    public const string NuGetServiceIndexJson = $$"""
        {"version":"3.0.0","resources":[{"@id":"https://api.nuget.org{{NuGetRegistrationsPath}}","@type":"RegistrationsBaseUrl/3.6.0"}]}
        """;

    /// <summary>Serilog's registration index, every version inlined on one page as nuget.org serves it.</summary>
    public string BuildSerilogRegistration()
    {
        var leaves = SerilogVersions.Select(v => new Dictionary<string, object>
        {
            ["catalogEntry"] = new Dictionary<string, object>
            {
                ["id"] = "Serilog",
                ["version"] = v.Version,
                ["published"] = v.Published.ToString("O"),
                ["listed"] = true,
            },
        });

        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["count"] = 1,
            ["items"] = new[]
            {
                new Dictionary<string, object>
                {
                    ["@id"] = $"https://api.nuget.org{NuGetRegistrationsPath}serilog/index.json#page",
                    ["items"] = leaves,
                },
            },
        });
    }

    public string BuildLodashVersionDocument(string version)
    {
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["name"] = "lodash",
            ["version"] = version,
            ["license"] = "MIT",
        });
    }

    /// <summary>Refuses to clear another instance's hook, which would let its hosts reach real registries.</summary>
    public void Dispose()
    {
        if (!ReferenceEquals(OpenCliHostFactory.HostConfigurationHook, _installHook))
        {
            throw new InvalidOperationException(
                "HermeticRegistries.Dispose found a different HostConfigurationHook installed. " +
                "Overlapping or nested HermeticRegistries instances within a single test are not " +
                "supported (the hook is async-local, so other tests never see it); fix the test to " +
                "use a single instance.");
        }

        OpenCliHostFactory.HostConfigurationHook = null;
    }
}
