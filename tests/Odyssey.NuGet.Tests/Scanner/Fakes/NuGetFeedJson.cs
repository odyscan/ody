using System.Text.Json;

namespace Odyssey.NuGet.Scanner.Tests.Fakes;

/// <summary>Builds V3 feed documents in the shape nuget.org serves them.</summary>
internal static class NuGetFeedJson
{
    public const string ServiceIndexUrl = "https://feed.example.com/v3/index.json";
    public const string RegistrationsBaseUrl = "https://feed.example.com/v3/registration5-gz-semver2/";
    public const string SearchUrl = "https://search.example.net/query";

    /// <summary>A service index listing <paramref name="resources"/> as <c>(@type, @id)</c> pairs.</summary>
    public static string ServiceIndex(params (string Type, string Id)[] resources) =>
        JsonSerializer.Serialize(new
        {
            version = "3.0.0",
            resources = resources.Select(r => new Dictionary<string, string> { ["@id"] = r.Id, ["@type"] = r.Type }),
        });

    /// <summary>The default service index: a semver2 registration hive and an off-origin search service.</summary>
    public static string DefaultServiceIndex() => ServiceIndex(
        ("RegistrationsBaseUrl/3.6.0", RegistrationsBaseUrl),
        ("SearchQueryService/3.5.0", SearchUrl),
        ("Catalog/3.0.0", "https://feed.example.com/v3/catalog0/index.json"));

    /// <summary>Lowercased, as the protocol requires.</summary>
    public static string RegistrationIndexUrl(string packageId) =>
        $"{RegistrationsBaseUrl}{packageId.ToLowerInvariant()}/index.json";

    public static string InlinedRegistration(params object[] catalogEntries) =>
        JsonSerializer.Serialize(new
        {
            count = 1,
            items = new[] { Page("https://feed.example.com/v3/registration5-gz-semver2/pkg/index.json#page/0", catalogEntries) },
        });

    /// <summary>A registration index whose one page is not inlined and must be fetched from <paramref name="pageUrl"/>.</summary>
    public static string PagedRegistration(string pageUrl) => PagedRegistration((pageUrl, "1.0.0", "9.0.0"));

    /// <summary>A registration index whose pages are none of them inlined, each spanning its version bounds.</summary>
    public static string PagedRegistration(params (string Url, string Lower, string Upper)[] pages) =>
        JsonSerializer.Serialize(new
        {
            count = pages.Length,
            items = pages.Select(p => new Dictionary<string, object>
            {
                ["@id"] = p.Url,
                ["count"] = 1,
                ["lower"] = p.Lower,
                ["upper"] = p.Upper,
            }),
        });

    public static string RegistrationPage(string pageUrl, params object[] catalogEntries) =>
        JsonSerializer.Serialize(Page(pageUrl, catalogEntries));

    /// <summary>
    /// A catalog entry as a registration leaf carries it. Only <paramref name="version"/> is required;
    /// <paramref name="extra"/> adds or overrides any other property by its JSON name.
    /// </summary>
    public static Dictionary<string, object?> Entry(string version, object? extra = null)
    {
        var entry = new Dictionary<string, object?>
        {
            ["@id"] = $"https://feed.example.com/v3/catalog0/data/pkg.{version}.json",
            ["id"] = "Pkg",
            ["version"] = version,
            ["published"] = "2025-03-10T00:00:00+00:00",
        };
        if (extra is not null)
        {
            foreach (var property in JsonSerializer.SerializeToElement(extra).EnumerateObject())
                entry[property.Name] = property.Value;
        }

        return entry;
    }

    public static string SearchResponse(params object[] results) =>
        JsonSerializer.Serialize(new { totalHits = results.Length, data = results });

    private static Dictionary<string, object> Page(string pageUrl, object[] catalogEntries) => new()
    {
        ["@id"] = pageUrl,
        ["count"] = catalogEntries.Length,
        ["lower"] = "1.0.0",
        ["upper"] = "9.0.0",
        ["items"] = catalogEntries.Select(e => new Dictionary<string, object>
        {
            ["@id"] = "https://feed.example.com/v3/registration5-gz-semver2/pkg/leaf.json",
            ["catalogEntry"] = e,
            ["packageContent"] = "https://feed.example.com/v3-flatcontainer/pkg/pkg.nupkg",
        }).ToArray(),
    };
}
