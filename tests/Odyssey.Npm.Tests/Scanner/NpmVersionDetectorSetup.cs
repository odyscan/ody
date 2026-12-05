using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm.Scanner.Tests.Fakes;

namespace Odyssey.Npm.Scanner.Tests;

internal static class NpmVersionDetectorSetup
{
    internal const string Registry = NpmEcosystem.DefaultRegistryUrl;

    internal static NpmVersionDetector CreateDetector(
        HttpMessageHandler handler, ILogger<NpmVersionDetector>? logger = null, NpmScannerOptions? options = null)
    {
        var scannerOptions = Options.Create(options ?? new NpmScannerOptions());
        return new(
            new NpmRegistryClient(new HttpClient(handler), NullLogger<NpmRegistryClient>.Instance, scannerOptions),
            logger ?? NullLogger<NpmVersionDetector>.Instance,
            scannerOptions);
    }

    internal static SourceDescriptor MakeSource(string? packageId = "lodash") =>
        new(ScanSourceType.Npm, Registry, AuthCredential.None, PackageId: packageId);

    internal static ScanContext MakeContext(
        string? afterVersion = null,
        bool includePrerelease = false) =>
        new("lodash", afterVersion, IncludePrerelease: includePrerelease);

    internal static string MakePackumentJson(params (string version, string? time, string? deprecated, string? license)[] versions)
    {
        var versionsObj = string.Join(",", versions.Select(v =>
            $"\"{v.version}\":{{\"name\":\"lodash\",\"version\":\"{v.version}\""
            + (v.deprecated is not null ? $",\"deprecated\":\"{v.deprecated}\"" : string.Empty)
            + (v.license is not null ? $",\"license\":\"{v.license}\"" : string.Empty)
            + "}"));

        var timeEntries = string.Join(",", versions
            .Where(v => v.time is not null)
            .Select(v => $"\"{v.version}\":\"{v.time}\""));
        var timeObj = $"{{\"created\":\"2020-01-01T00:00:00.000Z\"{(timeEntries.Length > 0 ? "," + timeEntries : string.Empty)}}}";

        return $"{{\"name\":\"lodash\",\"dist-tags\":{{\"latest\":\"{versions[^1].version}\"}},\"time\":{timeObj},\"versions\":{{{versionsObj}}}}}";
    }

    internal static bool Deprecated(VersionInfo version) =>
        Bag(version)![NpmEcosystem.Key]!["isDeprecated"]!.GetValue<bool>();

    /// <summary>
    /// The abbreviated packument, which has no <c>time</c> map. <paramref name="time"/> adds one, as npm's
    /// CDN did until 2026-10-24, to show the detector ignores it.
    /// </summary>
    internal static string MakeAbbreviatedPackumentJson(
        string latest,
        string[] versions,
        (string version, string message)[]? deprecations = null,
        (string version, string time)[]? time = null)
    {
        var deprecationOf = deprecations?.ToDictionary(d => d.version, d => d.message) ?? [];
        var versionsObj = string.Join(",", versions.Select(v =>
            $"\"{v}\":{{\"name\":\"lodash\",\"version\":\"{v}\""
            + (deprecationOf.TryGetValue(v, out var message) ? $",\"deprecated\":\"{message}\"" : string.Empty)
            + "}"));
        var timeProperty = time is null
            ? string.Empty
            : $",\"time\":{{{string.Join(",", time.Select(t => $"\"{t.version}\":\"{t.time}\""))}}}";

        return $"{{\"name\":\"lodash\",\"dist-tags\":{{\"latest\":\"{latest}\"}}{timeProperty},\"versions\":{{{versionsObj}}}}}";
    }

    internal static string MakeVersionDocumentJson(string version, string? license = null, string? deprecated = null)
    {
        var sb = new StringBuilder($"{{\"name\":\"lodash\",\"version\":\"{version}\"");
        if (license is not null) sb.Append($",\"license\":\"{license}\"");
        if (deprecated is not null) sb.Append($",\"deprecated\":\"{deprecated}\"");
        sb.Append('}');
        return sb.ToString();
    }

    internal static int FullPackumentRequests(FakeNpmHttpHandler handler) =>
        handler.RequestLog.Count(r =>
            r.Url.EndsWith("/lodash", StringComparison.Ordinal)
            && r.Accept?.Contains("vnd.npm.install-v1+json", StringComparison.OrdinalIgnoreCase) != true);

    internal static JsonObject? Bag(VersionInfo version) =>
        JsonNode.Parse(version.Metadata!) as JsonObject;

    private static readonly JsonSerializerOptions Unescaped =
        new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The <c>engines</c> entry as stored, or null when the bag has none. Unescaped, so <c>&gt;=</c> reads
    /// as written.
    /// </summary>
    internal static string? EnginesJson(VersionInfo version) =>
        Bag(version)![NpmEcosystem.Key]!["engines"]?.ToJsonString(Unescaped);

    /// <summary>The versions whose document the scan fetched, which a restatement candidate must not add to.</summary>
    internal static IEnumerable<string> FetchedVersions(FakeNpmHttpHandler handler) =>
        handler.RequestLog
            .Select(r => r.Url)
            .Where(url => url.Contains("lodash/", StringComparison.Ordinal))
            .Select(url => url[(url.LastIndexOf('/') + 1)..]);
}
